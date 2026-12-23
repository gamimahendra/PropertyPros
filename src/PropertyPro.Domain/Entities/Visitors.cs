using PropertyPro.Domain.Common;

namespace PropertyPro.Domain.Entities;

/// <summary>
/// The QR code of one property. Its random <see cref="Token"/> is the only thing printed in the QR link; the server
/// resolves the property from it, so a visitor can never choose or change the property. Regenerating replaces the
/// token, which invalidates every QR code printed before.
/// </summary>
public class PropertyVisitorQrCode : BaseEntity
{
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public string Token { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public int Version { get; set; } = 1;
    public int? CreatedByUserId { get; set; }
    public int? UpdatedByUserId { get; set; }
    public DateTime? RegeneratedAt { get; set; }
}

/// <summary>A person who registered at a property. One live row per normalised 10-digit mobile number.</summary>
public class PropertyVisitor : SoftDeleteEntity, ITenantOwned
{
    /// <summary>Owning organization (tenant).</summary>
    public int OrganizationId { get; set; }
    public string VisitorCode { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string NormalizedPhone { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? City { get; set; }
    /// <summary>Set once the visitor is linked to (or converted into) a CRM customer.</summary>
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public ICollection<VisitorVisit> Visits { get; set; } = new List<VisitorVisit>();
}

/// <summary>One visit / registration. Repeat visitors have one row per visit.</summary>
public class VisitorVisit : SoftDeleteEntity, ITenantOwned
{
    /// <summary>Owning organization (tenant).</summary>
    public int OrganizationId { get; set; }
    public int VisitorId { get; set; }
    public PropertyVisitor? Visitor { get; set; }
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public int? QrCodeId { get; set; }
    /// <summary>Client-generated id of the form submission: the same submission can only create one visit.</summary>
    public Guid SubmissionId { get; set; }
    /// <summary>"QR" (self-registered by scanning) or "Manual" (added by staff).</summary>
    public string EntrySource { get; set; } = "QR";
    /// <summary>Server time of the registration.</summary>
    public DateTime VisitedAt { get; set; }
    public string? InterestedType { get; set; }
    public string? Configuration { get; set; }
    public string? BudgetRange { get; set; }
    public string Purpose { get; set; } = VisitPurposes.NewInquiry;
    public string ReferenceSource { get; set; } = VisitReferenceSources.WalkIn;
    public string? Remarks { get; set; }
    public DateTime? ConsentAt { get; set; }
    public string Status { get; set; } = VisitorStatuses.Registered;
    public DateTime? CheckedInAt { get; set; }
    public DateTime? CheckedOutAt { get; set; }
    public int? AssignedAgentId { get; set; }
    public Agent? AssignedAgent { get; set; }
    public int? LeadId { get; set; }
    public Lead? Lead { get; set; }
    /// <summary>The closed deal (PropertyPro's booking record) behind a "Booking Confirmed" status.</summary>
    public int? DealId { get; set; }
    public Deal? Deal { get; set; }
    public int? CreatedByUserId { get; set; }
    public ICollection<VisitorStatusChange> StatusHistory { get; set; } = new List<VisitorStatusChange>();
    public ICollection<VisitorFollowUp> FollowUps { get; set; } = new List<VisitorFollowUp>();
}

public class VisitorStatusChange : BaseEntity
{
    public int VisitId { get; set; }
    public VisitorVisit? Visit { get; set; }
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public string? Note { get; set; }
    public int? ChangedByUserId { get; set; }
    public string ChangedByName { get; set; } = string.Empty;
}

public class VisitorFollowUp : BaseEntity
{
    public int VisitId { get; set; }
    public VisitorVisit? Visit { get; set; }
    public DateTime DueDate { get; set; }
    public string FollowUpType { get; set; } = "Call";
    public string? Notes { get; set; }
    public string Status { get; set; } = "Pending";
    public string? Outcome { get; set; }
    public DateTime? CompletedDate { get; set; }
    public int? AssignedAgentId { get; set; }
    public Agent? AssignedAgent { get; set; }
    public int? CreatedByUserId { get; set; }
}

/// <summary>Visit workflow statuses (stored as text, validated by CK_Visit_Status).</summary>
public static class VisitorStatuses
{
    public const string Registered = "Registered";
    public const string CheckedIn = "CheckedIn";
    public const string PropertyShown = "PropertyShown";
    public const string Interested = "Interested";
    public const string NotInterested = "NotInterested";
    public const string FollowUpRequired = "FollowUpRequired";
    public const string Negotiation = "Negotiation";
    public const string BookingConfirmed = "BookingConfirmed";
    public const string CheckedOut = "CheckedOut";
    public const string Cancelled = "Cancelled";

    public static readonly string[] All =
        [Registered, CheckedIn, PropertyShown, Interested, NotInterested, FollowUpRequired, Negotiation, BookingConfirmed, CheckedOut, Cancelled];
    /// <summary>Visitor is (or may still be) on site: checking out closes these.</summary>
    public static readonly string[] OnSite = [Registered, CheckedIn, PropertyShown];
    /// <summary>Counted as "interested" on the dashboard.</summary>
    public static readonly string[] Interest = [Interested, FollowUpRequired, Negotiation, BookingConfirmed];
}

public static class VisitPurposes
{
    public const string NewInquiry = "NewInquiry";
    public static readonly string[] All = [NewInquiry, "PropertyVisit", "RepeatVisit", "Booking", "Other"];
}

public static class VisitReferenceSources
{
    public const string WalkIn = "WalkIn";
    public static readonly string[] All = [WalkIn, "Broker", "Website", "SocialMedia", "Referral", "Other"];
}

public static class VisitPropertyTypes
{
    public static readonly string[] All = ["Flat", "Villa", "Shop", "Office", "Plot"];
}
