using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Infrastructure.Services;

/// <summary>
/// Server-side session check backing <see cref="ISessionGuard"/>. The per-user "revoked before" moment is stored in the
/// existing AppSettings table (key "Auth.RevokedBefore:{userId}"), so it survives API restarts without a schema change.
/// A token is accepted only while its role, agent link, organization, internal-office flag and must-change-password flag
/// still match the account, so an edited or outdated token cannot reach another organization or skip a password change.
/// Lookups are cached for a few seconds; changes made through this API instance take effect immediately.
/// </summary>
public sealed class SessionGuard(AppDbContext db, IMemoryCache cache) : ISessionGuard
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(20);
    public static string SettingKey(int userId) => $"Auth.RevokedBefore:{userId}";
    private static string CacheKey(int userId) => $"session-guard:{userId}";

    private sealed record Snapshot(bool Active, string? Role, int? AgentId, int? OrganizationId, bool InternalOrganization, bool MustChangePassword, DateTime? RevokedBefore);

    public async Task<bool> IsValidAsync(SessionClaims claims, CancellationToken ct = default)
    {
        var snap = await cache.GetOrCreateAsync(CacheKey(claims.UserId), async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheFor;
            var user = await db.Users.IgnoreTenant().AsNoTracking().Where(u => u.Id == claims.UserId)
                .Select(u => new
                {
                    u.IsActive, Role = u.Role != null ? u.Role.Name : null, u.AgentId, u.OrganizationId, u.MustChangePassword,
                    Internal = u.Organization != null && u.Organization.IsInternal
                }).FirstOrDefaultAsync(ct);
            if (user is null) return new Snapshot(false, null, null, null, false, false, null);
            var key = SettingKey(claims.UserId);
            var raw = await db.AppSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(ct);
            DateTime? revoked = DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var r) ? r : null;
            return new Snapshot(user.IsActive, user.Role, user.AgentId, user.OrganizationId, user.Internal, user.MustChangePassword, revoked);
        });
        if (snap is null || !snap.Active) return false;
        if (!string.Equals(snap.Role, claims.Role, StringComparison.Ordinal)) return false;
        if (snap.AgentId != claims.AgentId) return false;
        if (snap.OrganizationId != claims.OrganizationId || snap.InternalOrganization != claims.InternalOrganization) return false;
        // A token without the flag is refused while a temporary password is pending (the flag in an old token after the change is harmless).
        if (snap.MustChangePassword && !claims.MustChangePassword) return false;
        // issuedAtUtc comes from the token's millisecond "iat_ms" claim (or "iat" for older tokens).
        return snap.RevokedBefore is not { } before || claims.IssuedAtUtc > before;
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
