using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Dtos;

// ───────── Projects & buildings ─────────
public record ProjectDto(int Id, string Name, string? Code, string? ReraNumber, string? Address, string City, int? LocalityId, string? LocalityName,
    string? Description, int Buildings, int Units);
public record ProjectUpsertDto(string Name, string? Code, string? ReraNumber, string? Address, string? City, int? LocalityId, string? Description);
public record BuildingDto(int Id, int ProjectId, string Name, IReadOnlyList<string> Wings, int TotalFloors, int SortOrder, int Units);
public record BuildingUpsertDto(int ProjectId, string Name, IReadOnlyList<string>? Wings, int TotalFloors, int SortOrder);

/// <summary>Creates one flat per floor × unit (e.g. floors 1–5, 4 per floor → 101…504) by copying a template property.</summary>
public record GenerateUnitsDto(int BuildingId, string? Wing, int FromFloor, int ToFloor, int UnitsPerFloor, int TemplatePropertyId,
    string? NumberFormat, decimal? PriceIncrementPerFloor);
public record GenerateUnitsResultDto(int Created, int Skipped, IReadOnlyList<string> Numbers);

// ───────── Inventory grid ─────────
public class InventoryQuery
{
    public int? ProjectId { get; set; }
    public int? BuildingId { get; set; }
    public string? Wing { get; set; }
    public int? Floor { get; set; }
    public PropertyType? PropertyType { get; set; }
    public int? Bhk { get; set; }
    public string? Status { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
}

public record InventoryUnitDto
{
    public int Id { get; init; }
    public string PropertyCode { get; init; } = "";
    public string Title { get; init; } = "";
    public int? ProjectId { get; init; }
    public string? ProjectName { get; init; }
    public int? BuildingId { get; init; }
    public string? BuildingName { get; init; }
    public string? Wing { get; init; }
    public int? Floor { get; init; }
    public string UnitNumber { get; init; } = "";
    public PropertyType PropertyType { get; init; }
    public int? Bhk { get; init; }
    public int? CarpetAreaSqFt { get; init; }
    public int AreaSqFt { get; init; }
    public decimal Price { get; init; }
    public decimal FinalPrice { get; init; }
    public string Status { get; init; } = "";
    public int? BookingId { get; init; }
    public string? BookingNumber { get; init; }
    /// <summary>Only filled for Admin and Sales.</summary>
    public string? CustomerName { get; init; }
}

public record InventorySummaryDto
{
    public int Total { get; init; }
    public int Available { get; init; }
    public int Reserved { get; init; }
    public int Booked { get; init; }
    public int Sold { get; init; }
    public int Blocked { get; init; }
    /// <summary>Money figures are null for roles without financial access.</summary>
    public decimal? TotalValue { get; init; }
    public decimal? SoldValue { get; init; }
    public decimal? AvailableValue { get; init; }
    public decimal? OutstandingBookingPayments { get; init; }
}

public record InventoryFiltersDto(IReadOnlyList<ProjectDto> Projects, IReadOnlyList<BuildingDto> Buildings, IReadOnlyList<string> Wings,
    IReadOnlyList<int> Floors, IReadOnlyList<int> Bhks, IReadOnlyList<PropertyType> PropertyTypes);

public record InventoryResultDto(InventorySummaryDto Summary, IReadOnlyList<InventoryUnitDto> Units, bool CanSeeFinancials, bool CanBook, bool CanManage);

public record UnitHistoryDto(DateTime Date, string Action, string? FromStatus, string ToStatus, string? Reason, string? By, string? BookingNumber);

public record UnitDetailDto
{
    public InventoryUnitDto Unit { get; init; } = new();
    public string? Facing { get; init; }
    public int? Parking { get; init; }
    public int? SuperBuiltUpAreaSqFt { get; init; }
    public decimal AdditionalCharges { get; init; }
    public decimal DiscountAmount { get; init; }
    public string? Remarks { get; init; }
    public string? BlockReason { get; init; }
    public string? Slug { get; init; }
    public IReadOnlyList<string> Photos { get; init; } = [];
    public IReadOnlyList<string> FloorPlans { get; init; } = [];
    public BookingDto? Booking { get; init; }
    public IReadOnlyList<UnitHistoryDto> History { get; init; } = [];
    public bool CanSeeFinancials { get; init; }
    public bool CanBook { get; init; }
    public bool CanManage { get; init; }
    public bool CanRelease { get; init; }
}

public record BlockUnitDto(bool Blocked, string? Reason);

// ───────── Bookings & payments ─────────
public record NewCustomerDto(string FullName, string Phone, string? Email, string? City);
public record InstallmentInputDto(string Title, DateOnly DueDate, decimal Amount);
public record PaymentInputDto(decimal Amount, string Method, string? Reference, DateOnly PaymentDate, string? Notes, int? InstallmentId, string? IdempotencyKey);

public record BookingCreateDto
{
    public int PropertyId { get; init; }
    public int? CustomerId { get; init; }
    public NewCustomerDto? NewCustomer { get; init; }
    public int? LeadId { get; init; }
    /// <summary>"Reserve" holds the flat until ReservedUntil; "Book" creates a booking.</summary>
    public string Mode { get; init; } = "Book";
    public DateOnly BookingDate { get; init; }
    public DateOnly? ReservedUntil { get; init; }
    public decimal? AdditionalCharges { get; init; }
    public decimal? DiscountAmount { get; init; }
    public decimal BookingAmount { get; init; }
    public string? Remarks { get; init; }
    public IReadOnlyList<InstallmentInputDto>? Installments { get; init; }
    public PaymentInputDto? InitialPayment { get; init; }
}

public record ConvertReservationDto(decimal BookingAmount, string? Remarks, IReadOnlyList<InstallmentInputDto>? Installments, PaymentInputDto? InitialPayment);
public record CancelBookingDto(string Reason);

public record InstallmentDto(int Id, int SequenceNo, string Title, DateOnly DueDate, decimal Amount, decimal Paid, decimal Pending, string State);

public record CustomerPaymentDto(int Id, int BookingId, string BookingNumber, string ReceiptNumber, DateOnly PaymentDate, decimal Amount, string Method,
    string? Reference, string? Notes, string Status, string? InstallmentTitle, string? RecordedBy, DateTime CreatedAt);

public record BookingDto
{
    public int Id { get; init; }
    public string BookingNumber { get; init; } = "";
    public string Status { get; init; } = "";
    public int PropertyId { get; init; }
    public string PropertyTitle { get; init; } = "";
    public string? ProjectName { get; init; }
    public string? BuildingName { get; init; }
    public string? Wing { get; init; }
    public int? Floor { get; init; }
    public string? UnitNumber { get; init; }
    public int CustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string? CustomerPhone { get; init; }
    public string? AgentName { get; init; }
    public DateOnly BookingDate { get; init; }
    public DateOnly? ReservedUntil { get; init; }
    public decimal? BasePrice { get; init; }
    public decimal? AdditionalCharges { get; init; }
    public decimal? DiscountAmount { get; init; }
    public decimal? FinalPrice { get; init; }
    public decimal? BookingAmount { get; init; }
    public decimal? Paid { get; init; }
    public decimal? Outstanding { get; init; }
    public string? Remarks { get; init; }
    public DateTime? CancelledAt { get; init; }
    public string? CancelReason { get; init; }
    public string? CreatedBy { get; init; }
    public DateTime CreatedAt { get; init; }
    public IReadOnlyList<InstallmentDto> Installments { get; init; } = [];
    public IReadOnlyList<CustomerPaymentDto> Payments { get; init; } = [];
    /// <summary>Cash payments exist but are hidden from this user.</summary>
    public bool HiddenCashPayments { get; init; }
    /// <summary>The current user may cancel this booking / release this reservation.</summary>
    public bool CanRelease { get; init; }
}

public class BookingQuery : Common.PagedQuery
{
    public string? Status { get; set; }
    public int? ProjectId { get; set; }
    public int? CustomerId { get; set; }
}

public record ReceiptDto(string ReceiptNumber, DateOnly PaymentDate, decimal Amount, string AmountInWords, string Method, string? Reference,
    string BookingNumber, string CustomerName, string? CustomerPhone, string PropertyTitle, string? UnitLabel, decimal FinalPrice, decimal PaidToDate,
    decimal Outstanding, string? InstallmentTitle, string Status, string OrganizationName, string? OrganizationAddress, string? OrganizationGst);

// ───────── Customer documents ─────────
public record CustomerDocumentDto(int Id, string DocumentType, string Title, string? MaskedNumber, string FileName, string ContentType, long SizeBytes,
    int? BookingId, string? BookingNumber, string? UploadedBy, DateTime CreatedAt);

// ───────── Customer 360° ─────────
public record Customer360SummaryDto
{
    public int Enquiries { get; init; }
    public int SiteVisits { get; init; }
    public int Bookings { get; init; }
    public int Purchased { get; init; }
    public decimal? BookingValue { get; init; }
    public decimal? Paid { get; init; }
    public decimal? Outstanding { get; init; }
    public int UpcomingInstallments { get; init; }
    public int OverdueInstallments { get; init; }
    public int PendingFollowUps { get; init; }
    public int Documents { get; init; }
}

public record VisitorEntryDto(int VisitId, DateTime VisitedAt, string PropertyTitle, string Source, string Status, string? Executive, string? Remarks, DateTime? NextFollowUp);

public record Customer360Dto
{
    public CustomerProfileDto Profile { get; init; } = new();
    public string CustomerCode { get; init; } = "";
    public DateTime CustomerSince { get; init; }
    public DateTime? LastInteraction { get; init; }
    public DateTime? NextFollowUp { get; init; }
    public string Status { get; init; } = "";
    public Customer360SummaryDto Summary { get; init; } = new();
    public IReadOnlyList<BookingDto> Bookings { get; init; } = [];
    public IReadOnlyList<CustomerPaymentDto> Payments { get; init; } = [];
    public IReadOnlyList<InstallmentDto> UpcomingInstallments { get; init; } = [];
    public IReadOnlyList<CustomerDocumentDto> Documents { get; init; } = [];
    public IReadOnlyList<VisitorEntryDto> VisitorEntries { get; init; } = [];
    public bool CanSeeFinancials { get; init; }
    public bool CanBook { get; init; }
    public bool CanRecordPayment { get; init; }
    public bool CanManageDocuments { get; init; }
    public bool CanDeleteDocuments { get; init; }
    public bool HiddenCashPayments { get; init; }
}

public record TimelinePageDto(IReadOnlyList<CustomerActivityDto> Items, int Page, int PageSize, bool HasMore);
