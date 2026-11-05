using System.ComponentModel.DataAnnotations;
using PropertyPro.Application.Common;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Dtos;

// ───────────────────────── Leads ─────────────────────────

public class LeadQuery : PagedQuery
{
    public List<LeadStatus>? Status { get; set; }
    public int? AgentId { get; set; }
    public LeadSource? Source { get; set; }
    public LeadPriority? Priority { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public decimal? BudgetMin { get; set; }
    public decimal? BudgetMax { get; set; }
    public string? Location { get; set; }
    public int? CustomerId { get; set; }
    public int? PropertyId { get; set; }
    public bool? FollowUpDue { get; set; }
}

public record LeadListItemDto
{
    public int Id { get; init; }
    public string LeadCode { get; init; } = "";
    public int CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string CustomerPhone { get; init; } = "";
    public string? CustomerEmail { get; init; }
    public int? PropertyId { get; init; }
    public string? PropertyTitle { get; init; }
    public string? PropertySlug { get; init; }
    public string? Requirement { get; init; }
    public PropertyPurpose? Purpose { get; init; }
    public decimal? BudgetMin { get; init; }
    public decimal? BudgetMax { get; init; }
    public string? PreferredLocation { get; init; }
    public PropertyType? PropertyType { get; init; }
    public int? Bhk { get; init; }
    public LeadSource Source { get; init; }
    public int? AssignedAgentId { get; init; }
    public string? AssignedAgentName { get; init; }
    public LeadStatus Status { get; init; }
    public LeadPriority Priority { get; init; }
    public DateTime? NextFollowUpDate { get; init; }
    public DateTime? LastContactDate { get; init; }
    public string? Notes { get; init; }
    public DateTime CreatedDate { get; init; }
    public DateTime? ModifiedDate { get; init; }
}

public record LeadActivityDto(int Id, LeadActivityType ActivityType, string Description, string? CreatedBy, DateTime CreatedDate);

public record LeadDetailDto
{
    public LeadListItemDto Lead { get; init; } = new();
    public string? LostReason { get; init; }
    public DateTime? ConvertedDate { get; init; }
    public IReadOnlyList<LeadActivityDto> Activities { get; init; } = [];
    public IReadOnlyList<FollowUpDto> FollowUps { get; init; } = [];
    public IReadOnlyList<SiteVisitDto> SiteVisits { get; init; } = [];
    public DealDto? Deal { get; init; }
}

public class LeadUpsertDto : IValidatableObject
{
    /// <summary>Existing customer. When null, a new customer is created from the fields below.</summary>
    public int? CustomerId { get; set; }
    [StringLength(120)] public string? CustomerName { get; set; }
    [Phone, StringLength(20)] public string? CustomerPhone { get; set; }
    [EmailAddress, StringLength(150)] public string? CustomerEmail { get; set; }

