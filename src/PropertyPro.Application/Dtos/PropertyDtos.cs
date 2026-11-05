using System.ComponentModel.DataAnnotations;
using PropertyPro.Application.Common;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Dtos;

public record PropertyCardDto
{
    public int Id { get; init; }
    public string Slug { get; init; } = "";
    public string PropertyCode { get; init; } = "";
    public string Title { get; init; } = "";
    public PropertyType PropertyType { get; init; }
    public PropertyPurpose Purpose { get; init; }
    public decimal Price { get; init; }
    public int AreaSqFt { get; init; }
    public int? Bhk { get; init; }
    public int? Bathrooms { get; init; }
    public int? Parking { get; init; }
    public FurnishingType? Furnishing { get; init; }
    public PossessionStatus Possession { get; init; }
    public string Locality { get; init; } = "";
    public string City { get; init; } = "";
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public string? CoverImageUrl { get; init; }
    public int ImageCount { get; init; }
    public PropertyStatus Status { get; init; }
    public bool IsVerified { get; init; }
    public bool IsFeatured { get; init; }
    public bool IsProject { get; init; }
    public int? AgentId { get; init; }
    public string? AgentName { get; init; }
    public string? AgentPhone { get; init; }
    public string? AgentWhatsApp { get; init; }
    public DateTime CreatedDate { get; init; }
}

