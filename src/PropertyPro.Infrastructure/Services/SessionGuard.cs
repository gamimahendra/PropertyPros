using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Infrastructure.Services;

/// <summary>
/// Server-side session check backing <see cref="ISessionGuard"/>. The per-user "revoked before" moment is stored in the
/// existing AppSettings table (key "Auth.RevokedBefore:{userId}"), so it survives API restarts without a schema change.
/// Lookups are cached for a few seconds; changes made through this API instance take effect immediately.
/// </summary>
public sealed class SessionGuard(AppDbContext db, IMemoryCache cache) : ISessionGuard
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(20);
    public static string SettingKey(int userId) => $"Auth.RevokedBefore:{userId}";
    private static string CacheKey(int userId) => $"session-guard:{userId}";

    private sealed record Snapshot(bool Active, string? Role, int? AgentId, DateTime? RevokedBefore);

    public async Task<bool> IsValidAsync(int userId, string? role, int? agentId, DateTime issuedAtUtc, CancellationToken ct = default)
    {
        var snap = await cache.GetOrCreateAsync(CacheKey(userId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheFor;
            var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
                .Select(u => new { u.IsActive, Role = u.Role != null ? u.Role.Name : null, u.AgentId }).FirstOrDefaultAsync(ct);
            if (user is null) return new Snapshot(false, null, null, null);
            var key = SettingKey(userId);
            var raw = await db.AppSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(ct);
            DateTime? revoked = DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var r) ? r : null;
            return new Snapshot(user.IsActive, user.Role, user.AgentId, revoked);
        });
        if (snap is null || !snap.Active) return false;
        if (!string.Equals(snap.Role, role, StringComparison.Ordinal)) return false;
        if (snap.AgentId != agentId) return false;
        // issuedAtUtc comes from the token's millisecond "iat_ms" claim (or "iat" for older tokens).
        return snap.RevokedBefore is not { } before || issuedAtUtc > before;
    }

    public async Task RevokeAllAsync(int userId, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var cutoff = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
        var key = SettingKey(userId);
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (row is null) { row = new AppSetting { Key = key }; db.AppSettings.Add(row); }
        row.Value = cutoff.ToString("O", CultureInfo.InvariantCulture);
        row.ModifiedDate = now;
        await db.SaveChangesAsync(ct);
        Forget(userId);
    }

    /// <summary>Drops the cached snapshot so a change to the user (role, active flag) applies on the next request.</summary>
    public void Forget(int userId) => cache.Remove(CacheKey(userId));
}