    public int? PropertyId { get; set; }
    [StringLength(500)] public string? Requirement { get; set; }
    public PropertyPurpose? Purpose { get; set; }
    [Range(0, 10_000_000_000)] public decimal? BudgetMin { get; set; }
    [Range(0, 10_000_000_000)] public decimal? BudgetMax { get; set; }
    [StringLength(150)] public string? PreferredLocation { get; set; }
    public PropertyType? PropertyType { get; set; }
    [Range(1, 20)] public int? Bhk { get; set; }
    public LeadSource Source { get; set; } = LeadSource.Direct;
    public int? AssignedAgentId { get; set; }
    public LeadStatus Status { get; set; } = LeadStatus.New;
    public LeadPriority Priority { get; set; } = LeadPriority.Medium;
    public DateTime? NextFollowUpDate { get; set; }
    [StringLength(2000)] public string? Notes { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (CustomerId is null && (string.IsNullOrWhiteSpace(CustomerName) || string.IsNullOrWhiteSpace(CustomerPhone)))
            yield return new ValidationResult("Select a customer or enter the new customer's name and phone.", [nameof(CustomerId)]);
        if (BudgetMin.HasValue && BudgetMax.HasValue && BudgetMin > BudgetMax)
            yield return new ValidationResult("Minimum budget cannot exceed maximum budget.", [nameof(BudgetMin)]);
    }
}

public record LeadStatusChangeDto([Required] LeadStatus Status, [StringLength(500)] string? Note);
public record LeadPriorityDto([Required] LeadPriority Priority);
public record LeadAssignDto(int? AgentId);
public record LeadNoteDto([Required, StringLength(2000, MinimumLength = 2)] string Note, LeadActivityType ActivityType = LeadActivityType.Note);
public record LeadLostDto([Required, StringLength(500, MinimumLength = 3)] string Reason);

public class LeadConvertDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Select the property that was sold or rented.")]
    public int PropertyId { get; set; }
    [Range(1, 10_000_000_000)] public decimal DealValue { get; set; }
    [Range(0, 1_000_000_000)] public decimal? Commission { get; set; }
    public DateTime? ClosedDate { get; set; }
    [StringLength(1000)] public string? Notes { get; set; }
}

public record PipelineStageDto(LeadStatus Status, int Count, decimal Value);

public record DealDto(int Id, int LeadId, int PropertyId, string PropertyTitle, int CustomerId, string CustomerName, int? AgentId, string? AgentName, PropertyPurpose DealType, decimal DealValue, decimal? Commission, DateTime ClosedDate);

// ───────────────────────── Customers ─────────────────────────

public class CustomerQuery : PagedQuery
{
    public CustomerType? CustomerType { get; set; }
    public LeadSource? Source { get; set; }
    public string? City { get; set; }
    public int? AgentId { get; set; }
}

