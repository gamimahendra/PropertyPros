using PropertyPro.Domain.Common;

namespace PropertyPro.Domain.Entities;

/// <summary>
/// A record that belongs to exactly one organization (tenant). The API stamps <see cref="OrganizationId"/> on insert and
/// every query is filtered to the caller's organization, so one builder can never read or change another's data.
/// </summary>
public interface ITenantOwned
{
    int OrganizationId { get; set; }
}

public static class OrganizationTypes
{
    /// <summary>The PropertyPro office itself: never expires, its Admins are the Super Admins.</summary>
    public const string Internal = "Internal";
    public const string Builder = "Builder";
    public const string Developer = "Developer";
    public const string Broker = "Broker";
    public static readonly string[] Customer = [Builder, Developer, Broker];
}

public static class OrganizationStatuses
{
    public const string PendingApproval = "PendingApproval";
    public const string Active = "Active";
    public const string Suspended = "Suspended";
    public const string Rejected = "Rejected";
    public static readonly string[] All = [PendingApproval, Active, Suspended, Rejected];
}

/// <summary>Modules a plan can switch on. Modules that do not exist in PropertyPro yet are listed so plans can be prepared for them.</summary>
public static class PlanFeatures
{
    public const string Properties = "Properties";
    public const string Projects = "Projects";
    public const string Customers = "Customers";
    public const string Leads = "Leads";
    public const string Agents = "Agents";
    public const string Bookings = "Bookings";
    public const string Payments = "Payments";
    public const string Reports = "Reports";
    public const string PublicListing = "PublicListing";
    public const string QrVisitors = "QrVisitors";
    public const string SiteVisits = "SiteVisits";
    public const string AiAgent = "AiAgent";
    public const string WhatsApp = "WhatsApp";
    public const string Downloads = "Downloads";

    public static readonly string[] All =
        [Properties, Projects, Customers, Leads, Agents, Bookings, Payments, Reports, PublicListing, QrVisitors, SiteVisits, AiAgent, WhatsApp, Downloads];

    /// <summary>Modules that are not built yet: the switch is stored, but there is nothing to enforce.</summary>
    public static readonly string[] NotBuilt = [AiAgent];

    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        [Properties] = "Property Management", [Projects] = "Project Management", [Customers] = "Customer Management",
        [Leads] = "Lead Management", [Agents] = "Agent Management", [Bookings] = "Booking Management",
        [Payments] = "Payment Management", [Reports] = "Reports and Analytics", [PublicListing] = "Public Property Listing",
        [QrVisitors] = "QR Code Visitor Management", [SiteVisits] = "Site Visit Management", [AiAgent] = "AI Agent",
        [WhatsApp] = "WhatsApp Communication", [Downloads] = "PDF and Excel Downloads"
    };

    public static string Join(IEnumerable<string> features) => string.Join(',', features.Where(f => All.Contains(f)).Distinct().OrderBy(f => Array.IndexOf(All, f)));

    public static IReadOnlySet<string> Parse(string? csv) =>
        (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(f => All.Contains(f)).ToHashSet();
}

public static class DurationUnits
{
    public const string Days = "Days";
    public const string Months = "Months";
}

public static class PaymentMethods
{
    public const string Cash = "Cash";
    public const string Upi = "UPI";
    public const string BankTransfer = "BankTransfer";
    public const string Cheque = "Cheque";
    public const string Card = "Card";
    public const string Other = "Other";
    public static readonly string[] All = [Cash, Upi, BankTransfer, Cheque, Card, Other];
}

public static class PaymentStatuses
{
    public const string Pending = "Pending";
    public const string Verified = "Verified";
    public const string Rejected = "Rejected";
}

public static class SubscriptionActions
{
    public const string Created = "Created";
    public const string Registered = "Registered";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Assigned = "Assigned";
    public const string Renewed = "Renewed";
    public const string Extended = "Extended";
    public const string Upgraded = "Upgraded";
    public const string Suspended = "Suspended";
    public const string Reactivated = "Reactivated";
    public const string FeaturesChanged = "FeaturesChanged";
    public const string PaymentRecorded = "PaymentRecorded";
    public const string PaymentVerified = "PaymentVerified";
    public const string PaymentRejected = "PaymentRejected";
    public const string PlanCreated = "PlanCreated";
    public const string PlanUpdated = "PlanUpdated";
}

