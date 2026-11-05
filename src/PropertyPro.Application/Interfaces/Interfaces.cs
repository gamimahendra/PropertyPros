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
