using PropertyPro.Api.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Services;

namespace PropertyPro.Api.Controllers;

/// <summary>Projects, buildings and the floor-wise flat inventory. Gated by the Projects plan module.</summary>
[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/inventory")]
public class InventoryController(InventoryService service) : ControllerBase
{
    [HttpGet]
    public Task<InventoryResultDto> Grid([FromQuery] InventoryQuery query, CancellationToken ct) => service.GridAsync(query, ct);

    [HttpGet("filters")]
    public Task<InventoryFiltersDto> Filters([FromQuery] int? projectId, [FromQuery] int? buildingId, CancellationToken ct) => service.FiltersAsync(projectId, buildingId, ct);

    [HttpGet("units/{propertyId:int}")]
    public Task<UnitDetailDto> Unit(int propertyId, CancellationToken ct) => service.UnitAsync(propertyId, ct);

    [HttpPut("units/{propertyId:int}/block")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<UnitDetailDto> Block(int propertyId, BlockUnitDto dto, CancellationToken ct) => service.SetBlockedAsync(propertyId, dto, ct);

    [HttpGet("projects")]
    public Task<IReadOnlyList<ProjectDto>> Projects(CancellationToken ct) => service.ProjectsAsync(ct);

    [HttpPost("projects")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<ProjectDto> CreateProject(ProjectUpsertDto dto, CancellationToken ct) => service.SaveProjectAsync(null, dto, ct);

    [HttpPut("projects/{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<ProjectDto> UpdateProject(int id, ProjectUpsertDto dto, CancellationToken ct) => service.SaveProjectAsync(id, dto, ct);

    [HttpDelete("projects/{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> DeleteProject(int id, CancellationToken ct) { await service.DeleteProjectAsync(id, ct); return NoContent(); }

    [HttpGet("buildings")]
    public Task<IReadOnlyList<BuildingDto>> Buildings([FromQuery] int? projectId, CancellationToken ct) => service.BuildingsAsync(projectId, ct);

    [HttpPost("buildings")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<BuildingDto> CreateBuilding(BuildingUpsertDto dto, CancellationToken ct) => service.SaveBuildingAsync(null, dto, ct);

    [HttpPut("buildings/{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<BuildingDto> UpdateBuilding(int id, BuildingUpsertDto dto, CancellationToken ct) => service.SaveBuildingAsync(id, dto, ct);

    [HttpDelete("buildings/{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> DeleteBuilding(int id, CancellationToken ct) { await service.DeleteBuildingAsync(id, ct); return NoContent(); }

    [HttpPost("buildings/generate-units")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<GenerateUnitsResultDto> Generate(GenerateUnitsDto dto, CancellationToken ct) => service.GenerateUnitsAsync(dto, ct);
}

/// <summary>Reservations and bookings. Gated by the Bookings plan module; payments by the Payments module.</summary>
[ApiController]
[Authorize(Policy = Policies.Managers)]
[Route("api/bookings")]
public class BookingsController(BookingService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<BookingDto>> List([FromQuery] BookingQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    [HttpGet("{id:int}")]
    public Task<BookingDto> Get(int id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    public Task<BookingDto> Create(BookingCreateDto dto, CancellationToken ct) => service.CreateAsync(dto, ct);

    [HttpPost("{id:int}/convert")]
    public Task<BookingDto> Convert(int id, ConvertReservationDto dto, CancellationToken ct) => service.ConvertAsync(id, dto, ct);

    [HttpPost("{id:int}/cancel")]
    public Task<BookingDto> Cancel(int id, CancelBookingDto dto, CancellationToken ct) => service.CancelAsync(id, dto, ct);

    [HttpPost("{id:int}/complete")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<BookingDto> Complete(int id, CancellationToken ct) => service.CompleteAsync(id, ct);
}

[ApiController]
[Authorize(Policy = Policies.Managers)]
[Route("api/payments")]
public class CustomerPaymentsController(BookingService service) : ControllerBase
{
    [HttpPost("booking/{bookingId:int}")]
    public Task<CustomerPaymentDto> Add(int bookingId, PaymentInputDto dto, CancellationToken ct) => service.AddPaymentAsync(bookingId, dto, ct);

    [HttpPost("{id:int}/reverse")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<CustomerPaymentDto> Reverse(int id, CancelBookingDto dto, CancellationToken ct) => service.ReversePaymentAsync(id, dto, ct);

    [HttpGet("{id:int}/receipt")]
    public Task<ReceiptDto> Receipt(int id, CancellationToken ct) => service.ReceiptAsync(id, ct);
}

/// <summary>Customer 360° and customer documents (under /api/customers, gated by the Customers module).</summary>
[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/customers/{customerId:int}")]
public class Customer360Controller(Customer360Service service, CustomerDocumentService documents) : ControllerBase
{
    private const long MaxDocument = 16 * 1024 * 1024;

    [HttpGet("360")]
    public Task<Customer360Dto> Get(int customerId, CancellationToken ct) => service.GetAsync(customerId, ct);

    [HttpGet("timeline")]
    public Task<TimelinePageDto> Timeline(int customerId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        service.TimelineAsync(customerId, page, pageSize, ct);

    [HttpGet("documents")]
    public Task<IReadOnlyList<CustomerDocumentDto>> Documents(int customerId, CancellationToken ct) => documents.ListAsync(customerId, ct);

    [HttpPost("documents")]
    [Authorize(Policy = Policies.Managers)]
    [RequestSizeLimit(MaxDocument)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxDocument)]
    public async Task<CustomerDocumentDto> Upload(int customerId, IFormFile file, [FromForm] string documentType, [FromForm] string? title = null,
        [FromForm] string? number = null, [FromForm] int? bookingId = null, CancellationToken ct = default)
    {
        await using var stream = file.OpenReadStream();
        return await documents.UploadAsync(customerId, documentType, title, number, bookingId, stream, file.FileName, file.Length, ct);
    }

    [HttpGet("documents/{documentId:int}/file")]
    [Authorize(Policy = Policies.Managers)]
    public async Task<IActionResult> Download(int customerId, int documentId, [FromQuery] bool inline = false, CancellationToken ct = default)
    {
        var (stream, contentType, fileName) = await documents.OpenAsync(customerId, documentId, ct);
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return inline && contentType is "application/pdf" or "image/jpeg" or "image/png" or "image/webp"
            ? File(stream, contentType)
            : File(stream, contentType, fileName);
    }

    [HttpDelete("documents/{documentId:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> DeleteDocument(int customerId, int documentId, CancellationToken ct)
    {
        await documents.DeleteAsync(customerId, documentId, ct);
        return NoContent();
    }
}
