using PropertyPro.Domain.Common;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Domain.Entities;

public class Property : SoftDeleteEntity, ITenantOwned
{
    /// <summary>Owning organization (tenant).</summary>
    public int OrganizationId { get; set; }
    public Organization? Organization { get; set; }
    public string PropertyCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public PropertyType PropertyType { get; set; }
    public PropertyPurpose Purpose { get; set; }

    /// <summary>Sale price, or monthly rent when Purpose = Rent (INR).</summary>
    public decimal Price { get; set; }
    public decimal? MaintenanceCharges { get; set; }
    public bool PriceNegotiable { get; set; }

    /// <summary>Built-up / plot area in sq.ft — used for search, sorting and price per sq.ft.</summary>
    public int AreaSqFt { get; set; }
    /// <summary>Area as entered by the user, in <see cref="AreaUnit"/>.</summary>
    public decimal AreaValue { get; set; }
    public AreaUnit AreaUnit { get; set; } = AreaUnit.SqFt;
    public int? CarpetAreaSqFt { get; set; }
    public int? Bhk { get; set; }
    public int? Bathrooms { get; set; }
    public int? Balconies { get; set; }
    public int? Floor { get; set; }
    public int? TotalFloors { get; set; }
    public int? Parking { get; set; }
    public FurnishingType? Furnishing { get; set; }
    public PossessionStatus Possession { get; set; } = PossessionStatus.ReadyToMove;
    public DateTime? PossessionDate { get; set; }
    public int? YearBuilt { get; set; }
    public string? Facing { get; set; }

    /// <summary>New-launch project listings shown under the "Project" tab.</summary>
    public bool IsProject { get; set; }
    public string? ProjectName { get; set; }
    public string? DeveloperName { get; set; }
    public string? ReraNumber { get; set; }

    // Flat inventory (Database/Inventory/01-install.sql). All optional: ordinary listings leave them empty.
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    public int? BuildingId { get; set; }
    public Building? Building { get; set; }
    public string? Wing { get; set; }
    /// <summary>Flat / shop / office number as printed, e.g. "A-501" or "501".</summary>
    public string? UnitNumber { get; set; }
    public int? SuperBuiltUpAreaSqFt { get; set; }
    public decimal? AdditionalCharges { get; set; }
    public decimal? DiscountAmount { get; set; }
    /// <summary>Held back from sale (management quota, legal hold…). Shown grey on the inventory grid.</summary>
    public bool IsBlocked { get; set; }
    public string? BlockReason { get; set; }
    public string? InventoryRemarks { get; set; }

    public int LocalityId { get; set; }
    public Locality? Locality { get; set; }
    public string Address { get; set; } = string.Empty;
    public string City { get; set; } = "Ahmedabad";
    public string State { get; set; } = "Gujarat";
    public string? Pincode { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    public string Description { get; set; } = string.Empty;
    public string? VideoUrl { get; set; }

    public string? MetaTitle { get; set; }
    public string? MetaDescription { get; set; }
    public string? MetaKeywords { get; set; }

    public int? AgentId { get; set; }
    public Agent? Agent { get; set; }

    public PropertyStatus Status { get; set; } = PropertyStatus.Draft;
    public bool IsVerified { get; set; }
    public bool IsFeatured { get; set; }
    public DateTime? PublishedDate { get; set; }
    public int ViewCount { get; set; }

    public ICollection<PropertyMedia> Media { get; set; } = new List<PropertyMedia>();
    public ICollection<PropertyDocument> Documents { get; set; } = new List<PropertyDocument>();
    public ICollection<PropertyAmenity> Amenities { get; set; } = new List<PropertyAmenity>();
    public ICollection<Lead> Leads { get; set; } = new List<Lead>();
    public ICollection<SiteVisit> SiteVisits { get; set; } = new List<SiteVisit>();
    public ICollection<PropertyFavorite> Favorites { get; set; } = new List<PropertyFavorite>();
}

/// <summary>A property saved by a signed-in website user.</summary>
public class PropertyFavorite
{
    public int UserId { get; set; }
    public User? User { get; set; }
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
}

/// <summary>Business settings (company name, contacts, logo, display preferences) stored as JSON per key.</summary>
public class AppSetting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = "{}";
    public DateTime ModifiedDate { get; set; } = DateTime.UtcNow;
    public int? ModifiedByUserId { get; set; }
}

public class PropertyMedia : BaseEntity
{
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public MediaType MediaType { get; set; } = MediaType.Image;
    /// <summary>Public URL (external CDN URL or /api/files/media/{stored name}).</summary>
    public string Url { get; set; } = string.Empty;
    public string? StoredFileName { get; set; }
    public string? Caption { get; set; }
    public int SortOrder { get; set; }
    public bool IsCover { get; set; }
}

public class PropertyDocument : BaseEntity
{
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public string Title { get; set; } = string.Empty;
    public DocumentType DocumentType { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/pdf";
    public long SizeBytes { get; set; }
    /// <summary>Public documents (e.g. brochure) can be downloaded from the website; others need login.</summary>
    public bool IsPublic { get; set; }
    public int? UploadedByUserId { get; set; }
    public User? UploadedBy { get; set; }
}

public class Amenity : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Icon { get; set; } = "check";
    public string Category { get; set; } = "General";
    public bool IsActive { get; set; } = true;
    public ICollection<PropertyAmenity> Properties { get; set; } = new List<PropertyAmenity>();
}

public class PropertyAmenity
{
    public int PropertyId { get; set; }
    public Property? Property { get; set; }
    public int AmenityId { get; set; }
    public Amenity? Amenity { get; set; }
}

public class Locality : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string City { get; set; } = "Ahmedabad";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public bool IsActive { get; set; } = true;
    public ICollection<Property> Properties { get; set; } = new List<Property>();
}

/// <summary>Points of interest (schools, hospitals, metro, malls) used for nearby-places and map filters.</summary>
public class NearbyPlace : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public NearbyCategory Category { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string City { get; set; } = "Ahmedabad";
}