public record CustomerListItemDto
{
    public int Id { get; init; }
    public string FullName { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? Email { get; init; }
    public CustomerType CustomerType { get; init; }
    public string? City { get; init; }
    public string? Requirement { get; init; }
    public decimal? BudgetMin { get; init; }
    public decimal? BudgetMax { get; init; }
    public string? PreferredLocation { get; init; }
    public IReadOnlyList<PropertyType> PreferredPropertyTypes { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public string? PreferredTypesRaw { get; init; }
    public LeadSource Source { get; init; }
    public int? AssignedAgentId { get; init; }
    public string? AssignedAgentName { get; init; }
    public int EnquiryCount { get; init; }
    public DateTime? LastActivityDate { get; init; }
    public DateTime CreatedDate { get; init; }
}

public record CustomerActivityDto(DateTime Date, string Type, string Title, string? Description, string? By);

public record CustomerProfileDto
{
    public CustomerDetailDto Customer { get; init; } = new();
    public IReadOnlyList<PropertyCardDto> InterestedProperties { get; init; } = [];
    public IReadOnlyList<LeadListItemDto> Enquiries { get; init; } = [];
    public IReadOnlyList<SiteVisitDto> SiteVisits { get; init; } = [];
    public IReadOnlyList<FollowUpDto> FollowUps { get; init; } = [];
    public IReadOnlyList<CustomerActivityDto> Activity { get; init; } = [];
}

public record CustomerDetailDto
{
    public int Id { get; init; }
    public string FullName { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? AlternatePhone { get; init; }
    public string? Email { get; init; }
    public CustomerType CustomerType { get; init; }
    public string? City { get; init; }
    public string? Requirement { get; init; }
    public decimal? BudgetMin { get; init; }
    public decimal? BudgetMax { get; init; }
    public string? PreferredLocation { get; init; }
    /// <summary>First of <see cref="PreferredPropertyTypes"/> (kept for older clients).</summary>
    public PropertyType? PreferredPropertyType { get; init; }
    public IReadOnlyList<PropertyType> PreferredPropertyTypes { get; init; } = [];
    public int? PreferredBhk { get; init; }
    public LeadSource Source { get; init; }
    public string? Notes { get; init; }
    public int? AssignedAgentId { get; init; }
    public string? AssignedAgentName { get; init; }
    public DateTime CreatedDate { get; init; }
    public DateTime? LastActivityDate { get; init; }
}

public class CustomerUpsertDto : IValidatableObject
{
    [Required, StringLength(120, MinimumLength = 2)] public string FullName { get; set; } = "";
    [Required, RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] public string Phone { get; set; } = "";
    [RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] public string? AlternatePhone { get; set; }
    [EmailAddress, StringLength(150)] public string? Email { get; set; }
    public CustomerType CustomerType { get; set; } = CustomerType.Buyer;
    [StringLength(80)] public string? City { get; set; }
    [StringLength(500)] public string? Requirement { get; set; }
    [Range(0, 10_000_000_000)] public decimal? BudgetMin { get; set; }
    [Range(0, 10_000_000_000)] public decimal? BudgetMax { get; set; }
    [StringLength(300)] public string? PreferredLocation { get; set; }
    public PropertyType? PreferredPropertyType { get; set; }
    /// <summary>All property types the customer is interested in.</summary>
    public List<PropertyType>? PreferredPropertyTypes { get; set; }
    [Range(1, 20)] public int? PreferredBhk { get; set; }
    public LeadSource Source { get; set; } = LeadSource.Direct;
    [StringLength(2000)] public string? Notes { get; set; }
    public int? AssignedAgentId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(FullName) || FullName.Trim().Length < 2)
            yield return new ValidationResult("Name is required.", [nameof(FullName)]);
        if (BudgetMin.HasValue && BudgetMax.HasValue && BudgetMin > BudgetMax)
            yield return new ValidationResult("Minimum budget cannot exceed maximum budget.", [nameof(BudgetMin)]);
    }
}

// ───────────────────────── Site visits ─────────────────────────

public class SiteVisitQuery : PagedQuery
{
    public List<SiteVisitStatus>? Status { get; set; }
    public int? AgentId { get; set; }
    public int? PropertyId { get; set; }
    public int? CustomerId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

public record SiteVisitDto
{
    public int Id { get; init; }
    public int CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string CustomerPhone { get; init; } = "";
    public int PropertyId { get; init; }
    public string PropertyTitle { get; init; } = "";
    public string? PropertyLocality { get; init; }
    public string? PropertySlug { get; init; }
    public int? LeadId { get; init; }
    public int? AgentId { get; init; }
    public string? AgentName { get; init; }
    public DateTime VisitDate { get; init; }
    public int DurationMinutes { get; init; }
    public SiteVisitStatus Status { get; init; }
    public string? Notes { get; init; }
    public string? Feedback { get; init; }
    public int? Rating { get; init; }
    public DateTime CreatedDate { get; init; }
}

public class SiteVisitUpsertDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Customer is required.")] public int CustomerId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Property is required.")] public int PropertyId { get; set; }
    public int? LeadId { get; set; }
    public int? AgentId { get; set; }
    [Required] public DateTime VisitDate { get; set; }
    [Range(15, 480)] public int DurationMinutes { get; set; } = 60;
    public SiteVisitStatus Status { get; set; } = SiteVisitStatus.Scheduled;
    [StringLength(1000)] public string? Notes { get; set; }
}

public record SiteVisitStatusDto([Required] SiteVisitStatus Status, [StringLength(1000)] string? Feedback, [Range(1, 5)] int? Rating);
public record RescheduleDto([Required] DateTime NewDate, [StringLength(500)] string? Reason);

// ───────────────────────── Follow-ups ─────────────────────────

public class FollowUpQuery : PagedQuery
{
    /// <summary>today | overdue | upcoming | completed | all</summary>
    public string? Bucket { get; set; }
    public int? AgentId { get; set; }
    public int? LeadId { get; set; }
    public int? CustomerId { get; set; }
    public FollowUpType? Type { get; set; }
    public LeadPriority? Priority { get; set; }
}

