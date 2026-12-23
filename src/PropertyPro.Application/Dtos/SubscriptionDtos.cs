using System.ComponentModel.DataAnnotations;
using PropertyPro.Application.Common;

namespace PropertyPro.Application.Dtos;

// ───────────── Plans ─────────────

public record PlanDto(int Id, string Code, string Name, string? Description, string DurationUnit, int DurationValue, decimal Price,
    decimal DiscountAmount, decimal FinalPrice, int? MaxProperties, int? MaxProjects, int? MaxUsers, int? MaxAgents,
    IReadOnlyList<string> Features, bool IsTrial, bool IsCustom, bool IsActive, int SortOrder, int OrganizationCount);

public class PlanUpsertDto
{
    [Required, StringLength(40, MinimumLength = 2), RegularExpression("^[A-Za-z0-9_-]+$", ErrorMessage = "Use letters, numbers, - or _ only.")]
    public string Code { get; set; } = "";
    [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = "";
    [StringLength(500)] public string? Description { get; set; }
    [Required] public string DurationUnit { get; set; } = "Months";
    [Range(1, 3650)] public int DurationValue { get; set; } = 1;
    [Range(0, 100_000_000)] public decimal Price { get; set; }
    [Range(0, 100_000_000)] public decimal DiscountAmount { get; set; }
    [Range(0, 1_000_000)] public int? MaxProperties { get; set; }
    [Range(0, 1_000_000)] public int? MaxProjects { get; set; }
    [Range(0, 1_000_000)] public int? MaxUsers { get; set; }
    [Range(0, 1_000_000)] public int? MaxAgents { get; set; }
    public List<string> Features { get; set; } = [];
    public bool IsTrial { get; set; }
    public bool IsCustom { get; set; }
    public bool IsActive { get; set; } = true;
    [Range(0, 1000)] public int SortOrder { get; set; }
}

// ───────────── Organizations ─────────────

public class OrganizationQuery : PagedQuery
{
    public string? Type { get; set; }
    public string? Status { get; set; }
    public int? PlanId { get; set; }
    /// <summary>Dashboard card: all, builders, brokers, pending, trial, paid, expiring15, expiring7, expiringToday, expired, suspended, outstanding.</summary>
    public string? Card { get; set; }
    public DateOnly? ExpiryFrom { get; set; }
    public DateOnly? ExpiryTo { get; set; }
}

public record OrganizationRowDto(int Id, string Name, string OrganizationType, string AdminName, string Email, string Mobile, string? City,
    int? PlanId, string? PlanName, DateOnly? StartDate, DateOnly? EndDate, int? RemainingDays, string State, string Status,
    decimal SubscriptionAmount, decimal PaidAmount, decimal PendingAmount, decimal OutstandingAmount, bool IsTrial, bool IsInternal,
    string RegistrationSource, DateTime CreatedDate);

public record PlatformSummaryDto(int TotalOrganizations, int Builders, int Brokers, int PendingApprovals, int ActiveTrials, int ActivePaid,
    int Expiring15, int Expiring7, int ExpiringToday, int Expired, int Suspended, decimal TotalRevenue, decimal MonthRevenue,
    decimal Outstanding, DateOnly Today, IReadOnlyList<OrganizationRowDto> ExpiringSoon, IReadOnlyList<OrganizationRowDto> Pending);

public record UsageDto(int Properties, int? MaxProperties, int Users, int? MaxUsers, int Agents, int? MaxAgents, int? MaxProjects);

public record SubscriptionTermDto(int Id, int? PlanId, string PlanName, string Action, DateOnly StartDate, DateOnly EndDate, decimal Amount,
    decimal DiscountAmount, decimal FinalAmount, decimal PaidAmount, decimal PendingAmount, decimal OutstandingAmount, bool IsTrial,
    string InvoiceNumber, string Status, DateTime CreatedDate, string? Remarks);

public record PaymentDto(int Id, int SubscriptionId, string InvoiceNumber, decimal Amount, string Method, string? Reference, DateOnly PaidOn,
    string Status, string ReceiptNumber, string? RecordedBy, string? VerifiedBy, DateTime? VerifiedAt, string? Remarks, DateTime CreatedDate);

public record SubscriptionAuditDto(long Id, string Action, string? PreviousPlan, string? NewPlan, DateOnly? PreviousExpiry, DateOnly? NewExpiry,
    string? PreviousStatus, string? NewStatus, decimal? SubscriptionAmount, decimal? DiscountAmount, decimal? PaymentAmount,
    string? PaymentReference, string? PaymentStatus, string? UpdatedBy, DateTime UpdatedAt, string? Remarks);

public record OrganizationDetailDto(OrganizationRowDto Summary, string? Address, string? GstNumber, string? ReraNumber, string? StatusReason,
    string? Remarks, IReadOnlyList<string> Features, bool FeaturesOverridden, PlanLimitsDto Limits, PlanLimitsDto Overrides,
    bool? PublicListingsAfterExpiry, bool ListingsVisible, bool TrialUsed, bool ExtraTrialAllowed, UsageDto Usage,
    IReadOnlyList<SubscriptionTermDto> Terms, IReadOnlyList<PaymentDto> Payments, IReadOnlyList<SubscriptionAuditDto> History,
    int? AdminUserId, int? LeadId);

public record PlanLimitsDto(int? MaxProperties, int? MaxProjects, int? MaxUsers, int? MaxAgents);

/// <summary>Create Organization modal: organization, administrator login, optional first subscription and payment.</summary>
public class CreateOrganizationDto
{
    [Required, StringLength(200, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required] public string OrganizationType { get; set; } = "Builder";
    [Required, StringLength(120, MinimumLength = 2)] public string AdminName { get; set; } = "";
    [Required, EmailAddress, StringLength(150)] public string Email { get; set; } = "";
    [Required, StringLength(20)] public string Mobile { get; set; } = "";
    [Required] public string TemporaryPassword { get; set; } = "";
    [StringLength(500)] public string? Address { get; set; }
    [Required, StringLength(80)] public string City { get; set; } = "";
    [StringLength(20)] public string? GstNumber { get; set; }
    [StringLength(60)] public string? ReraNumber { get; set; }
    /// <summary>Active or Suspended.</summary>
    public string Status { get; set; } = "Active";
    [StringLength(1000)] public string? Remarks { get; set; }
    /// <summary>Optional first subscription.</summary>
    public AssignSubscriptionDto? Subscription { get; set; }
}

public class AssignSubscriptionDto
{
    /// <summary>Assign (new plan from the start date), Renew (continues after the current end), Upgrade (switch plan now), Extend (add time, same plan).</summary>
    public string Action { get; set; } = "Assign";
    public int? PlanId { get; set; }
    /// <summary>Custom duration (custom plan, extension, or a different length for this period).</summary>
    public string? DurationUnit { get; set; }
    [Range(1, 3650)] public int? DurationValue { get; set; }
    public DateOnly? StartDate { get; set; }
    [Range(0, 100_000_000)] public decimal? Amount { get; set; }
    [Range(0, 100_000_000)] public decimal? DiscountAmount { get; set; }
    /// <summary>Super Admin explicitly approves one more free trial.</summary>
    public bool AllowExtraTrial { get; set; }
    [StringLength(1000)] public string? Remarks { get; set; }
    public Guid RequestId { get; set; }
    /// <summary>Optional payment received together with this period.</summary>
    public RecordPaymentDto? Payment { get; set; }
}

public class RecordPaymentDto
{
    public int? SubscriptionId { get; set; }
    [Range(0.01, 100_000_000)] public decimal Amount { get; set; }
    [Required] public string Method { get; set; } = "Cash";
    [StringLength(100)] public string? Reference { get; set; }
    public DateOnly? PaidOn { get; set; }
    /// <summary>Super Admin confirms the money was received (otherwise the payment stays Pending).</summary>
    public bool MarkVerified { get; set; }
    [StringLength(1000)] public string? Remarks { get; set; }
    public Guid RequestId { get; set; }
}

public record ReasonDto([StringLength(500)] string? Reason);

public class ApproveOrganizationDto
{
    [StringLength(500)] public string? Remarks { get; set; }
    public AssignSubscriptionDto? Subscription { get; set; }
}

public class OrganizationFeaturesDto
{
    /// <summary>Null = use the plan's modules.</summary>
    public List<string>? Features { get; set; }
    [Range(0, 1_000_000)] public int? MaxProperties { get; set; }
    [Range(0, 1_000_000)] public int? MaxProjects { get; set; }
    [Range(0, 1_000_000)] public int? MaxUsers { get; set; }
    [Range(0, 1_000_000)] public int? MaxAgents { get; set; }
    public bool? PublicListingsAfterExpiry { get; set; }
}

public record PlatformContactDto(
    [Required, StringLength(120)] string Name,
    [Required, StringLength(20)] string Mobile,
    [Required, StringLength(20), RegularExpression("^[0-9]{10,15}$", ErrorMessage = "Digits only, with country code (e.g. 919876543210).")] string WhatsApp,
    bool PublicListingsAfterExpiry);

public record TestClockDto(bool Enabled, int OffsetDays, DateOnly Today);

public record DocumentLineDto(string Label, decimal Amount);

/// <summary>Printable invoice (per subscription period) or receipt (per payment).</summary>
public record SubscriptionDocumentDto(string Kind, string Number, DateOnly Date, string OrganizationName, string OrganizationType,
    string? Address, string? City, string? GstNumber, string AdminName, string Mobile, string Email, string PlanName,
    DateOnly StartDate, DateOnly EndDate, IReadOnlyList<DocumentLineDto> Lines, decimal Total, decimal Paid, decimal Outstanding,
    string? PaymentMethod, string? PaymentReference, string? PaymentStatus, string? InvoiceNumber, PlatformContactDto Issuer);

// ───────────── My Subscription (organization administrators) ─────────────

public record SubscriptionStatusDto(int OrganizationId, string OrganizationName, string OrganizationType, bool IsInternal, string State,
    string? PlanName, DateOnly? StartDate, DateOnly? EndDate, int? RemainingDays, string ReminderLevel, bool ShowReminder,
    decimal? RenewalAmount, IReadOnlyList<string> Features, PlatformContactDto Contact, DateOnly Today);

public record MySubscriptionDto(SubscriptionStatusDto Status, decimal SubscriptionAmount, decimal PaidAmount, decimal OutstandingAmount,
    UsageDto Usage, IReadOnlyList<SubscriptionTermDto> Terms, IReadOnlyList<PaymentDto> Payments, IReadOnlyList<PlanDto> AvailablePlans);

// ───────────── Public business registration ─────────────

public class BusinessRegistrationDto
{
    [Required, StringLength(200, MinimumLength = 2)] public string OrganizationName { get; set; } = "";
    [Required] public string OrganizationType { get; set; } = "Builder";
    [Required, StringLength(120, MinimumLength = 2)] public string AdminName { get; set; } = "";
    [Required, EmailAddress, StringLength(150)] public string Email { get; set; } = "";
    [Required, StringLength(20)] public string Mobile { get; set; } = "";
    [Required] public string Password { get; set; } = "";
    [StringLength(500)] public string? Address { get; set; }
    [Required, StringLength(80)] public string City { get; set; } = "";
    [StringLength(20)] public string? GstNumber { get; set; }
    [StringLength(60)] public string? ReraNumber { get; set; }
    [StringLength(1000)] public string? Message { get; set; }
    /// <summary>Honeypot: real visitors leave it empty.</summary>
    public string? Website { get; set; }
}

public record BusinessRegistrationResult(string Reference, string Message);
