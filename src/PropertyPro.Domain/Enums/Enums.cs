namespace PropertyPro.Domain.Enums;

public enum PropertyType
{
    Apartment = 1,
    Villa = 2,
    IndependentHouse = 3,
    Penthouse = 4,
    Plot = 5,
    Office = 6,
    Shop = 7,
    Warehouse = 8
}

/// <summary>Buy / Rent purpose of a listing.</summary>
public enum PropertyPurpose
{
    Sale = 1,
    Rent = 2
}

public enum FurnishingType
{
    Unfurnished = 1,
    SemiFurnished = 2,
    FullyFurnished = 3
}

public enum PossessionStatus
{
    ReadyToMove = 1,
    UnderConstruction = 2
}

/// <summary>
/// Lifecycle status of a listing. Stored as text in the database (see the CHECK constraint on Properties.Status).
/// Available and UnderOffer listings are shown on the public website.
/// </summary>
public enum PropertyStatus
{
    Draft = 0,
    Available = 1,
    Sold = 2,
    Rented = 3,
    Inactive = 4,
    UnderOffer = 5
}

/// <summary>Unit the area was entered in. Areas are always also stored in sq.ft (AreaSqFt) for search and sorting.</summary>
public enum AreaUnit
{
    SqFt = 1,
    SqM = 2,
    SqYd = 3
}

public enum MediaType
{
    Image = 1,
    Video = 2,
    FloorPlan = 3
}

public enum DocumentType
{
    Brochure = 1,
    ReraCertificate = 2,
    TitleDeed = 3,
    ApprovedPlan = 4,
    Agreement = 5,
    TaxReceipt = 6,
    Other = 99
}

public enum CustomerType
{
    Buyer = 1,
    Seller = 2,
    Tenant = 3,
    Landlord = 4,
    Investor = 5
}

public enum LeadStatus
{
    New = 1,
    Contacted = 2,
    Interested = 3,
    SiteVisit = 4,
    Negotiation = 5,
    Converted = 6,
    Lost = 7
}

public enum LeadSource
{
    Website = 1,
    WhatsApp = 2,
    Direct = 3,
    Google = 4,
    Facebook = 5,
    Referral = 6,
    PropertyPortal = 7,
    Other = 99
}

public enum LeadPriority
{
    Low = 1,
    Medium = 2,
    High = 3,
    Hot = 4
}

public enum SiteVisitStatus
{
    Scheduled = 1,
    Confirmed = 2,
    Completed = 3,
    Cancelled = 4,
    NoShow = 5
}

public enum FollowUpType
{
    Call = 1,
    WhatsApp = 2,
    Email = 3,
    Meeting = 4
}

public enum FollowUpStatus
{
    Pending = 1,
    Completed = 2,
    Cancelled = 3
}

public enum LeadActivityType
{
    Created = 1,
    Note = 2,
    StatusChanged = 3,
    Assigned = 4,
    Call = 5,
    WhatsApp = 6,
    Email = 7,
    Meeting = 8,
    SiteVisit = 9,
    FollowUp = 10,
    Converted = 11,
    Lost = 12,
    PriorityChanged = 13
}

public enum NearbyCategory
{
    School = 1,
    Hospital = 2,
    Metro = 3,
    Mall = 4
}
