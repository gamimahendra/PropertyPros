using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PropertyPro.Api.Extensions;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Services;

namespace PropertyPro.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService service) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public Task<LoginResponse> Login(LoginRequest request, CancellationToken ct) => service.LoginAsync(request, ct);

    /// <summary>Public self-registration. Always creates a Customer account (favourites, profile) — never staff.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public Task<LoginResponse> Register(RegisterRequest request, CancellationToken ct) => service.RegisterAsync(request, ct);

    [HttpPut("profile")]
    [Authorize]
    public Task<CurrentUserDto> Profile(UpdateProfileRequest request, CancellationToken ct) => service.UpdateProfileAsync(request, ct);

    [HttpGet("me")]
    [Authorize]
    public Task<CurrentUserDto> Me(CancellationToken ct) => service.MeAsync(ct);

    [HttpPost("change-password")]
    [Authorize]
    public Task<LoginResponse> ChangePassword(ChangePasswordRequest request, CancellationToken ct) => service.ChangePasswordAsync(request, ct);

    /// <summary>Signs the caller out on the server: all of their existing tokens stop working.</summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await service.LogoutAsync(ct);
        return NoContent();
    }
}

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/master")]
public class MasterDataController(MasterDataService service) : ControllerBase
{
    [HttpGet("lookups")]
    public Task<AdminLookupsDto> Lookups(CancellationToken ct) => service.LookupsAsync(ct);

    [HttpGet("property-picker")]
    public Task<IReadOnlyList<PickerItemDto>> PropertyPicker([FromQuery] string? q, [FromQuery] bool templates, CancellationToken ct) => service.PropertyPickerAsync(q, ct, templates);

    [HttpGet("lead-picker")]
    public Task<IReadOnlyList<PickerItemDto>> LeadPicker([FromQuery] string? q, [FromQuery] int? customerId, CancellationToken ct) => service.LeadPickerAsync(q, customerId, ct);

    [HttpGet("localities")]
    public Task<IReadOnlyList<LocalityDto>> Localities(CancellationToken ct) => service.LocalitiesAsync(ct);

    [HttpPost("localities")]
    [Authorize(Policy = Policies.SuperAdmin)]
    public Task<LocalityDto> CreateLocality(LocalityUpsertDto dto, CancellationToken ct) => service.SaveLocalityAsync(null, dto, ct);

    [HttpPut("localities/{id:int}")]
    [Authorize(Policy = Policies.SuperAdmin)]
    public Task<LocalityDto> UpdateLocality(int id, LocalityUpsertDto dto, CancellationToken ct) => service.SaveLocalityAsync(id, dto, ct);

    [HttpDelete("localities/{id:int}")]
    [Authorize(Policy = Policies.SuperAdmin)]
    public async Task<IActionResult> DeleteLocality(int id, CancellationToken ct)
    {
        await service.DeleteLocalityAsync(id, ct);
        return NoContent();
    }

    [HttpGet("amenities")]
    public Task<IReadOnlyList<AmenityDto>> Amenities(CancellationToken ct) => service.AmenitiesAsync(ct);

    [HttpPost("amenities")]
    [Authorize(Policy = Policies.SuperAdmin)]
    public Task<AmenityDto> CreateAmenity(AmenityUpsertDto dto, CancellationToken ct) => service.SaveAmenityAsync(null, dto, ct);

    [HttpPut("amenities/{id:int}")]
    [Authorize(Policy = Policies.SuperAdmin)]
    public Task<AmenityDto> UpdateAmenity(int id, AmenityUpsertDto dto, CancellationToken ct) => service.SaveAmenityAsync(id, dto, ct);

