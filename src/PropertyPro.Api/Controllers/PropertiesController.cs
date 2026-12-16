using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PropertyPro.Api.Extensions;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Services;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Api.Controllers;

[ApiController]
[Authorize(Policy = Policies.Staff)]
[Route("api/properties")]
public class PropertiesController(PropertyService service, PropertyCreation creation) : ControllerBase
{
    private const long MaxUpload = 105 * 1024 * 1024;

    [HttpGet]
    public Task<PagedResult<PropertyCardDto>> List([FromQuery] AdminPropertyQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    /// <summary>Featured public listings for the home page.</summary>
    [HttpGet("featured")]
    [AllowAnonymous]
    [ResponseCache(Duration = 60, VaryByQueryKeys = ["take"])]
    public Task<IReadOnlyList<PropertyCardDto>> Featured([FromQuery] int take = 6, CancellationToken ct = default) =>
        service.FeaturedAsync(Math.Clamp(take, 1, 24), ct);

    /// <summary>Public search (same filters as /api/public/properties): only Available, Under Offer, Sold and Rented listings.</summary>
    [HttpGet("search")]
    [AllowAnonymous]
    public Task<ActionResult<PagedResult<PropertyCardDto>>> Search([FromQuery] PropertySearchQuery query) =>
        PublicSearchResponse.RunAsync(HttpContext, ct => service.SearchPublicAsync(query, ct));

    /// <summary>Listing counts per status (plus "All") for the admin filter tabs.</summary>
    [HttpGet("counts")]
    public Task<Dictionary<string, int>> Counts(CancellationToken ct) => service.CountsAsync(ct);

    [HttpGet("{id:int}/delete-impact")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<PropertyDeleteImpactDto> DeleteImpact(int id, CancellationToken ct) => service.DeleteImpactAsync(id, ct);

    [HttpGet("{id:int}")]
    public Task<PropertyDetailDto> Get(int id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    [Authorize(Policy = Policies.PropertyEditors)]
    public async Task<ActionResult<PropertyDetailDto>> Create(PropertyUpsertDto dto, [FromQuery] Guid? submissionId, CancellationToken ct)
    {
        if (submissionId == Guid.Empty) return BadRequest("Invalid submission ID.");
        var created = await creation.SaveAsync(dto, submissionId ?? Guid.NewGuid(), ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public Task<PropertyDetailDto> Update(int id, PropertyUpsertDto dto, CancellationToken ct) => service.UpdateAsync(id, dto, ct);

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.AdminOnly)]
    public Task<PropertyDeleteResultDto> Archive(int id, CancellationToken ct) => service.ArchiveAsync(id, ct);

    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public async Task<IActionResult> SetStatus(int id, PropertyStatusDto dto, CancellationToken ct)
    {
        await service.SetStatusAsync(id, dto.Status, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/verify")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Verify(int id, PropertyVerifyDto dto, CancellationToken ct)
    {
        await service.SetVerifiedAsync(id, dto.IsVerified, ct);
        return NoContent();
    }

    [HttpPatch("{id:int}/featured")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Feature(int id, PropertyFeatureDto dto, CancellationToken ct)
    {
        await service.SetFeaturedAsync(id, dto.IsFeatured, ct);
        return NoContent();
    }

    // ── Media ──

    /// <summary>Applies the gallery as edited in the form: removes media not listed, updates captions, order and the single cover image.</summary>
    [HttpPut("{id:int}/media/sync")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public Task<IReadOnlyList<MediaDto>> SyncMedia(int id, MediaSyncDto dto, CancellationToken ct) => service.SyncMediaAsync(id, dto, ct);

    [HttpPost("{id:int}/media")]
    [Authorize(Policy = Policies.PropertyEditors)]
    [RequestSizeLimit(MaxUpload)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUpload)]
    public async Task<MediaDto> UploadMedia(int id, IFormFile file, [FromForm] MediaType mediaType = MediaType.Image, [FromForm] string? caption = null, CancellationToken ct = default)
    {
        await using var stream = file.OpenReadStream();
        return await service.UploadMediaAsync(id, mediaType, new UploadFile(stream, file.FileName, file.Length), caption, ct);
    }

    [HttpPost("{id:int}/media/url")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public Task<MediaDto> AddMediaUrl(int id, AddMediaUrlDto dto, CancellationToken ct) => service.AddMediaUrlAsync(id, dto, ct);

    [HttpDelete("{id:int}/media/{mediaId:int}")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public async Task<IActionResult> DeleteMedia(int id, int mediaId, CancellationToken ct)
    {
        await service.DeleteMediaAsync(id, mediaId, ct);
        return NoContent();
    }

    [HttpPut("{id:int}/media/{mediaId:int}/cover")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public async Task<IActionResult> SetCover(int id, int mediaId, CancellationToken ct)
    {
        await service.SetCoverAsync(id, mediaId, ct);
        return NoContent();
    }

    [HttpPut("{id:int}/media/{mediaId:int}")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public async Task<IActionResult> UpdateMedia(int id, int mediaId, MediaUpdateDto dto, CancellationToken ct)
    {
        await service.UpdateMediaCaptionAsync(id, mediaId, dto.Caption, ct);
        return NoContent();
    }

    [HttpPut("{id:int}/media/order")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public async Task<IActionResult> ReorderMedia(int id, MediaReorderDto dto, CancellationToken ct)
    {
        await service.ReorderMediaAsync(id, dto.OrderedIds, ct);
        return NoContent();
    }

    // ── Documents ──

    [HttpPost("{id:int}/documents")]
    [Authorize(Policy = Policies.PropertyEditors)]
    [RequestSizeLimit(20 * 1024 * 1024)]
    public async Task<DocumentDto> UploadDocument(int id, IFormFile file, [FromForm] string title, [FromForm] DocumentType documentType = DocumentType.Other,
        [FromForm] bool isPublic = false, CancellationToken ct = default)
    {
        await using var stream = file.OpenReadStream();
        return await service.UploadDocumentAsync(id, title, documentType, isPublic, new UploadFile(stream, file.FileName, file.Length), ct);
    }

    [HttpPatch("{id:int}/documents/{documentId:int}")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public async Task<IActionResult> UpdateDocument(int id, int documentId, DocumentVisibilityDto dto, CancellationToken ct)
    {
        await service.UpdateDocumentVisibilityAsync(id, documentId, dto.IsPublic, ct);
        return NoContent();
    }

    [HttpDelete("{id:int}/documents/{documentId:int}")]
    [Authorize(Policy = Policies.PropertyEditors)]
    public async Task<IActionResult> DeleteDocument(int id, int documentId, CancellationToken ct)
    {
        await service.DeleteDocumentAsync(id, documentId, ct);
        return NoContent();
    }
}
