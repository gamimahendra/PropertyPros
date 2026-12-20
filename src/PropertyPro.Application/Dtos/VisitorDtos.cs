using System.ComponentModel.DataAnnotations;
using PropertyPro.Application.Common;

namespace PropertyPro.Application.Dtos;

// ---------- QR codes ----------

public record VisitorQrDto(int PropertyId, string PropertyTitle, string PropertyCode, string PropertyAddress, bool Exists, bool IsEnabled, int Version,
    string? Url, DateTime? CreatedDate, DateTime? RegeneratedAt, int VisitCount);

/// <summary>What the public registration page may show — nothing private (no owner, price or agent data).</summary>
public record PublicVisitPageDto(string CompanyName, string? CompanyLogo, string PropertyTitle, string? PropertyLocation, string? PropertyImage, string? ProjectName);

// ---------- Registration ----------

public class VisitorRegistrationDto
{
    [Required(ErrorMessage = "Enter your full name."), StringLength(100, MinimumLength = 2, ErrorMessage = "Name must be 2–100 characters.")]
    public string FullName { get; set; } = string.Empty;
    [Required(ErrorMessage = "Enter your mobile number."), RegularExpression(@"^\+?[0-9 \-]{10,16}$", ErrorMessage = "Enter a valid 10-digit mobile number.")]
    public string Mobile { get; set; } = string.Empty;
    [EmailAddress(ErrorMessage = "Enter a valid email address."), StringLength(150)] public string? Email { get; set; }
    [StringLength(80)] public string? City { get; set; }
    [StringLength(20)] public string? InterestedType { get; set; }
    [StringLength(30)] public string? Configuration { get; set; }
    [StringLength(40)] public string? BudgetRange { get; set; }
    [StringLength(20)] public string? Purpose { get; set; }
    [StringLength(20)] public string? ReferenceSource { get; set; }
    [StringLength(1000)] public string? Remarks { get; set; }
    public bool Consent { get; set; }
    /// <summary>Random id generated once per form; a resubmission of the same form returns the first visit.</summary>
    public Guid SubmissionId { get; set; }
    /// <summary>Honeypot: real visitors never see or fill this field.</summary>
    public string? Website { get; set; }
}

public record VisitorRegistrationResult(string VisitorCode, bool IsRepeatVisitor, string Message);

/// <summary>Staff-entered visitor (walk-in without scanning) or an edit of an existing visit.</summary>
public class VisitorUpsertDto
{
    [Range(1, int.MaxValue, ErrorMessage = "Select the property.")] public int PropertyId { get; set; }
    [Required(ErrorMessage = "Enter the visitor's name."), StringLength(100, MinimumLength = 2)] public string FullName { get; set; } = string.Empty;
    [Required(ErrorMessage = "Enter the mobile number."), RegularExpression(@"^\+?[0-9 \-]{10,16}$", ErrorMessage = "Enter a valid 10-digit mobile number.")]
    public string Mobile { get; set; } = string.Empty;
    [EmailAddress, StringLength(150)] public string? Email { get; set; }
    [StringLength(80)] public string? City { get; set; }
    [StringLength(20)] public string? InterestedType { get; set; }
    [StringLength(30)] public string? Configuration { get; set; }
    [StringLength(40)] public string? BudgetRange { get; set; }
    [StringLength(20)] public string? Purpose { get; set; }
    [StringLength(20)] public string? ReferenceSource { get; set; }
    [StringLength(1000)] public string? Remarks { get; set; }
    public int? AssignedAgentId { get; set; }
    public Guid? SubmissionId { get; set; }
}

// ---------- Staff workflow ----------

public class VisitorQuery : PagedQuery
{
    public List<string>? Status { get; set; }
    public int? PropertyId { get; set; }
    public int? AgentId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    /// <summary>"repeat" = visitors with more than one visit; "followup" = has a pending follow-up.</summary>
    public string? View { get; set; }
}

public record VisitorListItemDto
{
    public int Id { get; init; }
    public int VisitorId { get; init; }
    public string VisitorCode { get; init; } = "";
    public string FullName { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? Email { get; init; }
    public string? City { get; init; }
    public int PropertyId { get; init; }
    public string PropertyTitle { get; init; } = "";
    public DateTime VisitedAt { get; init; }
    public string? InterestedType { get; init; }
    public string? Configuration { get; init; }
    public string? BudgetRange { get; init; }
    public string Purpose { get; init; } = "";
    public string ReferenceSource { get; init; } = "";
    public string? Remarks { get; init; }
    public string EntrySource { get; init; } = "";
    public string Status { get; init; } = "";
    public DateTime? CheckedInAt { get; init; }
    public DateTime? CheckedOutAt { get; init; }
    public int? AssignedAgentId { get; init; }
    public string? AssignedAgentName { get; init; }
    public DateTime? NextFollowUpDate { get; init; }
    public int? CustomerId { get; init; }
    public int? LeadId { get; init; }
    public string? LeadCode { get; init; }
    public int? DealId { get; init; }
    public int VisitCount { get; init; }
}

public record VisitorStatusHistoryDto(int Id, string? FromStatus, string ToStatus, string? Note, string ChangedBy, DateTime ChangedAt);
public record VisitorFollowUpDto(int Id, DateTime DueDate, string FollowUpType, string? Notes, string Status, string? Outcome, DateTime? CompletedDate, string? AssignedAgentName);
public record VisitorVisitSummaryDto(int Id, string PropertyTitle, DateTime VisitedAt, string Status, string Purpose, string EntrySource, string? AssignedAgentName);
public record VisitorDealOptionDto(int Id, string PropertyTitle, decimal DealValue, DateTime ClosedDate);

public record VisitorDetailDto(VisitorListItemDto Visit, IReadOnlyList<VisitorVisitSummaryDto> Visits, IReadOnlyList<VisitorStatusHistoryDto> StatusHistory,
    IReadOnlyList<VisitorFollowUpDto> FollowUps, IReadOnlyList<VisitorDealOptionDto> Deals, DateTime? ConsentAt);

public class VisitorStatusDto
{
    [Required, StringLength(20)] public string Status { get; set; } = string.Empty;
    [StringLength(500)] public string? Note { get; set; }
    /// <summary>Required for "BookingConfirmed": a closed deal of this visitor's customer.</summary>
    public int? DealId { get; set; }
}

public class VisitorAssignDto { public int? AgentId { get; set; } }

public class VisitorFollowUpCreateDto
{
    public DateTime DueDate { get; set; }
    [StringLength(20)] public string FollowUpType { get; set; } = "Call";
    [StringLength(1000)] public string? Notes { get; set; }
}

public class VisitorFollowUpDoneDto { [StringLength(1000)] public string? Outcome { get; set; } }

public record VisitorConvertResult(int CustomerId, int? LeadId, string? LeadCode, bool Created, string Message);

// ---------- Dashboard ----------

public record CountPoint(string Label, int Value);
public record VisitorAgentPerformanceDto(string Agent, int Visits, int Interested, int Bookings);
public record VisitorDashboardDto(
    int Today, int Yesterday, int ThisWeek, int ThisMonth, int Interested, int RepeatVisitors, int PendingFollowUps,
    int OverdueFollowUps, int ConvertedLeads, int ConfirmedBookings, decimal ConversionRate, int OnSiteNow,
    IReadOnlyList<CountPoint> Daily, IReadOnlyList<CountPoint> Monthly, IReadOnlyList<CountPoint> ByProperty,
    IReadOnlyList<CountPoint> BySource, IReadOnlyList<CountPoint> ByStatus, IReadOnlyList<VisitorAgentPerformanceDto> ByAgent);