public class PropertySearchQuery : PagedQuery
{
    public PropertyPurpose? Purpose { get; set; }
    /// <summary>"residential" | "commercial" — used by the Buy/Rent/Commercial/Project tabs.</summary>
    public string? Category { get; set; }
    public List<PropertyType>? Types { get; set; }
    public List<int>? LocalityIds { get; set; }
    public string? Location { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    /// <summary>BHK values; 4 means 4 or more.</summary>
    public List<int>? Bhk { get; set; }
    public int? MinArea { get; set; }
    public int? MaxArea { get; set; }
    public List<FurnishingType>? Furnishing { get; set; }
    public List<int>? AmenityIds { get; set; }
    public PossessionStatus? Possession { get; set; }
    public bool? Verified { get; set; }
    public bool? Featured { get; set; }
    public bool? IsProject { get; set; }
    public double? North { get; set; }
    public double? South { get; set; }
    public double? East { get; set; }
    public double? West { get; set; }
    public List<int>? Ids { get; set; }
}

public class AdminPropertyQuery : PropertySearchQuery
{
    public PropertyStatus? Status { get; set; }
    public int? AgentId { get; set; }
}

public record MediaDto(int Id, MediaType MediaType, string Url, string? Caption, int SortOrder, bool IsCover);

public record DocumentDto(int Id, string Title, DocumentType DocumentType, string FileName, string ContentType, long SizeBytes, bool IsPublic, DateTime CreatedDate, string? UploadedBy);

public record AmenityDto(int Id, string Name, string Icon, string Category, bool IsActive);

public record NearbyPlaceDto(int Id, string Name, NearbyCategory Category, double Latitude, double Longitude, double DistanceKm);

public record AgentCardDto
{
    public int Id { get; init; }
    public string FullName { get; init; } = "";
    public string Designation { get; init; } = "";
    public string Phone { get; init; } = "";
    public string? WhatsApp { get; init; }
    public string Email { get; init; } = "";
    public string? PhotoUrl { get; init; }
    public int ExperienceYears { get; init; }
    public string? Languages { get; init; }
    public string? Specialization { get; init; }
    public int ActiveListings { get; init; }
    public int DealsClosed { get; init; }
}

public record PropertyDetailDto
{
    public int Id { get; init; }
    public string PropertyCode { get; init; } = "";
    public string Title { get; init; } = "";
    public string Slug { get; init; } = "";
    public PropertyType PropertyType { get; init; }
    public PropertyPurpose Purpose { get; init; }
    public decimal Price { get; init; }
    public decimal? MaintenanceCharges { get; init; }
    public bool PriceNegotiable { get; init; }
    public int AreaSqFt { get; init; }
    public decimal AreaValue { get; init; }
    public AreaUnit AreaUnit { get; init; }
    public int? CarpetAreaSqFt { get; init; }
    public int? Bhk { get; init; }
    public int? Bathrooms { get; init; }
    public int? Balconies { get; init; }
    public int? Floor { get; init; }
    public int? TotalFloors { get; init; }
    public int? Parking { get; init; }
    public FurnishingType? Furnishing { get; init; }
    public PossessionStatus Possession { get; init; }
    public DateTime? PossessionDate { get; init; }
    public int? YearBuilt { get; init; }
    public string? Facing { get; init; }
    public bool IsProject { get; init; }
    public string? ProjectName { get; init; }
    public string? DeveloperName { get; init; }
    public string? ReraNumber { get; init; }
    public int LocalityId { get; init; }
    public string Locality { get; init; } = "";
    public string Address { get; init; } = "";
    public string City { get; init; } = "";
    public string State { get; init; } = "Gujarat";
    public string? Pincode { get; init; }
    public double Latitude { get; init; }
    public double Longitude { get; init; }
    public string Description { get; init; } = "";
    public string? VideoUrl { get; init; }
    public string? MetaTitle { get; init; }
    public string? MetaDescription { get; init; }
    public string? MetaKeywords { get; init; }
    public PropertyStatus Status { get; init; }
    public bool IsVerified { get; init; }
    public bool IsFeatured { get; init; }
    public DateTime? PublishedDate { get; init; }
    public DateTime CreatedDate { get; init; }
    public DateTime? ModifiedDate { get; init; }
    public int ViewCount { get; init; }
    public int EnquiryCount { get; init; }
    public int? AgentId { get; init; }
    public AgentCardDto? Agent { get; init; }
    public IReadOnlyList<MediaDto> Media { get; init; } = [];
    public IReadOnlyList<DocumentDto> Documents { get; init; } = [];
    public IReadOnlyList<AmenityDto> Amenities { get; init; } = [];
    public IReadOnlyList<NearbyPlaceDto> NearbyPlaces { get; init; } = [];
}

public class PropertyUpsertDto : IValidatableObject
{
    [Required, StringLength(150, MinimumLength = 5)]
    public string Title { get; set; } = "";
    [Required] public PropertyType PropertyType { get; set; }
    [Required] public PropertyPurpose Purpose { get; set; }
    [Range(1, 10_000_000_000)] public decimal Price { get; set; }
    [Range(0, 10_000_000)] public decimal? MaintenanceCharges { get; set; }
    public bool PriceNegotiable { get; set; }
    [Range(1, 10_000_000, ErrorMessage = "Enter the built-up area.")] public int AreaSqFt { get; set; }
    /// <summary>Area as typed in the form (optional; defaults to AreaSqFt).</summary>
    [Range(0.01, 100_000_000)] public decimal? AreaValue { get; set; }
    public AreaUnit? AreaUnit { get; set; }
    [Range(1, 10_000_000)] public int? CarpetAreaSqFt { get; set; }
    [Range(1, 20)] public int? Bhk { get; set; }
    [Range(0, 20)] public int? Bathrooms { get; set; }
    [Range(0, 20)] public int? Balconies { get; set; }
    [Range(-2, 200)] public int? Floor { get; set; }
    [Range(0, 200)] public int? TotalFloors { get; set; }
    [Range(0, 50)] public int? Parking { get; set; }
    public FurnishingType? Furnishing { get; set; }
    public PossessionStatus Possession { get; set; } = PossessionStatus.ReadyToMove;
    public DateTime? PossessionDate { get; set; }
    [Range(1900, 2100)] public int? YearBuilt { get; set; }
    [StringLength(30)] public string? Facing { get; set; }
    public bool IsProject { get; set; }
    [StringLength(150)] public string? ProjectName { get; set; }
    [StringLength(150)] public string? DeveloperName { get; set; }
    [StringLength(60)] public string? ReraNumber { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "Location is required.")] public int LocalityId { get; set; }
    [Required, StringLength(300)] public string Address { get; set; } = "";
    [Required, StringLength(80)] public string City { get; set; } = "Ahmedabad";
    [StringLength(80)] public string? State { get; set; }
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Pincode must be 6 digits.")] public string? Pincode { get; set; }
    [Range(-90, 90)] public double Latitude { get; set; }
    [Range(-180, 180)] public double Longitude { get; set; }
    [Required, StringLength(5000, MinimumLength = 30)] public string Description { get; set; } = "";
    [Url, StringLength(500)] public string? VideoUrl { get; set; }
    [StringLength(70)] public string? MetaTitle { get; set; }
    [StringLength(170)] public string? MetaDescription { get; set; }
    [StringLength(250)] public string? MetaKeywords { get; set; }
    [StringLength(150)] public string? Slug { get; set; }
    public int? AgentId { get; set; }
    public PropertyStatus Status { get; set; } = PropertyStatus.Draft;
    public bool IsVerified { get; set; }
    public bool IsFeatured { get; set; }
    public List<int> AmenityIds { get; set; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var residential = PropertyType is PropertyType.Apartment or PropertyType.Villa or PropertyType.IndependentHouse or PropertyType.Penthouse;
        if (residential && Bhk is null)
            yield return new ValidationResult("BHK is required for residential properties.", [nameof(Bhk)]);
        if (Floor.HasValue && TotalFloors.HasValue && Floor > TotalFloors)
            yield return new ValidationResult("Floor cannot be greater than total floors.", [nameof(Floor)]);
        if (CarpetAreaSqFt.HasValue && CarpetAreaSqFt > AreaSqFt)
            yield return new ValidationResult("Carpet area cannot exceed built-up area.", [nameof(CarpetAreaSqFt)]);
        if (Possession == PossessionStatus.UnderConstruction && PossessionDate is null)
            yield return new ValidationResult("Possession date is required for under-construction properties.", [nameof(PossessionDate)]);
        if (Purpose == PropertyPurpose.Rent && Price > 5_000_000)
            yield return new ValidationResult("Monthly rent looks too high — check the amount.", [nameof(Price)]);
        if (YearBuilt.HasValue && YearBuilt > DateTime.UtcNow.Year + 6)
            yield return new ValidationResult("Year of construction looks invalid.", [nameof(YearBuilt)]);
    }
}

public record PropertyStatusDto([Required] PropertyStatus Status);

public record PropertyVerifyDto(bool IsVerified);
public record PropertyFeatureDto(bool IsFeatured);
public record PropertyDeleteImpactDto(int OpenLeads, int UpcomingVisits);
public record PropertyDeleteResultDto(int CancelledVisits);
public record MediaSyncItemDto([Range(1, int.MaxValue)] int Id, [StringLength(150)] string? Caption, bool IsCover);
public record MediaSyncDto([Required] List<MediaSyncItemDto> Items);

public record DocumentVisibilityDto(bool IsPublic);

public record MediaUpdateDto(string? Caption);

public record MediaReorderDto([Required] List<int> OrderedIds);

public record AddMediaUrlDto([Required, Url] string Url, MediaType MediaType, string? Caption);

public record LookupItem(int Id, string Name, int Count = 0);

public record PublicLookupsDto(
    IReadOnlyList<LookupItem> Localities,
    IReadOnlyList<AmenityDto> Amenities,
    IReadOnlyList<KeyValuePair<string, int>> TypeCounts,
    decimal MaxSalePrice,
    decimal MaxRentPrice);

public record SiteStatsDto(int HappyClients, int PropertiesListed, int VerifiedAgents, int Projects, int Localities);
