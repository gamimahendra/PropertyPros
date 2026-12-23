namespace PropertyPro.Application.Interfaces;

/// <summary>
/// Which organization's data the current request may see. Staff requests are restricted to the organization in their
/// (server-validated) token. Anonymous requests, website customers and background work are "unrestricted" but only reach
/// public endpoints; public listings are further limited to organizations whose listings are visible.
/// </summary>
public interface ITenantContext
{
    /// <summary>The organization the request is restricted to; null when unrestricted.</summary>
    int? OrganizationId { get; }
    bool Unrestricted { get; }
    /// <summary>The caller belongs to the PropertyPro internal organization (also sees records with no organization, such as website accounts).</summary>
    bool IsInternalOrganization { get; }
    /// <summary>Acts inside one organization until disposed (public forms for a builder's listing, Super Admin creating an organization's admin).</summary>
    IDisposable Use(int organizationId, bool isInternal = false);
}

/// <summary>Server clock. In testing it can be moved forward with an offset; production always uses the real time.</summary>
public interface IClock
{
    DateTime UtcNow { get; }
    /// <summary>Today's date in the business time zone (India Standard Time).</summary>
    DateOnly Today { get; }
    TimeSpan Offset { get; }
    bool CanAdjust { get; }
    void SetOffset(TimeSpan offset);
}

public sealed record PlanLimits(int? MaxProperties, int? MaxProjects, int? MaxUsers, int? MaxAgents);

/// <summary>Subscription state of one organization as of "today".</summary>
public sealed record OrganizationAccess(
    int OrganizationId, string Name, string OrganizationType, bool IsInternal, string Status,
    int? PlanId, string? PlanName, DateOnly? StartDate, DateOnly? EndDate,
    string State, int? RemainingDays, IReadOnlySet<string> Features, PlanLimits Limits)
{
    public bool IsOperational => State == AccessStates.Active;
    public bool HasFeature(string feature) => IsInternal || Features.Contains(feature);
}

public static class AccessStates
{
    public const string Active = "Active";
    public const string Expired = "Expired";
    /// <summary>Approved, but no subscription period assigned yet: treated like expired (read-only).</summary>
    public const string NoPlan = "NoPlan";
    public const string Suspended = "Suspended";
    public const string PendingApproval = "PendingApproval";
    public const string Rejected = "Rejected";
}

public interface ISubscriptionAccess
{
    Task<OrganizationAccess?> GetAsync(int organizationId, CancellationToken ct = default);
    /// <summary>Re-reads the organization on the next request and refreshes its public listing visibility.</summary>
    Task InvalidateAsync(int organizationId, CancellationToken ct = default);
    Task<int> InternalOrganizationIdAsync(CancellationToken ct = default);
    /// <summary>Recomputes Organizations.ListingsVisible for every organization (expiry is date-driven).</summary>
    Task RefreshListingVisibilityAsync(CancellationToken ct = default);
}
