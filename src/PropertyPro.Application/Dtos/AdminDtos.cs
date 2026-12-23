using System.ComponentModel.DataAnnotations;
using PropertyPro.Application.Common;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Dtos;

// ───────────────────────── Auth ─────────────────────────

public record LoginRequest([Required, EmailAddress] string Email, [Required] string Password);

public record RegisterRequest(
    [Required, StringLength(120, MinimumLength = 2)] string FullName,
    [Required, EmailAddress, StringLength(150)] string Email,
    [RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] string? Phone,
    [Required, StringLength(100, MinimumLength = 8)] string Password);

public record UpdateProfileRequest(
    [Required, StringLength(120, MinimumLength = 2)] string FullName,
    [RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] string? Phone);

public record CurrentUserDto(int Id, string FullName, string Email, string Role, int? AgentId, string? Phone,
    OrganizationSummaryDto? Organization = null, bool IsSuperAdmin = false, bool MustChangePassword = false);

/// <summary>The signed-in user's organization and subscription state (computed on the server).</summary>
public record OrganizationSummaryDto(int Id, string Name, string OrganizationType, bool IsInternal, string Status, string State,
    string? PlanName, DateOnly? StartDate, DateOnly? EndDate, int? RemainingDays, IReadOnlyList<string> Features);

public record LoginResponse(string Token, DateTime ExpiresAt, CurrentUserDto User);

public record ChangePasswordRequest(
    [Required] string CurrentPassword,
    [Required, StringLength(100, MinimumLength = 8)] string NewPassword);

// ───────────────────────── Users / Roles ─────────────────────────

public record UserDto(int Id, string FullName, string Email, string? Phone, string Role, int RoleId, int? AgentId, string? AgentName, bool IsActive, DateTime? LastLoginDate, DateTime CreatedDate);

