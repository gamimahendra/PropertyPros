using PropertyPro.Domain.Common;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Domain.Entities;

public class Agent : SoftDeleteEntity, ITenantOwned
{
    /// <summary>Owning organization (tenant).</summary>
    public int OrganizationId { get; set; }
    public Organization? Organization { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Designation { get; set; } = "Property Consultant";
    public string Phone { get; set; } = string.Empty;
    public string? WhatsApp { get; set; }
    public string Email { get; set; } = string.Empty;
    public string? PhotoUrl { get; set; }
    public string? Bio { get; set; }
    public int ExperienceYears { get; set; }
    public string? Languages { get; set; }
    public string? Specialization { get; set; }
    public string? ReraNumber { get; set; }
    public bool IsActive { get; set; } = true;
    public decimal? MonthlyTarget { get; set; }

    public User? User { get; set; }
    public ICollection<Property> Properties { get; set; } = new List<Property>();
    public ICollection<Lead> Leads { get; set; } = new List<Lead>();
    public ICollection<SiteVisit> SiteVisits { get; set; } = new List<SiteVisit>();
    public ICollection<Deal> Deals { get; set; } = new List<Deal>();
}

public class Customer : SoftDeleteEntity, ITenantOwned
{
    /// <summary>Owning organization (tenant).</summary>
    public int OrganizationId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? AlternatePhone { get; set; }
    public string? Email { get; set; }
    public CustomerType CustomerType { get; set; } = CustomerType.Buyer;
    public string? City { get; set; }
    public string? Requirement { get; set; }
    public decimal? BudgetMin { get; set; }
    public decimal? BudgetMax { get; set; }
    /// <summary>Comma-separated preferred locations, e.g. "Shela, Bopal".</summary>
    public string? PreferredLocation { get; set; }
    /// <summary>Comma-separated <see cref="PropertyType"/> names, e.g. "Villa,Penthouse".</summary>
    public string? PreferredPropertyTypes { get; set; }
    public int? PreferredBhk { get; set; }
    public LeadSource Source { get; set; } = LeadSource.Website;
    public string? Notes { get; set; }
    public int? AssignedAgentId { get; set; }
    public Agent? AssignedAgent { get; set; }
    public DateTime? LastActivityDate { get; set; }

    public IReadOnlyList<PropertyType> PreferredTypeList() =>
        (PreferredPropertyTypes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => Enum.TryParse<PropertyType>(t, out var v) ? v : (PropertyType?)null).Where(t => t.HasValue).Select(t => t!.Value).Distinct().ToList();

    public ICollection<Lead> Leads { get; set; } = new List<Lead>();
    public ICollection<SiteVisit> SiteVisits { get; set; } = new List<SiteVisit>();
    public ICollection<FollowUp> FollowUps { get; set; } = new List<FollowUp>();
}

public class Lead : SoftDeleteEntity, ITenantOwned
{
    /// <summary>Owning organization (tenant).</summary>
    public int OrganizationId { get; set; }
    public string LeadCode { get; set; } = string.Empty;
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? PropertyId { get; set; }
    public Property? Property { get; set; }

    public string? Requirement { get; set; }
    public PropertyPurpose? Purpose { get; set; }
    public decimal? BudgetMin { get; set; }
    public decimal? BudgetMax { get; set; }
    public string? PreferredLocation { get; set; }
    public PropertyType? PropertyType { get; set; }
    public int? Bhk { get; set; }

    public LeadSource Source { get; set; } = LeadSource.Website;
    public int? AssignedAgentId { get; set; }
    public Agent? AssignedAgent { get; set; }
    public LeadStatus Status { get; set; } = LeadStatus.New;
    public LeadPriority Priority { get; set; } = LeadPriority.Medium;
    public DateTime? NextFollowUpDate { get; set; }
    /// <summary>Latest call / WhatsApp / email / meeting / stage change recorded on the lead.</summary>
    public DateTime? LastContactDate { get; set; }
    public string? Notes { get; set; }
    public string? LostReason { get; set; }
    public DateTime? ConvertedDate { get; set; }
    public DateTime? StatusChangedDate { get; set; }
    public int? CreatedByUserId { get; set; }

    public ICollection<LeadActivity> Activities { get; set; } = new List<LeadActivity>();
    public ICollection<FollowUp> FollowUps { get; set; } = new List<FollowUp>();
    public ICollection<SiteVisit> SiteVisits { get; set; } = new List<SiteVisit>();
}

public class LeadActivity : BaseEntity
{
    public int LeadId { get; set; }
    public Lead? Lead { get; set; }
    public LeadActivityType ActivityType { get; set; }
    public string Description { get; set; } = string.Empty;
    public int? CreatedByUserId { get; set; }
    public User? CreatedBy { get; set; }
}

public class SiteVisit : SoftDeleteEntity, ITenantOwned
{
    /// <summary>Owning organization (tenant).</summary>
    public int OrganizationId { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public int? LeadId { get; set; }
    public Lead? Lead { get; set; }
    public int? AgentId { get; set; }
    public Agent? Agent { get; set; }
    public DateTime VisitDate { get; set; }
    public int DurationMinutes { get; set; } = 60;
    public SiteVisitStatus Status { get; set; } = SiteVisitStatus.Scheduled;
    public string? Notes { get; set; }
    public string? Feedback { get; set; }
    public int? Rating { get; set; }
}

/// <summary>A reminder linked to a lead, or (when LeadId is null) directly to a customer.</summary>
public class FollowUp : SoftDeleteEntity, ITenantOwned
{
    /// <summary>Owning organization (tenant).</summary>
    public int OrganizationId { get; set; }
    public int? LeadId { get; set; }
    public Lead? Lead { get; set; }
    public string Title { get; set; } = string.Empty;
    public LeadPriority Priority { get; set; } = LeadPriority.Medium;
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? AssignedAgentId { get; set; }
    public Agent? AssignedAgent { get; set; }
    public FollowUpType FollowUpType { get; set; } = FollowUpType.Call;
    public DateTime DueDate { get; set; }
    public FollowUpStatus Status { get; set; } = FollowUpStatus.Pending;
    public string? Notes { get; set; }
    public string? Outcome { get; set; }
    public DateTime? CompletedDate { get; set; }
}

/// <summary>A closed sale / rental, created when a lead is converted.</summary>
public class Deal : BaseEntity, ITenantOwned
{
    /// <summary>Owning organization (tenant).</summary>
    public int OrganizationId { get; set; }
    public int LeadId { get; set; }
    public Lead? Lead { get; set; }
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? AgentId { get; set; }
    public Agent? Agent { get; set; }
    public PropertyPurpose DealType { get; set; }
    public decimal DealValue { get; set; }
    public decimal? Commission { get; set; }
    public DateTime ClosedDate { get; set; }
    public string? Notes { get; set; }
}
