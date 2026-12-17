using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Infrastructure.Services;

/// <summary>
/// SQL Server application lock (sp_getapplock) owned by a transaction: concurrent callers for the same resource
/// queue up, so each one sees the data the previous one committed. Works across API instances on the same database.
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
            var granted = await db.Database
                .SqlQuery<int>($"DECLARE @r int; EXEC @r = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000; SELECT @r AS [Value]")
                .ToListAsync(ct);
            if (granted.Count == 0 || granted[0] < 0)
                throw new ConflictException("Someone else is updating this right now. Please try again.");
            var result = await work();
            await tx.CommitAsync(ct);
            return result;
        });
    }
}
