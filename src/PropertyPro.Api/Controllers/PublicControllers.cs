using PropertyPro.Infrastructure.Persistence;
using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Api.Extensions;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Application.Services;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Api.Controllers;

/// <summary>Anonymous endpoints used by the public website.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/public")]
public class PublicController(PropertyService properties, AgentService agents, PublicFormService forms) : ControllerBase
{
    [HttpGet("properties")]
    [ResponseCache(Duration = 30, VaryByQueryKeys = ["*"])]
    public Task<ActionResult<PagedResult<PropertyCardDto>>> Search([FromQuery] PropertySearchQuery query) =>
        PublicSearchResponse.RunAsync(HttpContext, ct => properties.SearchPublicAsync(query, ct));

    [HttpGet("properties/{slugOrId}")]
    public Task<PropertyDetailDto> Get(string slugOrId, CancellationToken ct) => properties.GetPublicAsync(slugOrId, ct);

    [HttpGet("properties/{id:int}/similar")]
    public Task<IReadOnlyList<PropertyCardDto>> Similar(int id, [FromQuery] int take = 4, CancellationToken ct = default) =>
        properties.GetSimilarAsync(id, take, ct);

    [HttpGet("compare")]
    public Task<IReadOnlyList<PropertyDetailDto>> Compare([FromQuery] List<int> ids, CancellationToken ct) => properties.CompareAsync(ids, ct);

    [HttpGet("lookups")]
    [ResponseCache(Duration = 300)]
    public Task<PublicLookupsDto> Lookups(CancellationToken ct) => properties.GetLookupsAsync(ct);

    [HttpGet("stats")]
    [ResponseCache(Duration = 300)]
    public Task<SiteStatsDto> Stats(CancellationToken ct) => properties.GetSiteStatsAsync(ct);

    [HttpGet("nearby")]
    public Task<IReadOnlyList<NearbyPlaceDto>> Nearby([FromQuery] double lat, [FromQuery] double lng, [FromQuery] NearbyCategory? category,
        [FromQuery] double radiusKm = 4, CancellationToken ct = default) =>
        properties.GetNearbyAsync(lat, lng, category, Math.Clamp(radiusKm, 0.5, 20), ct);

    [HttpGet("featured")]
    [ResponseCache(Duration = 60, VaryByQueryKeys = ["take"])]
    public Task<IReadOnlyList<PropertyCardDto>> Featured([FromQuery] int take = 6, CancellationToken ct = default) =>
        properties.FeaturedAsync(Math.Clamp(take, 1, 24), ct);

    /// <summary>Company details, logo and display preferences used across the public site.</summary>
    [HttpGet("settings")]
    public Task<SiteSettingsDto> Settings([FromServices] SettingsService settings, CancellationToken ct) => settings.GetAsync(ct);

    [HttpGet("agents")]
    [ResponseCache(Duration = 120)]
    public Task<IReadOnlyList<AgentCardDto>> Agents(CancellationToken ct) => agents.PublicListAsync(ct);

    [HttpGet("agents/{id:int}")]
    public Task<AgentCardDto> Agent(int id, CancellationToken ct) => agents.PublicGetAsync(id, ct);

    [HttpPost("enquiries")]
    [EnableRateLimiting("public-forms")]
    public Task<PublicSubmitResult> Enquiry(EnquiryRequest request, CancellationToken ct) => forms.EnquiryAsync(request, ct);

    [HttpPost("visit-requests")]
    [EnableRateLimiting("public-forms")]
    public Task<PublicSubmitResult> VisitRequest(VisitRequest request, CancellationToken ct) => forms.VisitRequestAsync(request, ct);

    [HttpPost("list-property")]
    [EnableRateLimiting("public-forms")]
    public Task<PublicSubmitResult> ListProperty(ListPropertyRequest request, CancellationToken ct) => forms.ListPropertyAsync(request, ct);

    [HttpPost("contact")]
    [EnableRateLimiting("public-forms")]
    public Task<PublicSubmitResult> Contact(ContactRequest request, CancellationToken ct) => forms.ContactAsync(request, ct);
}

