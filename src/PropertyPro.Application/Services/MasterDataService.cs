using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

public class MasterDataService(IAppDbContext db, IAuditService audit, ICurrentUser currentUser)
{
    public async Task<AdminLookupsDto> LookupsAsync(CancellationToken ct)
    {
        var agents = await db.Agents.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.FullName)
            .Select(a => new LookupItem(a.Id, a.FullName, 0)).ToListAsync(ct);
        var localities = await db.Localities.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.Name)
            .Select(l => new LookupItem(l.Id, l.Name, 0)).ToListAsync(ct);
        var amenities = await db.Amenities.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Category).ThenBy(a => a.Name)
            .Select(a => new AmenityDto(a.Id, a.Name, a.Icon, a.Category, a.IsActive)).ToListAsync(ct);
        var roles = await db.Roles.AsNoTracking().OrderBy(r => r.Id).Select(r => new LookupItem(r.Id, r.Name, 0)).ToListAsync(ct);
        return new AdminLookupsDto(agents, localities, amenities, roles);
    }

    /// <param name="templates">Flat-generator templates: sale listings not yet placed in a tower, drafts included.</param>
    public async Task<IReadOnlyList<PickerItemDto>> PropertyPickerAsync(string? q, CancellationToken ct, bool templates = false)
    {
        var query = templates
            ? db.Properties.AsNoTracking().Where(p => p.BuildingId == null && p.Purpose == PropertyPurpose.Sale)
            // Tower flats are internal inventory: generated as drafts (not on the public site) but still sellable,
            // so leads, visits and bookings must be able to reference them. Stand-alone draft listings stay hidden.
            : db.Properties.AsNoTracking().Where(p => p.Status != PropertyStatus.Draft || p.BuildingId != null);
        if (currentUser.IsAgent) query = query.Where(p => p.AgentId == currentUser.AgentId || p.Status == PropertyStatus.Available);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = $"%{q.Trim()}%";
            query = query.Where(p => EF.Functions.Like(p.Title, t) || EF.Functions.Like(p.PropertyCode, t) || (p.UnitNumber != null && EF.Functions.Like(p.UnitNumber, t)) ||
                                     (p.Locality != null && EF.Functions.Like(p.Locality.Name, t)));
        }
        return await query.OrderBy(p => p.Title).Take(60)
            .Select(p => new PickerItemDto(p.Id, p.Title, p.PropertyCode + " · " + (p.Locality != null ? p.Locality.Name : "")))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PickerItemDto>> LeadPickerAsync(string? q, int? customerId, CancellationToken ct)
    {
        var query = db.Leads.AsNoTracking().Where(l => l.Status != LeadStatus.Converted && l.Status != LeadStatus.Lost);
        if (currentUser.IsAgent) query = query.Where(l => l.AssignedAgentId == currentUser.AgentId);
        if (customerId.HasValue) query = query.Where(l => l.CustomerId == customerId);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = $"%{q.Trim()}%";
            query = query.Where(l => EF.Functions.Like(l.LeadCode, t) || (l.Customer != null && EF.Functions.Like(l.Customer.FullName, t)));
        }
        return await query.OrderByDescending(l => l.CreatedDate).Take(60)
            .Select(l => new PickerItemDto(l.Id, l.LeadCode + " · " + (l.Customer != null ? l.Customer.FullName : ""), l.Requirement))
            .ToListAsync(ct);
    }

    // ── Localities ──
    public async Task<IReadOnlyList<LocalityDto>> LocalitiesAsync(CancellationToken ct) =>
        await db.Localities.AsNoTracking().OrderBy(l => l.Name)
            .Select(l => new LocalityDto(l.Id, l.Name, l.City, l.Latitude, l.Longitude, l.IsActive, l.Properties.Count()))
            .ToListAsync(ct);

    public async Task<LocalityDto> SaveLocalityAsync(int? id, LocalityUpsertDto dto, CancellationToken ct)
    {
        var name = dto.Name.Trim();
        if (await db.Localities.AnyAsync(l => l.Name == name && l.City == dto.City && l.Id != (id ?? 0), ct))
            throw new ConflictException("This location already exists.");
        Locality entity;
        if (id.HasValue)
        {
            entity = await db.Localities.FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Location", id);
            entity.ModifiedDate = DateTime.UtcNow;
        }
        else
        {
            entity = new Locality();
            db.Localities.Add(entity);
        }
        entity.Name = name;
        entity.City = dto.City.Trim();
        entity.Latitude = dto.Latitude;
        entity.Longitude = dto.Longitude;
        entity.IsActive = dto.IsActive;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(id.HasValue ? "Updated" : "Created", nameof(Locality), entity.Id, entity.Name, ct);
        return (await LocalitiesAsync(ct)).First(l => l.Id == entity.Id);
    }

    public async Task DeleteLocalityAsync(int id, CancellationToken ct)
    {
        var entity = await db.Localities.FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Location", id);
        if (await db.Properties.AnyAsync(p => p.LocalityId == id, ct))
            throw new ConflictException("This location is used by properties. Deactivate it instead.");
        db.Localities.Remove(entity);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Deleted", nameof(Locality), id, entity.Name, ct);
    }

    // ── Amenities ──
    public async Task<IReadOnlyList<AmenityDto>> AmenitiesAsync(CancellationToken ct) =>
        await db.Amenities.AsNoTracking().OrderBy(a => a.Category).ThenBy(a => a.Name)
            .Select(a => new AmenityDto(a.Id, a.Name, a.Icon, a.Category, a.IsActive)).ToListAsync(ct);

    public async Task<AmenityDto> SaveAmenityAsync(int? id, AmenityUpsertDto dto, CancellationToken ct)
    {
        var name = dto.Name.Trim();
        if (await db.Amenities.AnyAsync(a => a.Name == name && a.Id != (id ?? 0), ct)) throw new ConflictException("This amenity already exists.");
        Amenity entity;
        if (id.HasValue)
        {
            entity = await db.Amenities.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Amenity", id);
            entity.ModifiedDate = DateTime.UtcNow;
        }
        else
        {
            entity = new Amenity();
            db.Amenities.Add(entity);
        }
        entity.Name = name;
        entity.Icon = dto.Icon.Trim();
        entity.Category = dto.Category.Trim();
        entity.IsActive = dto.IsActive;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(id.HasValue ? "Updated" : "Created", nameof(Amenity), entity.Id, entity.Name, ct);
        return new AmenityDto(entity.Id, entity.Name, entity.Icon, entity.Category, entity.IsActive);
    }

    public async Task DeleteAmenityAsync(int id, CancellationToken ct)
    {
        var entity = await db.Amenities.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Amenity", id);
        if (await db.PropertyAmenities.AnyAsync(pa => pa.AmenityId == id, ct))
            throw new ConflictException("This amenity is used by properties. Deactivate it instead.");
        db.Amenities.Remove(entity);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Deleted", nameof(Amenity), id, entity.Name, ct);
    }

    // ── Documents (global list) ──
    public async Task<PagedResult<DocumentListItemDto>> DocumentsAsync(DocumentQuery q, CancellationToken ct)
    {
        var query = db.PropertyDocuments.AsNoTracking();
        if (currentUser.IsAgent) query = query.Where(d => d.Property != null && d.Property.AgentId == currentUser.AgentId);
        if (q.PropertyId.HasValue) query = query.Where(d => d.PropertyId == q.PropertyId);
        if (q.DocumentType.HasValue) query = query.Where(d => d.DocumentType == q.DocumentType);
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var t = $"%{q.Q.Trim()}%";
            query = query.Where(d => EF.Functions.Like(d.Title, t) || EF.Functions.Like(d.FileName, t) ||
                                     (d.Property != null && EF.Functions.Like(d.Property.Title, t)));
        }
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(d => d.CreatedDate).Skip(q.Skip).Take(q.PageSize)
            .Select(d => new DocumentListItemDto(d.Id, d.PropertyId, d.Property != null ? d.Property.Title : "", d.Property != null ? d.Property.PropertyCode : "",
                d.Title, d.DocumentType, d.FileName, d.ContentType, d.SizeBytes, d.IsPublic, d.CreatedDate,
                d.UploadedBy != null ? d.UploadedBy.FullName : null))
            .ToListAsync(ct);
        return PagedResult<DocumentListItemDto>.Create(items, total, q.Page, q.PageSize);
    }
}
