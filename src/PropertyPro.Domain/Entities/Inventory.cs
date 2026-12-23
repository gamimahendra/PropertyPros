using PropertyPro.Domain.Common;

namespace PropertyPro.Domain.Entities;

// Project → Building → Wing → Floor → Flat. A flat is an ordinary Property row (Property.ProjectId / BuildingId / Wing /
// Floor / UnitNumber), so photos, floor plans, leads, site visits and the public website keep working unchanged.
// Tables: Database/Inventory/01-install.sql.

public class Project : SoftDeleteEntity, ITenantOwned
{
    public int OrganizationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Code { get; set; }
    public string? ReraNumber { get; set; }
    public string? Address { get; set; }
    public string City { get; set; } = "Ahmedabad";
    public int? LocalityId { get; set; }
    public Locality? Locality { get; set; }
    public string? Description { get; set; }
    public ICollection<Building> Buildings { get; set; } = new List<Building>();
}

public class Building : SoftDeleteEntity, ITenantOwned
{
    public int OrganizationId { get; set; }
    public int ProjectId { get; set; }
    public Project? Project { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Comma-separated wing names (e.g. "A,B"); empty when the building has no wings.</summary>
    public string? Wings { get; set; }
    public int TotalFloors { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Availability shown on the inventory grid. Derived from the flat's bookings and block flag (never stored twice).</summary>
public static class UnitStatuses
{
    public const string Available = "Available";
    public const string Reserved = "Reserved";
    public const string BookingInProgress = "BookingInProgress";
    public const string Sold = "Sold";
    public const string Blocked = "Blocked";
    public static readonly string[] All = [Available, Reserved, BookingInProgress, Sold, Blocked];
}

public static class BookingStatuses
{
    /// <summary>Held for a customer until <see cref="Booking.ReservedUntil"/>; no money needs to have been paid.</summary>
    public const string Reserved = "Reserved";
    /// <summary>Booking form signed; payments are being collected.</summary>
    public const string Booked = "Booked";
    /// <summary>Fully paid / registered: the flat is sold.</summary>
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";
    /// <summary>A reservation that lapsed without being converted.</summary>
    public const string Expired = "Expired";
    /// <summary>Statuses that hold the flat. A filtered unique index allows only one of these per flat.</summary>
    public static readonly string[] Active = [Reserved, Booked, Completed];
    public static readonly string[] All = [Reserved, Booked, Completed, Cancelled, Expired];
}

public class Booking : BaseEntity, ITenantOwned
{
    public int OrganizationId { get; set; }
    public string BookingNumber { get; set; } = string.Empty;
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? LeadId { get; set; }
    public Lead? Lead { get; set; }
    public int? AgentId { get; set; }
    public Agent? Agent { get; set; }
    public string Status { get; set; } = BookingStatuses.Reserved;
    /// <summary>IST calendar date the booking was made.</summary>
    public DateOnly BookingDate { get; set; }
    public DateOnly? ReservedUntil { get; set; }
    public decimal BasePrice { get; set; }
    public decimal AdditionalCharges { get; set; }
    public decimal DiscountAmount { get; set; }
    /// <summary>BasePrice + AdditionalCharges − DiscountAmount, fixed at booking time.</summary>
    public decimal FinalPrice { get; set; }
    public decimal BookingAmount { get; set; }
    public string? Remarks { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }
    public int? CreatedByUserId { get; set; }
    public User? CreatedBy { get; set; }
    /// <summary>Optimistic-concurrency token: PostgreSQL's system column xmin (changes on every update).</summary>
    public uint RowVersion { get; set; }
    public ICollection<BookingInstallment> Installments { get; set; } = new List<BookingInstallment>();
    public ICollection<CustomerPayment> Payments { get; set; } = new List<CustomerPayment>();
}

public class BookingInstallment : BaseEntity
{
    public int BookingId { get; set; }
    public Booking? Booking { get; set; }
    public int SequenceNo { get; set; }
    public string Title { get; set; } = string.Empty;
    public DateOnly DueDate { get; set; }
    public decimal Amount { get; set; }
}

public static class CustomerPaymentStatuses
{
    public const string Received = "Received";
    public const string Reversed = "Reversed";
}

public class CustomerPayment : BaseEntity, ITenantOwned
{
    public int OrganizationId { get; set; }
    public int BookingId { get; set; }
    public Booking? Booking { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? InstallmentId { get; set; }
    public BookingInstallment? Installment { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public DateOnly PaymentDate { get; set; }
    public decimal Amount { get; set; }
    /// <summary>One of <see cref="PaymentMethods"/>. Cash payments are only shown to organization admins.</summary>
    public string Method { get; set; } = PaymentMethods.Upi;
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = CustomerPaymentStatuses.Received;
    /// <summary>Client-generated key: a repeated submit with the same key returns the first payment instead of a duplicate.</summary>
    public string? IdempotencyKey { get; set; }
    public int? CreatedByUserId { get; set; }
    public User? CreatedBy { get; set; }
}

public static class CustomerDocumentTypes
{
    public const string IdentityProof = "IdentityProof";
    public const string PanCard = "PanCard";
    public const string AddressProof = "AddressProof";
    public const string BookingForm = "BookingForm";
    public const string Agreement = "Agreement";
    public const string PaymentReceipt = "PaymentReceipt";
    public const string PossessionLetter = "PossessionLetter";
    public const string Other = "Other";
    public static readonly string[] All = [IdentityProof, PanCard, AddressProof, BookingForm, Agreement, PaymentReceipt, PossessionLetter, Other];
}

public class CustomerDocument : SoftDeleteEntity, ITenantOwned
{
    public int OrganizationId { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? BookingId { get; set; }
    public Booking? Booking { get; set; }
    public string DocumentType { get; set; } = CustomerDocumentTypes.Other;
    public string Title { get; set; } = string.Empty;
    /// <summary>Identity / PAN number, stored masked (last 4 characters visible) — the full number is never kept.</summary>
    public string? MaskedNumber { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/pdf";
    public long SizeBytes { get; set; }
    public int? UploadedByUserId { get; set; }
    public User? UploadedBy { get; set; }
}

/// <summary>Append-only history of every inventory change on a flat (reserve, book, cancel, block, sell…).</summary>
public class UnitStatusChange : BaseEntity, ITenantOwned
{
    public int OrganizationId { get; set; }
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public int? BookingId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public int? ChangedByUserId { get; set; }
    public User? ChangedBy { get; set; }
}