    [HttpDelete("amenities/{id:int}")]
    [Authorize(Policy = Policies.SuperAdmin)]
    public async Task<IActionResult> DeleteAmenity(int id, CancellationToken ct)
    {
        await service.DeleteAmenityAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/documents")]
public class DocumentsController(MasterDataService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<DocumentListItemDto>> List([FromQuery] DocumentQuery query, CancellationToken ct) => service.DocumentsAsync(query, ct);
}

[ApiController]
[Authorize(Policy = Policies.Managers)]
[Route("api/reports")]
public class ReportsController(ReportService service) : ControllerBase
{
    [HttpGet]
    public IReadOnlyList<ReportDefinitionDto> Definitions() => ReportService.Definitions;

    [HttpGet("{key}")]
    public Task<ReportResultDto> Run(string key, [FromQuery] ReportQuery query, CancellationToken ct) => service.RunAsync(key, query, ct);

    [HttpGet("{key}/csv")]
    public async Task<IActionResult> Csv(string key, [FromQuery] ReportQuery query, CancellationToken ct)
    {
        var (content, fileName) = await service.ExportCsvAsync(key, query, ct);
        return File(content, "text/csv", fileName);
    }

    /// <summary>Client-side exports (Excel / PDF / print) are generated in the browser; this records them in the audit log.</summary>
    [HttpPost("{key}/exported")]
    public async Task<IActionResult> Exported(string key, [FromQuery] string format, CancellationToken ct)
    {
        if (format is not ("csv" or "excel" or "pdf" or "print")) return BadRequest();
        if (ReportService.Definitions.All(d => d.Key != key)) return NotFound();
        await service.LogClientExportAsync(key, format, ct);
        return NoContent();
    }
}

[ApiController]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/users")]
public class UsersController(UserService service) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<UserDto>> List(CancellationToken ct) => service.ListAsync(ct);

    [HttpGet("roles")]
    public Task<IReadOnlyList<RoleDto>> Roles(CancellationToken ct) => service.RolesAsync(ct);

    [HttpPost]
    public Task<UserDto> Create(UserUpsertDto dto, CancellationToken ct) => service.CreateAsync(dto, ct);

    [HttpPut("{id:int}")]
    public Task<UserDto> Update(int id, UserUpsertDto dto, CancellationToken ct) => service.UpdateAsync(id, dto, ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Deactivate(int id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}

[ApiController]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/audit-logs")]
public class AuditLogsController(AuditQueryService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<AuditLogDto>> List([FromQuery] AuditQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    [HttpGet("facets")]
    public Task<object> Facets(CancellationToken ct) => service.FacetsAsync(ct);
}

[ApiController]
[Route("api/settings")]
public class SettingsController(SettingsService service) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    public Task<SiteSettingsDto> Get(CancellationToken ct) => service.GetAsync(ct);

    [HttpPut]
    [Authorize(Policy = Policies.SuperAdmin)]
    public Task<SiteSettingsDto> Save(SiteSettingsDto dto, CancellationToken ct) => service.SaveAsync(dto, ct);

    /// <summary>Restores the default company details (does not touch any other data).</summary>
    [HttpDelete]
    [Authorize(Policy = Policies.SuperAdmin)]
    public Task<SiteSettingsDto> Reset(CancellationToken ct) => service.ResetAsync(ct);
}

/// <summary>Saved (favourite) properties of the signed-in user.</summary>
[ApiController]
[Authorize]
[Route("api/favorites")]
public class FavoritesController(FavoriteService service) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<int>> List(CancellationToken ct) => service.IdsAsync(ct);

    [HttpPost("{propertyId:int}")]
    public async Task<IActionResult> Add(int propertyId, CancellationToken ct)
    {
        await service.AddAsync(propertyId, ct);
        return NoContent();
    }

    [HttpDelete("{propertyId:int}")]
    public async Task<IActionResult> Remove(int propertyId, CancellationToken ct)
    {
        await service.RemoveAsync(propertyId, ct);
        return NoContent();
    }

    /// <summary>Merges favourites saved in the browser before sign-in; returns the combined list.</summary>
    [HttpPost("merge")]
    public Task<IReadOnlyList<int>> Merge(FavoriteMergeDto dto, CancellationToken ct) => service.MergeAsync(dto.PropertyIds ?? [], ct);
}

public record FavoriteMergeDto([property: System.ComponentModel.DataAnnotations.MaxLength(200)] List<int>? PropertyIds);