public record FollowUpDto
{
    public int Id { get; init; }
    public string Title { get; init; } = "";
    public LeadPriority Priority { get; init; }
    /// <summary>"lead" or "customer".</summary>
    public string LinkedTo { get; init; } = "lead";
    public int? LeadId { get; init; }
    public string? LeadCode { get; init; }
    public LeadStatus? LeadStatus { get; init; }
    public int CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string CustomerPhone { get; init; } = "";
    public string? CustomerEmail { get; init; }
    public string? PropertyTitle { get; init; }
    public int? AssignedAgentId { get; init; }
    public string? AssignedAgentName { get; init; }
    public FollowUpType FollowUpType { get; init; }
    public DateTime DueDate { get; init; }
    public FollowUpStatus Status { get; init; }
    public string? Notes { get; init; }
    public string? Outcome { get; init; }
    public DateTime? CompletedDate { get; init; }
    public bool IsOverdue { get; init; }
}

public class FollowUpUpsertDto : IValidatableObject
{
    [StringLength(120)] public string? Title { get; set; }
    /// <summary>"lead" (default when LeadId is set) or "customer".</summary>
    public string? LinkedTo { get; set; }
    public int? LeadId { get; set; }
    public int? CustomerId { get; set; }
    public int? AssignedAgentId { get; set; }
    public FollowUpType FollowUpType { get; set; } = FollowUpType.Call;
    public LeadPriority? Priority { get; set; }
    [Required] public DateTime DueDate { get; set; }
    [StringLength(1000)] public string? Notes { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var toCustomer = string.Equals(LinkedTo, "customer", StringComparison.OrdinalIgnoreCase) || (LinkedTo is null && LeadId is null);
        if (toCustomer && CustomerId is null) yield return new ValidationResult("Select a customer.", [nameof(CustomerId)]);
        if (!toCustomer && LeadId is null) yield return new ValidationResult("Select a lead.", [nameof(LeadId)]);
    }
}

public class FollowUpCompleteDto
{
    [Required, StringLength(1000, MinimumLength = 2)] public string Outcome { get; set; } = "";
    /// <summary>Optional next follow-up so every active lead keeps a next action.</summary>
    public DateTime? NextFollowUpDate { get; set; }
    public FollowUpType? NextFollowUpType { get; set; }
    public LeadStatus? NewLeadStatus { get; set; }
}

public record FollowUpSummaryDto(int Today, int Overdue, int Upcoming, int CompletedThisWeek, int LeadsWithoutNextAction);

// ───────────────────────── Agents ─────────────────────────

