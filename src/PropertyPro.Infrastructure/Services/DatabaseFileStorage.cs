using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;

namespace PropertyPro.Infrastructure.Services;

/// <summary>
/// Keeps uploads in PostgreSQL (tables StoredFiles / StoredFileChunks, script 04-file-storage.sql) for hosts whose disk is
/// wiped on restart. Selected with FileStorage:Provider = Database; servers with a real disk keep <see cref="LocalFileStorage"/>.
/// Files are written and read in 1 MB chunks, so a large video never has to fit in memory.
/// </summary>
public sealed class DatabaseFileStorage(IOptions<FileStorageOptions> options, IConfiguration configuration) : IFileStorage
{
    internal const int ChunkSize = 1024 * 1024;
    private readonly string _connection = configuration.GetConnectionString("DefaultConnection")!;
    private readonly long _maxTotal = options.Value.MaxTotalMegabytes * 1024L * 1024L;

    public async Task<StoredFile> SaveAsync(Stream content, string originalFileName, string contentType, string folder, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(originalFileName).ToLowerInvariant();
        var stored = $"{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}{ext}";
        await using var con = new NpgsqlConnection(_connection);
        await con.OpenAsync(ct);
        await using var tx = await con.BeginTransactionAsync(ct);

        // One upload at a time checks and adds to the total, so parallel uploads cannot slip past the limit together.
        await using (var cmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended('stored-files', 0))", con, tx))
            await cmd.ExecuteNonQueryAsync(ct);
        long used;
        await using (var cmd = new NpgsqlCommand("SELECT COALESCE(SUM(\"Length\"), 0)::bigint FROM \"StoredFiles\"", con, tx))
            used = (long)(await cmd.ExecuteScalarAsync(ct))!;

        long id;
        await using (var cmd = new NpgsqlCommand(
            "INSERT INTO \"StoredFiles\" (\"Folder\", \"FileName\", \"ContentType\", \"Length\") VALUES ($1, $2, $3, 0) RETURNING \"StoredFileId\"", con, tx))
        {
            cmd.Parameters.AddWithValue(folder);
            cmd.Parameters.AddWithValue(stored);
            cmd.Parameters.AddWithValue(contentType);
            id = (long)(await cmd.ExecuteScalarAsync(ct))!;
        }

        var buffer = new byte[ChunkSize];
        long length = 0;
        for (var seq = 0; ; seq++)
        {
            var read = await content.ReadAtLeastAsync(buffer, ChunkSize, throwOnEndOfStream: false, ct);
            if (read == 0) break;
            length += read;
            if (used + length > _maxTotal)
                throw new ValidationException("file", "The file storage space is full. Delete files that are no longer needed, or contact the administrator.");
            await using var cmd = new NpgsqlCommand("INSERT INTO \"StoredFileChunks\" (\"StoredFileId\", \"Seq\", \"Data\") VALUES ($1, $2, $3)", con, tx);
            cmd.Parameters.AddWithValue(id);
            cmd.Parameters.AddWithValue(seq);
            cmd.Parameters.Add(new NpgsqlParameter { Value = new ReadOnlyMemory<byte>(buffer, 0, read), NpgsqlDbType = NpgsqlDbType.Bytea });
            await cmd.ExecuteNonQueryAsync(ct);
            if (read < ChunkSize) break;
        }
        await using (var cmd = new NpgsqlCommand("UPDATE \"StoredFiles\" SET \"Length\" = $1 WHERE \"StoredFileId\" = $2", con, tx))
        {
            cmd.Parameters.AddWithValue(length);
            cmd.Parameters.AddWithValue(id);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return new StoredFile(stored, Path.GetFileName(originalFileName), contentType, length);
    }

    public async Task<Stream?> OpenReadAsync(string folder, string storedFileName, CancellationToken ct = default)
    {
        await using var con = new NpgsqlConnection(_connection);
        await con.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT \"StoredFileId\", \"Length\" FROM \"StoredFiles\" WHERE \"Folder\" = $1 AND \"FileName\" = $2", con);
        cmd.Parameters.AddWithValue(folder);
        cmd.Parameters.AddWithValue(storedFileName);
        await using var row = await cmd.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) return null;
        var id = row.GetInt64(0);
        return new ChunkedReadStream(row.GetInt64(1), ChunkSize, (seq, token) => ReadChunkAsync(id, seq, token));
    }

    public async Task DeleteAsync(string folder, string storedFileName, CancellationToken ct = default)
    {
        await using var con = new NpgsqlConnection(_connection);
        await con.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("DELETE FROM \"StoredFiles\" WHERE \"Folder\" = $1 AND \"FileName\" = $2", con);
        cmd.Parameters.AddWithValue(folder);
        cmd.Parameters.AddWithValue(storedFileName);
        await cmd.ExecuteNonQueryAsync(ct); // chunks go with it (ON DELETE CASCADE)
    }

    private async Task<byte[]> ReadChunkAsync(long id, int seq, CancellationToken ct)
    {
        await using var con = new NpgsqlConnection(_connection);
        await con.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand("SELECT \"Data\" FROM \"StoredFileChunks\" WHERE \"StoredFileId\" = $1 AND \"Seq\" = $2", con);
        cmd.Parameters.AddWithValue(id);
        cmd.Parameters.AddWithValue(seq);
        return await cmd.ExecuteScalarAsync(ct) as byte[] ?? throw new IOException("The stored file was removed while it was being read.");
    }
}

/// <summary>Read-only, seekable stream over fixed-size chunks loaded on demand (seekable so video range requests work).</summary>
public sealed class ChunkedReadStream(long length, int chunkSize, Func<int, CancellationToken, Task<byte[]>> load) : Stream
{
    private long _position;
    private int _loaded = -1;
    private byte[] _chunk = [];

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => length;
    public override long Position { get => _position; set => Seek(value, SeekOrigin.Begin); }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_position >= length || buffer.Length == 0) return 0;
        var seq = (int)(_position / chunkSize);
        if (seq != _loaded) { _chunk = await load(seq, cancellationToken); _loaded = seq; }
        var offset = (int)(_position % chunkSize);
        var count = Math.Min(buffer.Length, _chunk.Length - offset);
        if (count <= 0) throw new EndOfStreamException("The stored file is incomplete.");
        _chunk.AsMemory(offset, count).CopyTo(buffer);
        _position += count;
        return count;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override long Seek(long offset, SeekOrigin origin)
    {
        var target = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => _position + offset, _ => length + offset };
        ArgumentOutOfRangeException.ThrowIfNegative(target, nameof(offset));
        return _position = target;
    }

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
