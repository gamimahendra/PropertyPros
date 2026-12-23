using Microsoft.EntityFrameworkCore;
using Npgsql;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Infrastructure.Services;

/// <summary>
/// PostgreSQL transaction-scoped advisory lock (pg_advisory_xact_lock): concurrent callers for the same resource
/// queue up, so each one sees the data the previous one committed. Works across API instances on the same database.
/// The lock is released automatically when the transaction commits or rolls back. Waits at most 15 seconds.
/// </summary>
public sealed class SqlExclusiveLock(AppDbContext db) : IExclusiveLock
{
    public async Task<T> RunAsync<T>(string resource, Func<Task<T>> work, CancellationToken ct = default)
    {
        if (db.Database.CurrentTransaction is not null) return await work(); // already inside a locked unit of work
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear(); // a retried attempt must not re-save entities added by the failed one
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            try
            {
                await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '15s'", ct);
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({resource}, 0))", ct);
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.LockNotAvailable)
            {
                throw new ConflictException("Someone else is updating this right now. Please try again.");
            }
            var result = await work();
            await tx.CommitAsync(ct);
            return result;
        });
    }
}
