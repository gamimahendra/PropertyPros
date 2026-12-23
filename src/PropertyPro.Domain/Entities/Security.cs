using PropertyPro.Domain.Common;

namespace PropertyPro.Domain.Entities;

public class Role : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public ICollection<User> Users { get; set; } = new List<User>();
}

public class User : BaseEntity
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string NormalizedEmail { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string PasswordHash { get; set; } = string.Empty;
    public int RoleId { get; set; }
    public Role? Role { get; set; }
    /// <summary>Set for users with the Agent role; links the login to the agent profile.</summary>
    public int? AgentId { get; set; }
    public Agent? Agent { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginDate { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTime? LockoutEnd { get; set; }
    /// <summary>Staff: owning organization. Null for website (Customer) accounts.</summary>
    public int? OrganizationId { get; set; }
    public Organization? Organization { get; set; }
    /// <summary>A temporary password was assigned: the API allows nothing but a password change until it is replaced.</summary>
    public bool MustChangePassword { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public int? UserId { get; set; }
    public string? UserName { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
    public int? OrganizationId { get; set; }
}
