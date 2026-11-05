namespace PropertyPro.Domain.Common;

/// <summary>Base type for all persisted entities: identity + audit timestamps.</summary>
public abstract class BaseEntity
{
    public int Id { get; set; }
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    public DateTime? ModifiedDate { get; set; }
}

/// <summary>Entities that are soft-deleted (archived) instead of physically removed.</summary>
public abstract class SoftDeleteEntity : BaseEntity
{
    public bool IsDeleted { get; set; }
    public DateTime? DeletedDate { get; set; }
}

public static class RoleNames
{
    public const string Admin = "Admin";
    public const string Agent = "Agent";
    public const string Sales = "Sales";
    /// <summary>Website visitor account (favourites, pre-filled enquiries). No admin access.</summary>
    public const string Customer = "Customer";

    /// <summary>Staff roles that may use the admin area.</summary>
    public static readonly string[] All = [Admin, Agent, Sales];
}
