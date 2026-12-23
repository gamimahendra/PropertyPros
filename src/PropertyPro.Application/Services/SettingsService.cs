using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Application.Services;

public class CompanySettingsDto
{
    [Required, StringLength(40, MinimumLength = 2)] public string Name { get; set; } = "PropertyPro";
    [StringLength(80)] public string LegalName { get; set; } = "PropertyPro Realty LLP";
    [StringLength(120)] public string Tagline { get; set; } = "Verified properties. Trusted agents. Complete support.";
    [Required, RegularExpression(@"^\+?[0-9 \-]{10,16}$", ErrorMessage = "Enter a valid phone number.")] public string Phone { get; set; } = "+91 98765 43210";
    [RegularExpression(@"^\+?[0-9 \-]{10,16}$", ErrorMessage = "Enter a valid WhatsApp number.")] public string? Whatsapp { get; set; } = "+91 98765 43210";
    [Required, EmailAddress, StringLength(150)] public string Email { get; set; } = "hello@propertypro.in";
    [Required, StringLength(200)] public string Address { get; set; } = "804, Titanium City Centre, 100 Ft Road, Prahlad Nagar, Ahmedabad 380015";
    [StringLength(100)] public string Hours { get; set; } = "Mon – Sat, 9:30 AM – 7:00 PM · Sun by appointment";
    [StringLength(60)] public string Rera { get; set; } = "AG/GJ/AHMEDABAD/AUDA/AA01234/2025";
}

/// <summary>Business settings shown on the website and admin. Stored as JSON in AppSettings (key "Site").</summary>
public class SiteSettingsDto
{
    [Required] public CompanySettingsDto Company { get; set; } = new();
    /// <summary>PNG / JPEG / WebP logo as a base64 data URL (max ~300 KB), or null for the built-in logo.</summary>
    public string? LogoDataUrl { get; set; }
    /// <summary>"lakh" (₹ 52 Lakh) or "full" (₹ 52,00,000).</summary>
    public string PriceStyle { get; set; } = "lakh";
    /// <summary>"sqft" | "sqm" | "sqyd".</summary>
    public string AreaUnit { get; set; } = "sqft";
}

public class SettingsService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit)
{
    public const string SiteKey = "Site";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Regex LogoPattern = new(@"^data:image/(png|jpeg|webp);base64,[A-Za-z0-9+/=]+$", RegexOptions.Compiled);

    public async Task<SiteSettingsDto> GetAsync(CancellationToken ct)
    {
        var row = await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == SiteKey, ct);
        if (row is null) return new SiteSettingsDto();
        try { return JsonSerializer.Deserialize<SiteSettingsDto>(row.Value, Json) ?? new SiteSettingsDto(); }
        catch (JsonException) { return new SiteSettingsDto(); }
    }

    public async Task<SiteSettingsDto> SaveAsync(SiteSettingsDto dto, CancellationToken ct)
    {
        if (!currentUser.IsSuperAdmin) throw new ForbiddenException("Only the PropertyPro Super Admin can change company settings.");
        var errors = new Dictionary<string, string[]>();
        var ctx = new ValidationContext(dto.Company);
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(dto.Company, ctx, results, true))
            foreach (var r in results) errors[$"company.{char.ToLowerInvariant(r.MemberNames.First()[0])}{r.MemberNames.First()[1..]}"] = [r.ErrorMessage ?? "Invalid value"];
        if (dto.LogoDataUrl is { Length: > 0 } logo && (logo.Length > 400_000 || !LogoPattern.IsMatch(logo)))
            errors["logoDataUrl"] = ["The logo must be a PNG, JPEG or WebP image under 300 KB."];
        if (dto.PriceStyle is not ("lakh" or "full")) errors["priceStyle"] = ["Choose Lakh/Crore or full amounts."];
        if (dto.AreaUnit is not ("sqft" or "sqm" or "sqyd")) errors["areaUnit"] = ["Choose sq.ft, sq.m or sq.yd."];
        if (errors.Count > 0) throw new Common.ValidationException(errors);
        if (string.IsNullOrWhiteSpace(dto.LogoDataUrl)) dto.LogoDataUrl = null;

        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == SiteKey, ct);
        if (row is null) { row = new AppSetting { Key = SiteKey }; db.AppSettings.Add(row); }
        row.Value = JsonSerializer.Serialize(dto, Json);
        row.ModifiedDate = DateTime.UtcNow;
        row.ModifiedByUserId = currentUser.UserId;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Updated", nameof(AppSetting), null, $"Company settings updated ({dto.Company.Name}).", ct);
        return dto;
    }

    public async Task<SiteSettingsDto> ResetAsync(CancellationToken ct)
    {
        if (!currentUser.IsSuperAdmin) throw new ForbiddenException("Only the PropertyPro Super Admin can change company settings.");
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == SiteKey, ct);
        if (row != null) { db.AppSettings.Remove(row); await db.SaveChangesAsync(ct); }
        await audit.LogAsync("Updated", nameof(AppSetting), null, "Company settings restored to defaults.", ct);
        return new SiteSettingsDto();
    }
}

/// <summary>Saved properties for signed-in users (any role).</summary>
public class FavoriteService(IAppDbContext db, ICurrentUser currentUser)
{
    private int UserId => currentUser.UserId ?? throw new ForbiddenException("Please sign in.");

    public async Task<IReadOnlyList<int>> IdsAsync(CancellationToken ct) =>
        await db.PropertyFavorites.AsNoTracking().Where(f => f.UserId == UserId && f.Property != null).OrderByDescending(f => f.CreatedDate).Select(f => f.PropertyId).ToListAsync(ct);

    public async Task AddAsync(int propertyId, CancellationToken ct)
    {
        Guard.Against(!await db.Properties.AnyAsync(p => p.Id == propertyId && p.Status != Domain.Enums.PropertyStatus.Draft && p.Status != Domain.Enums.PropertyStatus.Inactive, ct),
            "propertyId", "This property is not available.");
        if (await db.PropertyFavorites.AnyAsync(f => f.UserId == UserId && f.PropertyId == propertyId, ct)) return;
        db.PropertyFavorites.Add(new PropertyFavorite { UserId = UserId, PropertyId = propertyId });
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(int propertyId, CancellationToken ct)
    {
        var f = await db.PropertyFavorites.FirstOrDefaultAsync(x => x.UserId == UserId && x.PropertyId == propertyId, ct);
        if (f is null) return;
        db.PropertyFavorites.Remove(f);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Merges favourites saved in the browser before sign-in.</summary>
    public async Task<IReadOnlyList<int>> MergeAsync(IReadOnlyList<int> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().Take(100).ToList();
        var valid = await db.Properties.Where(p => wanted.Contains(p.Id) && p.Status != Domain.Enums.PropertyStatus.Draft && p.Status != Domain.Enums.PropertyStatus.Inactive).Select(p => p.Id).ToListAsync(ct);
        var existing = await db.PropertyFavorites.Where(f => f.UserId == UserId).Select(f => f.PropertyId).ToListAsync(ct);
        foreach (var id in valid.Except(existing)) db.PropertyFavorites.Add(new PropertyFavorite { UserId = UserId, PropertyId = id });
        await db.SaveChangesAsync(ct);
        return await IdsAsync(ct);
    }
}