public class Organization : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    /// <summary>Upper-case name without spaces/punctuation, used to stop duplicate registrations.</summary>
    public string NormalizedName { get; set; } = string.Empty;
    public string OrganizationType { get; set; } = OrganizationTypes.Builder;
    public string Status { get; set; } = OrganizationStatuses.PendingApproval;
    public bool IsInternal { get; set; }
    public string AdminName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Mobile { get; set; } = string.Empty;
    /// <summary>Last 10 digits of the mobile number.</summary>
    public string NormalizedMobile { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? GstNumber { get; set; }
    public string? ReraNumber { get; set; }

    public int? PlanId { get; set; }
    public SubscriptionPlan? Plan { get; set; }
    /// <summary>First day of the current subscription period (India calendar date).</summary>
    public DateOnly? SubscriptionStartDate { get; set; }
    /// <summary>Last day on which the organization has full access (inclusive, India calendar date).</summary>
    public DateOnly? SubscriptionEndDate { get; set; }
    /// <summary>When set, replaces the plan's module list for this organization (comma-separated <see cref="PlanFeatures"/>).</summary>
    public string? FeatureOverrides { get; set; }
    public int? MaxPropertiesOverride { get; set; }
    public int? MaxProjectsOverride { get; set; }
    public int? MaxUsersOverride { get; set; }
    public int? MaxAgentsOverride { get; set; }
    /// <summary>Keep this organization's listings on the public website after expiry. Null = platform default.</summary>
    public bool? PublicListingsAfterExpiry { get; set; }
    /// <summary>Maintained by the API: may this organization's listings and agents appear on the public website right now.</summary>
    public bool ListingsVisible { get; set; }
    public bool TrialUsed { get; set; }
    /// <summary>Super Admin explicitly allowed one more free trial.</summary>
    public bool ExtraTrialAllowed { get; set; }
    /// <summary>"Admin" (created by Super Admin) or "Public" (self-registered on the website).</summary>
    public string RegistrationSource { get; set; } = "Admin";
    public string? StatusReason { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    /// <summary>The internal CRM lead created for a public registration (24-hour follow-up).</summary>
    public int? LeadId { get; set; }
    public string? Remarks { get; set; }
    /// <summary>Optimistic-concurrency token: PostgreSQL's system column xmin (changes on every update).</summary>
    public uint RowVersion { get; set; }
}

public class SubscriptionPlan : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string DurationUnit { get; set; } = DurationUnits.Months;
    public int DurationValue { get; set; } = 1;
    public decimal Price { get; set; }
    public decimal DiscountAmount { get; set; }
    /// <summary>Null = unlimited.</summary>
    public int? MaxProperties { get; set; }
    public int? MaxProjects { get; set; }
    public int? MaxUsers { get; set; }
    public int? MaxAgents { get; set; }
    public string Features { get; set; } = string.Empty;
    public bool IsTrial { get; set; }
    /// <summary>Duration and amount are chosen per organization.</summary>
    public bool IsCustom { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
}

/// <summary>One billed subscription period (assignment, renewal, upgrade or extension) with its invoice number.</summary>
public class OrganizationSubscription : BaseEntity
{
    public int OrganizationId { get; set; }
    public Organization? Organization { get; set; }
    public int? PlanId { get; set; }
    public string PlanName { get; set; } = string.Empty;
    public string Action { get; set; } = SubscriptionActions.Assigned;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal Amount { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal FinalAmount { get; set; }
    public bool IsTrial { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string Status { get; set; } = "Active";
    public int? CreatedByUserId { get; set; }
    public string? Remarks { get; set; }
    /// <summary>Client-generated id: submitting the same form twice creates one period.</summary>
    public Guid RequestId { get; set; }
    public ICollection<SubscriptionPayment> Payments { get; set; } = new List<SubscriptionPayment>();
}

/// <summary>A subscription payment. Separate from property bookings and customer installments.</summary>
public class SubscriptionPayment : BaseEntity
{
    public int OrganizationId { get; set; }
    public int SubscriptionId { get; set; }
    public OrganizationSubscription? Subscription { get; set; }
    public decimal Amount { get; set; }
    public string Method { get; set; } = PaymentMethods.Cash;
    public string? Reference { get; set; }
    public DateOnly PaidOn { get; set; }
    public string Status { get; set; } = PaymentStatuses.Pending;
    public string ReceiptNumber { get; set; } = string.Empty;
    public Guid RequestId { get; set; }
    public int? RecordedByUserId { get; set; }
    public int? VerifiedByUserId { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? Remarks { get; set; }
}

/// <summary>Append-only history of every subscription change.</summary>
public class SubscriptionAudit
{
    public long Id { get; set; }
    public int OrganizationId { get; set; }
    public int? SubscriptionPlanId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? PreviousPlan { get; set; }
    public string? NewPlan { get; set; }
    public DateOnly? PreviousExpiry { get; set; }
    public DateOnly? NewExpiry { get; set; }
    public string? PreviousStatus { get; set; }
    public string? NewStatus { get; set; }
    public decimal? SubscriptionAmount { get; set; }
    public decimal? DiscountAmount { get; set; }
    public decimal? PaymentAmount { get; set; }
    public string? PaymentReference { get; set; }
    public string? PaymentStatus { get; set; }
    public int? UpdatedByUserId { get; set; }
    public string? UpdatedByName { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? Remarks { get; set; }
}