public record AgentListItemDto
{
    public int Id { get; init; }
    public string FullName { get; init; } = "";
    public string Designation { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? WhatsApp { get; init; }
    public string Email { get; init; } = "";
    public string? PhotoUrl { get; init; }
    public bool IsActive { get; init; }
    public int ExperienceYears { get; init; }
    public string? Specialization { get; init; }
    public int AssignedProperties { get; init; }
    public int AssignedLeads { get; init; }
    public int SiteVisits { get; init; }
    public int Conversions { get; init; }
    public decimal SalesValue { get; init; }
    public bool HasLogin { get; init; }
}

public class AgentUpsertDto
{
    [Required, StringLength(120, MinimumLength = 2)] public string FullName { get; set; } = "";
    [Required, StringLength(80)] public string Designation { get; set; } = "Property Consultant";
    [Required, RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] public string Phone { get; set; } = "";
    [RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid WhatsApp number.")] public string? WhatsApp { get; set; }
    [Required, EmailAddress, StringLength(150)] public string Email { get; set; } = "";
    /// <summary>https URL of the photo (uploads go through /api/agents/{id}/photo in a later phase).</summary>
    [StringLength(500)] public string? PhotoUrl { get; set; }
    [StringLength(1500)] public string? Bio { get; set; }
    [Range(0, 60)] public int ExperienceYears { get; set; }
    [StringLength(150)] public string? Languages { get; set; }
    [StringLength(200)] public string? Specialization { get; set; }
    [StringLength(60)] public string? ReraNumber { get; set; }
    [Range(0, 10_000_000_000)] public decimal? MonthlyTarget { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>When provided on create, a login (Agent role) is created for this agent.</summary>
    [StringLength(100, MinimumLength = 8)] public string? LoginPassword { get; set; }
}

public record MonthlyValueDto(string Month, int Count, decimal Value);

public record AgentImpactDto(int AgentId, string AgentName, int OpenLeads, int PendingFollowUps, int UpcomingVisits, int Properties, int Customers, bool HasLogin);
public record AgentReassignDto(int? ReassignTo);

public record AgentProfileDto
{
    public AgentListItemDto Agent { get; init; } = new();
    public string? Bio { get; init; }
    public string? Languages { get; init; }
    public string? ReraNumber { get; init; }
    public decimal? MonthlyTarget { get; init; }
    public double ConversionRate { get; init; }
    public IReadOnlyList<PropertyCardDto> Properties { get; init; } = [];
    public IReadOnlyList<LeadListItemDto> RecentLeads { get; init; } = [];
    public IReadOnlyList<SiteVisitDto> UpcomingVisits { get; init; } = [];
    public IReadOnlyList<MonthlyValueDto> MonthlySales { get; init; } = [];
    public IReadOnlyList<PipelineStageDto> Pipeline { get; init; } = [];
}

// ───────────────────────── Public website forms ─────────────────────────

public class EnquiryRequest
{
    [Required, StringLength(120, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] public string Phone { get; set; } = "";
    [EmailAddress, StringLength(150)] public string? Email { get; set; }
    public int? PropertyId { get; set; }
    [StringLength(1000)] public string? Message { get; set; }
    public PropertyPurpose? Purpose { get; set; }
    public PropertyType? PropertyType { get; set; }
    public int? Bhk { get; set; }
    public decimal? BudgetMin { get; set; }
    public decimal? BudgetMax { get; set; }
    [StringLength(150)] public string? PreferredLocation { get; set; }
    public LeadSource Source { get; set; } = LeadSource.Website;
    /// <summary>Honeypot – must stay empty (bots fill every field).</summary>
    public string? Website { get; set; }
}

public class VisitRequest
{
    [Required, StringLength(120, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] public string Phone { get; set; } = "";
    [EmailAddress, StringLength(150)] public string? Email { get; set; }
    [Range(1, int.MaxValue)] public int PropertyId { get; set; }
    [Required] public DateTime PreferredDate { get; set; }
    [StringLength(500)] public string? Message { get; set; }
    public string? Website { get; set; }
}

public class ListPropertyRequest
{
    [Required, StringLength(120, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] public string Phone { get; set; } = "";
    [EmailAddress, StringLength(150)] public string? Email { get; set; }
    public PropertyPurpose Purpose { get; set; } = PropertyPurpose.Sale;
    public PropertyType PropertyType { get; set; } = PropertyType.Apartment;
    [Range(1, 20)] public int? Bhk { get; set; }
    [Range(0, 10_000_000)] public int? AreaSqFt { get; set; }
    [Range(0, 10_000_000_000)] public decimal? ExpectedPrice { get; set; }
    [Required, StringLength(150)] public string Location { get; set; } = "";
    [StringLength(1000)] public string? Details { get; set; }
    public string? Website { get; set; }
}

public class ContactRequest
{
    [Required, StringLength(120, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] public string Phone { get; set; } = "";
    [EmailAddress, StringLength(150)] public string? Email { get; set; }
    [Required, StringLength(150)] public string Subject { get; set; } = "";
    [Required, StringLength(2000, MinimumLength = 5)] public string Message { get; set; } = "";
    public string? Website { get; set; }
}

public record PublicSubmitResult(string Reference, string Message);
