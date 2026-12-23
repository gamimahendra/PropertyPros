using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Application.Services;
using PropertyPro.Domain.Entities;
using PropertyPro.Infrastructure.Persistence;

namespace PropertyPro.Infrastructure.Services;

/// <summary>
/// Server clock with an optional offset for testing expiry. The offset can only be changed when
/// <c>TestClock:Enabled</c> is true in configuration (never set in production), so a browser or API call cannot move time.
/// </summary>
public sealed class AppClock(IConfiguration configuration) : IClock
{
    private long _offsetTicks;
    public bool CanAdjust { get; } = configuration.GetValue<bool>("TestClock:Enabled");
    public TimeSpan Offset => CanAdjust ? TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks)) : TimeSpan.Zero;
    public DateTime UtcNow => DateTime.UtcNow + Offset;
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(UtcNow, BusinessTime.TimeZone));

    public void SetOffset(TimeSpan offset)
    {
        if (!CanAdjust) throw new ForbiddenException("The test clock is disabled on this server.");
        Interlocked.Exchange(ref _offsetTicks, offset.Ticks);
    }
}

/// <summary>
/// Reads an organization's plan, dates and modules (cached for 20 seconds; changes made through this API apply at once)
/// and computes its state for "today" from <see cref="IClock"/>. The state is never taken from the browser.
/// </summary>
public sealed class SubscriptionAccess(AppDbContext db, IMemoryCache cache, IClock clock) : ISubscriptionAccess
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(20);
    private static string Key(int id) => $"org-access:{id}";

    private sealed record Raw(int Id, string Name, string Type, bool IsInternal, string Status, int? PlanId, string? PlanName,
        DateOnly? Start, DateOnly? End, IReadOnlySet<string> Features, PlanLimits Limits);

    public async Task<OrganizationAccess?> GetAsync(int organizationId, CancellationToken ct = default)
    {
        var raw = await cache.GetOrCreateAsync(Key(organizationId), async e =>
        {
            e.AbsoluteExpirationRelativeToNow = CacheFor;
            return await LoadAsync(organizationId, ct);
        });
        if (raw is null) return null;
        var today = clock.Today;
        var state = SubscriptionRules.State(raw.Status, raw.IsInternal, raw.End, today);
        int? remaining = raw.IsInternal || raw.End is null ? null : SubscriptionRules.RemainingDays(raw.End.Value, today);
        return new OrganizationAccess(raw.Id, raw.Name, raw.Type, raw.IsInternal, raw.Status, raw.PlanId, raw.PlanName, raw.Start, raw.End,
            state, remaining, raw.Features, raw.Limits);
    }

    private async Task<Raw?> LoadAsync(int id, CancellationToken ct)
    {
        var o = await db.Organizations.AsNoTracking().Include(x => x.Plan).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (o is null) return null;
        var features = o.IsInternal ? PlanFeatures.All.ToHashSet() : PlanFeatures.Parse(o.FeatureOverrides ?? o.Plan?.Features);
        var limits = new PlanLimits(o.MaxPropertiesOverride ?? o.Plan?.MaxProperties, o.MaxProjectsOverride ?? o.Plan?.MaxProjects,
            o.MaxUsersOverride ?? o.Plan?.MaxUsers, o.MaxAgentsOverride ?? o.Plan?.MaxAgents);
        return new Raw(o.Id, o.Name, o.OrganizationType, o.IsInternal, o.Status, o.PlanId, o.Plan?.Name, o.SubscriptionStartDate, o.SubscriptionEndDate, features, limits);
    }

    public async Task InvalidateAsync(int organizationId, CancellationToken ct = default)
    {
        cache.Remove(Key(organizationId));
        await RefreshListingVisibilityAsync(ct);
    }

    public async Task<int> InternalOrganizationIdAsync(CancellationToken ct = default) =>
        await cache.GetOrCreateAsync("org-internal-id", async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            return await db.Organizations.AsNoTracking().Where(o => o.IsInternal).OrderBy(o => o.Id).Select(o => o.Id).FirstOrDefaultAsync(ct);
        });

    public async Task RefreshListingVisibilityAsync(CancellationToken ct = default)
    {
        var today = clock.Today;
        var defaultAfterExpiry = (await PlatformSettingsStore.GetAsync(db, ct)).PublicListingsAfterExpiry;
        var orgs = await db.Organizations.Include(o => o.Plan).ToListAsync(ct);
        var changed = false;
        foreach (var o in orgs)
        {
            var features = PlanFeatures.Parse(o.FeatureOverrides ?? o.Plan?.Features);
            var state = SubscriptionRules.State(o.Status, o.IsInternal, o.SubscriptionEndDate, today);
            var visible = o.IsInternal
                || (o.Status == OrganizationStatuses.Active && features.Contains(PlanFeatures.PublicListing)
                    && (state == AccessStates.Active || (state == AccessStates.Expired && (o.PublicListingsAfterExpiry ?? defaultAfterExpiry))));
            if (o.ListingsVisible != visible) { o.ListingsVisible = visible; changed = true; }
        }
        if (!changed) return;
        try { await db.SaveChangesAsync(ct); }
        // Another request changed an organization at the same moment; the next refresh (every few minutes or on the next change) catches up.
        catch (DbUpdateConcurrencyException) { }
    }
}
