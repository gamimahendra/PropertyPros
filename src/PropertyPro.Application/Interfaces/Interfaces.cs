using Microsoft.EntityFrameworkCore;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Application.Interfaces;

/// <summary>Abstraction over the EF Core context so services stay testable and independent of Infrastructure.</summary>
public interface IAppDbContext
{
    DbSet<Property> Properties { get; }
    DbSet<PropertyMedia> PropertyMedia { get; }
    DbSet<PropertyDocument> PropertyDocuments { get; }
    DbSet<Amenity> Amenities { get; }
    DbSet<PropertyAmenity> PropertyAmenities { get; }
    DbSet<Locality> Localities { get; }
    DbSet<NearbyPlace> NearbyPlaces { get; }
    DbSet<Agent> Agents { get; }
    DbSet<Customer> Customers { get; }
    DbSet<Lead> Leads { get; }
    DbSet<LeadActivity> LeadActivities { get; }
    DbSet<SiteVisit> SiteVisits { get; }
    DbSet<FollowUp> FollowUps { get; }
    DbSet<Deal> Deals { get; }
    DbSet<User> Users { get; }
    DbSet<Role> Roles { get; }
    DbSet<AuditLog> AuditLogs { get; }
    DbSet<PropertyFavorite> PropertyFavorites { get; }
    DbSet<AppSetting> AppSettings { get; }
    DbSet<PropertyVisitorQrCode> VisitorQrCodes { get; }
    DbSet<PropertyVisitor> Visitors { get; }
    DbSet<VisitorVisit> VisitorVisits { get; }
    DbSet<VisitorStatusChange> VisitorStatusHistory { get; }
    DbSet<VisitorFollowUp> VisitorFollowUps { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>The authenticated caller. Used for data scoping (agents only see their own work).</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    int? UserId { get; }
    string? UserName { get; }
    string? Role { get; }
    int? AgentId { get; }
    string? IpAddress { get; }
    bool IsAdmin { get; }
    bool IsAgent { get; }
    bool IsSales { get; }
}

public interface IAuditService
{
    Task LogAsync(string action, string entityType, object? entityId = null, string? details = null, CancellationToken ct = default, int? userId = null, string? userName = null);
}

public sealed record StoredFile(string StoredFileName, string OriginalFileName, string ContentType, long SizeBytes);

public interface IFileStorage
{
    Task<StoredFile> SaveAsync(Stream content, string originalFileName, string contentType, string folder, CancellationToken ct = default);
    Task<Stream?> OpenReadAsync(string folder, string storedFileName, CancellationToken ct = default);
    Task DeleteAsync(string folder, string storedFileName, CancellationToken ct = default);
}

public interface ITokenService
{
    (string Token, DateTime ExpiresAt) CreateToken(User user, string roleName);
}

public interface IPasswordService
{
    string Hash(User user, string password);
    bool Verify(User user, string password);
}

/// <summary>
/// Decides on every request whether a signed-in session (JWT) is still valid: the account must still exist, be active,
/// have the same role and agent link as when the token was issued, and the token must be newer than the user's last
/// "sign out everywhere" (logout, password change or reset, deactivation).
/// </summary>
public interface ISessionGuard
{
    Task<bool> IsValidAsync(int userId, string? role, int? agentId, DateTime issuedAtUtc, CancellationToken ct = default);
    /// <summary>Invalidates every token issued to the user up to now.</summary>
    Task RevokeAllAsync(int userId, CancellationToken ct = default);
    /// <summary>Re-reads the user on their next request (after a role, agent link or active-flag change).</summary>
    void Forget(int userId);
}

/// <summary>
/// Runs work while holding a database-wide exclusive lock on a named resource, inside one transaction, so a
/// "check then write" rule (no double booking, no double sale) holds even when requests arrive at the same moment.
/// </summary>
public interface IExclusiveLock
{
    Task<T> RunAsync<T>(string resource, Func<Task<T>> work, CancellationToken ct = default);
}