/// <summary>Streams stored files. Media is public; documents are checked against visibility and the caller's role.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/files")]
public class FilesController(PropertyService properties, AgentService agents) : ControllerBase
{
    [HttpGet("media/{storedFileName}")]
    [ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Media(string storedFileName,[FromServices] AppDbContext db, CancellationToken ct)
    {
        var blocked=await (from m in db.PropertyMedia join l in db.Set<LegacyListingApproval>() on m.PropertyId equals l.PropertyId
            join p in db.Properties.IgnoreQueryFilters() on m.PropertyId equals p.Id
            where m.StoredFileName==storedFileName && (!l.Approved||p.IsDeleted||(!PropertyService.PublicStatuses.Contains(p.Status) && p.Status!=PropertyPro.Domain.Enums.PropertyStatus.Sold && p.Status!=PropertyPro.Domain.Enums.PropertyStatus.Rented))
            select m.Id).AnyAsync(ct);
        if(blocked){
            var claim=User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value??User.FindFirst("sub")?.Value;
            if(!User.IsInRole("Admin")||!int.TryParse(claim,out var id)||!await db.Users.AnyAsync(u=>u.Id==id&&u.IsActive&&u.Role!.Name=="Admin"&&db.Set<LegacyMediaReviewer>().Any(g=>g.UserId==u.Id),ct))return NotFound();
        }else if(!await db.Set<LegacyListingApproval>().AnyAsync(l=>db.PropertyMedia.Any(m=>m.PropertyId==l.PropertyId&&m.StoredFileName==storedFileName),ct))Response.Headers.CacheControl="private,max-age=3600"; // browser-only cache: the server does not keep a copy, so a removed photo stops being served at once
        var file = await properties.OpenMediaFileAsync(storedFileName, ct);
        return File(file.Content, file.ContentType, enableRangeProcessing: true);
    }

    [HttpGet("agents/{storedFileName}")]
    [ResponseCache(Duration = 86400)]
    public async Task<IActionResult> AgentPhoto(string storedFileName, CancellationToken ct)
    {
        var file = await agents.OpenPhotoAsync(storedFileName, ct);
        return File(file.Content, file.ContentType);
    }

    [HttpGet("documents/{id:int}")]
    public async Task<IActionResult> Document(int id, [FromQuery] bool download = false, CancellationToken ct = default)
    {
        var file = await properties.OpenDocumentAsync(id, ct);
        Response.Headers.CacheControl = "private, no-store";
        return download ? File(file.Content, file.ContentType, file.FileName) : this.FileResult(file.Content, file.ContentType, file.FileName, inline: true);
    }
}

/// <summary>SEO helpers: XML sitemap of public pages and active listings.</summary>
[ApiController]
[AllowAnonymous]
public class SeoController(IAppDbContext db, IConfiguration configuration) : ControllerBase
{
    [HttpGet("sitemap.xml")]
    [HttpGet("api/public/sitemap.xml")]
    [ResponseCache(Duration = 3600)]
    public async Task<IActionResult> Sitemap(CancellationToken ct)
    {
        var baseUrl = (configuration["Site:PublicUrl"] ?? "https://www.propertypro.in").TrimEnd('/');
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var staticPages = new[] { "", "/properties", "/map-search", "/agents", "/about", "/services", "/contact", "/list-property", "/property-finder" };
        var listings = await db.Properties.AsNoTracking().Where(p => p.Status == PropertyStatus.Available)
            .Select(p => new { p.Slug, Modified = p.ModifiedDate ?? p.CreatedDate }).ToListAsync(ct);
        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement(ns + "urlset",
            staticPages.Select(p => new XElement(ns + "url", new XElement(ns + "loc", baseUrl + p), new XElement(ns + "changefreq", "weekly"))),
            listings.Select(l => new XElement(ns + "url",
                new XElement(ns + "loc", $"{baseUrl}/property/{l.Slug}"),
                new XElement(ns + "lastmod", l.Modified.ToString("yyyy-MM-dd")),
                new XElement(ns + "changefreq", "daily")))));
        return Content(doc.Declaration + doc.ToString(), "application/xml", Encoding.UTF8);
    }
}
