using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PropertyPro.Api.Extensions;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Services;

namespace PropertyPro.Api.Controllers;

/// <summary>Public (no login) visitor registration reached by scanning a property's QR code.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/public/visit")]
public class PublicVisitController(VisitorService service) : ControllerBase
{
    /// <summary>Company + property details for the registration page. 404 for unknown, disabled or replaced QR codes.</summary>
    [HttpGet("{token}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<PublicVisitPageDto>> Page(string token, CancellationToken ct) =>
        await service.GetPublicPageAsync(token, ct) is { } page ? page
            : NotFound(new ProblemDetails { Status = 404, Title = "QR code not valid", Detail = "This QR code is not valid or has been disabled. Please ask the site staff for help." });

    [HttpPost("{token}")]
    [EnableRateLimiting("public-forms")]
    public Task<VisitorRegistrationResult> Register(string token, VisitorRegistrationDto dto, CancellationToken ct) => service.RegisterAsync(token, dto, ct);
}

/// <summary>Property QR codes. Everyone on staff may view and download; only an administrator may generate, regenerate or disable.</summary>
[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/properties/{propertyId:int}/visitor-qr")]
public class VisitorQrController(VisitorService service, IConfiguration configuration) : ControllerBase
{
    private string BaseUrl => (configuration["Site:PublicUrl"] is { Length: > 0 } u ? u : $"{Request.Scheme}://{Request.Host}").TrimEnd('/');

    [HttpGet]
    public Task<VisitorQrDto> Get(int propertyId, CancellationToken ct) => service.GetQrAsync(propertyId, BaseUrl, ct);

    [HttpPost]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<VisitorQrDto> Generate(int propertyId, CancellationToken ct) => service.GenerateQrAsync(propertyId, false, BaseUrl, ct);

    /// <summary>Issues a new token: every previously printed QR code for this property stops working.</summary>
    [HttpPost("regenerate")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<VisitorQrDto> Regenerate(int propertyId, CancellationToken ct) => service.GenerateQrAsync(propertyId, true, BaseUrl, ct);

    [HttpPatch("enabled")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<VisitorQrDto> SetEnabled(int propertyId, [FromQuery] bool value, CancellationToken ct) => service.SetQrEnabledAsync(propertyId, value, BaseUrl, ct);
}

/// <summary>Visitor Management (staff).</summary>
[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/visitors")]
public class VisitorsController(VisitorService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<VisitorListItemDto>> List([FromQuery] VisitorQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    [HttpGet("dashboard")]
    public Task<VisitorDashboardDto> Dashboard([FromQuery] DateTime? from, [FromQuery] DateTime? to, CancellationToken ct) => service.DashboardAsync(from, to, ct);

    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] VisitorQuery query, CancellationToken ct)
    {
        var (content, fileName) = await service.ExportCsvAsync(query, ct);
        return File(content, "text/csv; charset=utf-8", fileName);
    }

    [HttpGet("{id:int}")]
    public Task<VisitorDetailDto> Get(int id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    public async Task<ActionResult<VisitorListItemDto>> Create(VisitorUpsertDto dto, CancellationToken ct)
    {
        var created = await service.CreateAsync(dto, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public Task<VisitorListItemDto> Update(int id, VisitorUpsertDto dto, CancellationToken ct) => service.UpdateAsync(id, dto, ct);

    [HttpPatch("{id:int}/assign")]
    [Authorize(Policy = Policies.Managers)]
    public Task<VisitorListItemDto> Assign(int id, VisitorAssignDto dto, CancellationToken ct) => service.AssignAsync(id, dto.AgentId, ct);

    [HttpPatch("{id:int}/status")]
    public Task<VisitorListItemDto> Status(int id, VisitorStatusDto dto, CancellationToken ct) => service.ChangeStatusAsync(id, dto, ct);

    [HttpPost("{id:int}/check-out")]
    public Task<VisitorListItemDto> CheckOut(int id, CancellationToken ct) => service.ChangeStatusAsync(id, new VisitorStatusDto { Status = "CheckedOut" }, ct);

    [HttpPost("{id:int}/follow-ups")]
    public Task<VisitorFollowUpDto> AddFollowUp(int id, VisitorFollowUpCreateDto dto, CancellationToken ct) => service.AddFollowUpAsync(id, dto, ct);

    [HttpPatch("{id:int}/follow-ups/{followUpId:int}/complete")]
    public async Task<IActionResult> CompleteFollowUp(int id, int followUpId, VisitorFollowUpDoneDto dto, CancellationToken ct)
    {
        await service.CloseFollowUpAsync(id, followUpId, true, dto.Outcome, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/follow-ups/{followUpId:int}/cancel")]
    public async Task<IActionResult> CancelFollowUp(int id, int followUpId, CancellationToken ct)
    {
        await service.CloseFollowUpAsync(id, followUpId, false, null, ct);
        return NoContent();
    }

    [HttpPost("{id:int}/convert-to-customer")]
    public Task<VisitorConvertResult> ToCustomer(int id, CancellationToken ct) => service.ConvertToCustomerAsync(id, ct);

    [HttpPost("{id:int}/convert-to-lead")]
    public Task<VisitorConvertResult> ToLead(int id, CancellationToken ct) => service.ConvertToLeadAsync(id, ct);

    /// <summary>Archives the visit (soft delete). Administrator only.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Archive(int id, CancellationToken ct)
    {
        await service.ArchiveAsync(id, ct);
        return NoContent();
    }
}
