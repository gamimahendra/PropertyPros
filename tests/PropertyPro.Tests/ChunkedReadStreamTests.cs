using PropertyPro.Infrastructure.Services;

namespace PropertyPro.Tests;

/// <summary>Files kept in the database are read back chunk by chunk; the bytes and range reads must match the original.</summary>
public class ChunkedReadStreamTests
{
    private static (ChunkedReadStream Stream, byte[] Data) Create(int size, int chunk = 10)
    {
        var data = Enumerable.Range(0, size).Select(i => (byte)(i * 7)).ToArray();
        return (new ChunkedReadStream(size, chunk, (seq, _) => Task.FromResult(data.Skip(seq * chunk).Take(chunk).ToArray())), data);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(20)]
    [InlineData(37)]
    public async Task Whole_file_matches_the_original(int size)
    {
        var (stream, data) = Create(size);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        Assert.Equal(data, copy.ToArray());
    }

    [Fact]
    public async Task Range_across_two_chunks_matches_the_original()
    {
        var (stream, data) = Create(37);
        stream.Seek(8, SeekOrigin.Begin);
        var part = new byte[15];
        await stream.ReadExactlyAsync(part);
        Assert.Equal(data[8..23], part);
    }

    [Fact]
    public async Task Truncated_chunk_is_an_error_not_a_short_file()
    {
        var stream = new ChunkedReadStream(20, 10, (_, _) => Task.FromResult(new byte[4]));
        await Assert.ThrowsAsync<EndOfStreamException>(() => stream.CopyToAsync(Stream.Null));
    }
}