public class UserUpsertDto
{
    [Required, StringLength(120, MinimumLength = 2)] public string FullName { get; set; } = "";
    [Required, EmailAddress, StringLength(150)] public string Email { get; set; } = "";
    [RegularExpression(@"^\+?[0-9 \-]{10,15}$", ErrorMessage = "Enter a valid phone number.")] public string? Phone { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Role is required.")] public int RoleId { get; set; }
    public int? AgentId { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>Required on create; optional on update (resets password when provided).</summary>
    [StringLength(100, MinimumLength = 8)] public string? Password { get; set; }
}

public record RoleDto(int Id, string Name, string? Description, int UserCount, IReadOnlyList<string> Permissions);

// ───────────────────────── Master data ─────────────────────────

public record LocalityDto(int Id, string Name, string City, double Latitude, double Longitude, bool IsActive, int PropertyCount);

public class LocalityUpsertDto
{
    [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, StringLength(80)] public string City { get; set; } = "Ahmedabad";
    [Range(-90, 90)] public double Latitude { get; set; }
    [Range(-180, 180)] public double Longitude { get; set; }
    public bool IsActive { get; set; } = true;
}

public class AmenityUpsertDto
{
    [Required, StringLength(80, MinimumLength = 2)] public string Name { get; set; } = "";
    [Required, StringLength(40)] public string Icon { get; set; } = "check";
    [Required, StringLength(60)] public string Category { get; set; } = "General";
    public bool IsActive { get; set; } = true;
}

// ───────────────────────── Documents ─────────────────────────

public class DocumentQuery : PagedQuery
{
    public int? PropertyId { get; set; }
    public DocumentType? DocumentType { get; set; }
}

public record DocumentListItemDto(int Id, int PropertyId, string PropertyTitle, string PropertyCode, string Title, DocumentType DocumentType, string FileName, string ContentType, long SizeBytes, bool IsPublic, DateTime CreatedDate, string? UploadedBy);

// ───────────────────────── Dashboard ─────────────────────────

public record ChartPointDto(string Label, decimal Value);

/// <summary>Dashboard KPI card. Query is applied to the link when the card is clicked (e.g. status=Sold).</summary>
public record DashKpiDto(string Key, string Label, decimal Value, double? ChangePercent, string Format, string Icon, string Tone, string? Link,
    Dictionary<string, string>? Query = null);

public record TrendPointDto(string Label, int Leads, int Converted);

public record ConversionSummaryDto(int Total, int Open, int Converted, int Lost, double ConversionRate, double WinRate, int? AvgDaysToConvert, decimal DealValue);

/// <summary>One line of the admin activity log. Entity is property | lead | customer | visit | followUp | agent | settings.</summary>
public record ActivityLogEntryDto(long Id, DateTime Date, string Entity, int? EntityId, string Action, string Text, string? By, string? Link);

/// <summary>In-app notification (nothing is emailed / texted / pushed).</summary>
public record AppNotificationDto(string Id, string Tone, string Icon, string Title, string Text, DateTime Date, string Link, Dictionary<string, string>? Query = null);

public record DashboardSummaryDto(string PeriodLabel, IReadOnlyList<DashKpiDto> Kpis, ConversionSummaryDto Conversion);

public record DashboardDto
{
    public string PeriodLabel { get; init; } = "";
    public ConversionSummaryDto Conversion { get; init; } = new(0, 0, 0, 0, 0, 0, null, 0);
    public IReadOnlyList<ActivityLogEntryDto> RecentActivity { get; init; } = [];
    public IReadOnlyList<DashKpiDto> Kpis { get; init; } = [];
    public IReadOnlyList<TrendPointDto> LeadsTrend { get; init; } = [];
    public IReadOnlyList<ChartPointDto> PropertyStatus { get; init; } = [];
    public IReadOnlyList<ChartPointDto> LeadSources { get; init; } = [];
    public IReadOnlyList<PipelineStageDto> Pipeline { get; init; } = [];
    public IReadOnlyList<LeadListItemDto> RecentLeads { get; init; } = [];
    public IReadOnlyList<PropertyCardDto> RecentProperties { get; init; } = [];
    public IReadOnlyList<SiteVisitDto> UpcomingVisits { get; init; } = [];
    public IReadOnlyList<FollowUpDto> TodaysFollowUps { get; init; } = [];
    public IReadOnlyList<FollowUpDto> OverdueFollowUps { get; init; } = [];
}

// ───────────────────────── Reports ─────────────────────────

public class ReportQuery
{
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public int? AgentId { get; set; }
    public int? LocalityId { get; set; }
    public string? Q { get; set; }
}

public record ReportColumnDto(string Field, string Caption, string DataType = "string", string? Format = null);

public record ReportSummaryItemDto(string Label, string Value);

public record ReportResultDto
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string? Subtitle { get; init; }
    public IReadOnlyList<ReportColumnDto> Columns { get; init; } = [];
    public IReadOnlyList<Dictionary<string, object?>> Rows { get; init; } = [];
    public IReadOnlyList<ReportSummaryItemDto> Summary { get; init; } = [];
}

public record ReportDefinitionDto(string Key, string Title, string Description, string Icon, bool UsesDates);

// ───────────────────────── Audit ─────────────────────────

public class AuditQuery : PagedQuery
{
    public string? Action { get; set; }
    public string? EntityType { get; set; }
    public int? UserId { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

public record AuditLogDto(long Id, DateTime Timestamp, int? UserId, string? UserName, string Action, string EntityType, string? EntityId, string? Details, string? IpAddress);

// ───────────────────────── Lookups ─────────────────────────

public record AdminLookupsDto(
    IReadOnlyList<LookupItem> Agents,
    IReadOnlyList<LookupItem> Localities,
    IReadOnlyList<AmenityDto> Amenities,
    IReadOnlyList<LookupItem> Roles);

public record PickerItemDto(int Id, string Name, string? Subtitle);
