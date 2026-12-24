using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

public sealed record UploadFile(Stream Content, string FileName, long Length);

public sealed record FileDownload(Stream Content, string FileName, string ContentType);

public class PropertyService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit, IFileStorage storage, SubscriptionLimits limits)
{
    public const string MediaFolder = "media";
    public const string DocumentFolder = "documents";

    private static readonly PropertyType[] CommercialTypes = [PropertyType.Office, PropertyType.Shop, PropertyType.Warehouse];
    /// <summary>Statuses that make a listing visible on the public website.</summary>
    public static readonly PropertyStatus[] PublicStatuses = [PropertyStatus.Available, PropertyStatus.UnderOffer];

    private IQueryable<Property> Published() => db.Properties.AsNoTracking().Where(p => p.Status == PropertyStatus.Available || p.Status == PropertyStatus.UnderOffer);

    public async Task<IReadOnlyList<PropertyCardDto>> FeaturedAsync(int take, CancellationToken ct) =>
        await Published().Where(p => p.IsFeatured).OrderByDescending(p => p.IsVerified).ThenByDescending(p => p.CreatedDate)
            .Take(Math.Clamp(take, 1, 24)).Select(Projections.PropertyCard).ToListAsync(ct);

    // ───────────────────────── Public website ─────────────────────────

    public async Task<PagedResult<PropertyCardDto>> SearchPublicAsync(PropertySearchQuery query, CancellationToken ct)
    {
        var q = ApplyFilters(Published(), query);
        var total = await q.CountAsync(ct);
        var items = await ApplySort(q, query.Sort).Skip(query.Skip).Take(query.PageSize)
            .Select(Projections.PropertyCard).ToListAsync(ct);
        return PagedResult<PropertyCardDto>.Create(items, total, query.Page, query.PageSize);
    }

    public async Task<PropertyDetailDto> GetPublicAsync(string slugOrId, CancellationToken ct)
    {
        var q = db.Properties.Where(p => p.Status == PropertyStatus.Available || p.Status == PropertyStatus.UnderOffer || ((p.Status == PropertyStatus.Sold || p.Status == PropertyStatus.Rented) && (p.ProjectId == null || p.PublishedDate != null)));
        var entity = int.TryParse(slugOrId, out var id)
            ? await q.FirstOrDefaultAsync(p => p.Id == id, ct)
            : await q.FirstOrDefaultAsync(p => p.Slug == slugOrId, ct);
        if (entity is null) throw new NotFoundException("Property", slugOrId);

        entity.ViewCount++;
        await db.SaveChangesAsync(ct);
        return await BuildDetailAsync(entity.Id, publicOnly: true, ct);
    }

    public async Task<IReadOnlyList<PropertyCardDto>> GetSimilarAsync(int id, int take, CancellationToken ct)
    {
        var p = await db.Properties.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Property", id);
        var minPrice = p.Price * 0.6m;
        var maxPrice = p.Price * 1.5m;
        return await db.Properties.AsNoTracking()
            .Where(x => x.Id != id && (x.Status == PropertyStatus.Available || x.Status == PropertyStatus.UnderOffer) && x.Purpose == p.Purpose)
            .OrderByDescending(x => (x.LocalityId == p.LocalityId ? 2 : 0) + (x.PropertyType == p.PropertyType ? 2 : 0) +
                                     (x.Price >= minPrice && x.Price <= maxPrice ? 1 : 0))
            .ThenByDescending(x => x.IsFeatured)
            .Take(Math.Clamp(take, 1, 12))
            .Select(Projections.PropertyCard).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PropertyDetailDto>> CompareAsync(IReadOnlyList<int> ids, CancellationToken ct)
    {
        Guard.Against(ids.Count is < 1 or > 3, "ids", "Select between 1 and 3 properties to compare.");
        var result = new List<PropertyDetailDto>();
        foreach (var id in ids.Distinct())
        {
            var exists = await db.Properties.AnyAsync(p => p.Id == id && p.Status != PropertyStatus.Draft && p.Status != PropertyStatus.Inactive, ct);
            if (exists) result.Add(await BuildDetailAsync(id, publicOnly: true, ct));
        }
        return result;
    }

    public async Task<PublicLookupsDto> GetLookupsAsync(CancellationToken ct)
    {
        var active = Published();
        var localities = await db.Localities.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.Name)
            .Select(l => new LookupItem(l.Id, l.Name, l.Properties.Count(p => !p.IsDeleted && (p.Status == PropertyStatus.Available || p.Status == PropertyStatus.UnderOffer))))
            .ToListAsync(ct);
        var amenities = await db.Amenities.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Name)
            .Select(a => new AmenityDto(a.Id, a.Name, a.Icon, a.Category, a.IsActive)).ToListAsync(ct);
        var typeCounts = (await active.GroupBy(p => p.PropertyType).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
            .Select(x => new KeyValuePair<string, int>(x.Key.ToString(), x.Count)).ToList();
        var maxSale = await active.Where(p => p.Purpose == PropertyPurpose.Sale).MaxAsync(p => (decimal?)p.Price, ct) ?? 0;
        var maxRent = await active.Where(p => p.Purpose == PropertyPurpose.Rent).MaxAsync(p => (decimal?)p.Price, ct) ?? 0;
        return new PublicLookupsDto(localities, amenities, typeCounts, maxSale, maxRent);
    }

    public async Task<SiteStatsDto> GetSiteStatsAsync(CancellationToken ct)
    {
        var deals = await db.Deals.CountAsync(ct);
        var listed = await Published().CountAsync(ct);
        var agents = await db.Agents.CountAsync(a => a.IsActive, ct);
        var projects = await Published().CountAsync(p => p.IsProject, ct);
        var localities = await Published().Select(p => p.LocalityId).Distinct().CountAsync(ct);
        return new SiteStatsDto(1200 + deals, listed, agents, projects, localities);
    }

    public async Task<IReadOnlyList<NearbyPlaceDto>> GetNearbyAsync(double lat, double lng, NearbyCategory? category, double radiusKm, CancellationToken ct)
    {
        // Pre-filter with a bounding box in SQL, then compute exact distance in memory.
        var delta = radiusKm / 111.0;
        var q = db.NearbyPlaces.AsNoTracking().Where(n =>
            n.Latitude >= lat - delta && n.Latitude <= lat + delta &&
            n.Longitude >= lng - delta * 1.2 && n.Longitude <= lng + delta * 1.2);
        if (category.HasValue) q = q.Where(n => n.Category == category);
        var places = await q.ToListAsync(ct);
        return places
            .Select(n => new NearbyPlaceDto(n.Id, n.Name, n.Category, n.Latitude, n.Longitude,
                Math.Round(GeoHelper.DistanceKm(lat, lng, n.Latitude, n.Longitude), 1)))
            .Where(n => n.DistanceKm <= radiusKm)
            .OrderBy(n => n.DistanceKm).ToList();
    }

    // ───────────────────────── Admin ─────────────────────────

    public async Task<PagedResult<PropertyCardDto>> ListAsync(AdminPropertyQuery query, CancellationToken ct)
    {
        var q = db.Properties.AsNoTracking();
        if (currentUser.IsAgent) q = q.Where(p => p.AgentId == currentUser.AgentId);
        if (query.Status.HasValue) q = q.Where(p => p.Status == query.Status);
        if (query.AgentId.HasValue) q = q.Where(p => p.AgentId == query.AgentId);
        q = ApplyFilters(q, query);
        var total = await q.CountAsync(ct);
        var items = await ApplySort(q, query.Sort).Skip(query.Skip).Take(query.PageSize)
            .Select(Projections.PropertyCard).ToListAsync(ct);
        return PagedResult<PropertyCardDto>.Create(items, total, query.Page, query.PageSize);
    }

    /// <summary>Listing counts per status for the admin status tabs (respects the agent's scope).</summary>
    public async Task<Dictionary<string, int>> CountsAsync(CancellationToken ct)
    {
        var q = db.Properties.AsNoTracking();
        if (currentUser.IsAgent) q = q.Where(p => p.AgentId == currentUser.AgentId);
        var rows = await q.GroupBy(p => p.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var result = new Dictionary<string, int> { ["All"] = rows.Sum(r => r.Count) };
        foreach (var s in Enum.GetValues<PropertyStatus>()) result[s.ToString()] = rows.FirstOrDefault(r => r.Key == s)?.Count ?? 0;
        return result;
    }

    /// <summary>What deleting a property affects — shown in the confirmation dialog.</summary>
    public async Task<PropertyDeleteImpactDto> DeleteImpactAsync(int id, CancellationToken ct)
    {
        if (!await db.Properties.AnyAsync(p => p.Id == id, ct)) throw new NotFoundException("Property", id);
        return new PropertyDeleteImpactDto(
            await db.Leads.CountAsync(l => l.PropertyId == id && l.Status != LeadStatus.Converted && l.Status != LeadStatus.Lost, ct),
            await db.SiteVisits.CountAsync(v => v.PropertyId == id && (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed), ct));
    }

    public async Task<PropertyDetailDto> GetAsync(int id, CancellationToken ct)
    {
        var p = await db.Properties.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Property", id);
        EnsureCanView(p);
        return await BuildDetailAsync(id, publicOnly: false, ct);
    }

    public async Task<PropertyDetailDto> CreateAsync(PropertyUpsertDto dto, CancellationToken ct)
    {
        await limits.EnsureCanAddAsync(SubscriptionLimits.Properties, ct);
        await ValidateReferencesAsync(dto, null, ct);
        var entity = new Property { PropertyCode = "PENDING" };
        Guard.Against(PublicStatuses.Contains(dto.Status), "media", "Add at least one photo before publishing — save the listing as a draft, upload photos, then publish.");
        Apply(entity, dto);
        if (currentUser.IsAgent) entity.AgentId = currentUser.AgentId; // agents always own what they create
        entity.Slug = $"tmp-{Guid.NewGuid():N}";
        db.Properties.Add(entity);
        await db.SaveChangesAsync(ct);

        entity.PropertyCode = $"PP-{1000 + entity.Id}";
        entity.Slug = await UniqueSlugAsync(dto.Slug, entity, ct);
        await SetAmenitiesAsync(entity.Id, dto.AmenityIds, ct);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Created", nameof(Property), entity.Id, $"Property {entity.PropertyCode} \"{entity.Title}\" added as {entity.Status.Label()}.", ct);
        return await BuildDetailAsync(entity.Id, false, ct);
    }

    public async Task<PropertyDetailDto> UpdateAsync(int id, PropertyUpsertDto dto, CancellationToken ct)
    {
        var entity = await db.Properties.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Property", id);
        EnsureCanEdit(entity);
        await ValidateReferencesAsync(dto, id, ct);
        var before = entity.Status;
        var previousAgent = entity.AgentId;
        if (PublicStatuses.Contains(dto.Status))
            Guard.Against(!await db.PropertyMedia.AnyAsync(m => m.PropertyId == id && m.MediaType == MediaType.Image, ct), "media", "Add at least one photo before publishing.");
        Apply(entity, dto);
        if (currentUser.IsAgent) entity.AgentId = previousAgent;
        if (PublicStatuses.Contains(entity.Status) && entity.PublishedDate is null) entity.PublishedDate = DateTime.UtcNow;
        entity.Slug = await UniqueSlugAsync(dto.Slug, entity, ct);
        entity.ModifiedDate = DateTime.UtcNow;
        await SetAmenitiesAsync(entity.Id, dto.AmenityIds, ct);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Updated", nameof(Property), entity.Id,
            $"Property {entity.PropertyCode} \"{entity.Title}\" updated{(before != entity.Status ? $" (status {before.Label()} → {entity.Status.Label()})" : "")}.", ct);
        return await BuildDetailAsync(entity.Id, false, ct);
    }

    /// <summary>
    /// Soft delete: the listing leaves admin lists, dashboard counts and the website. Leads keep their history;
    /// scheduled visits for the property are cancelled. All in one transaction (single SaveChanges).
    /// </summary>
    public async Task<PropertyDeleteResultDto> ArchiveAsync(int id, CancellationToken ct)
    {
        var entity = await db.Properties.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Property", id);
        if (!currentUser.IsAdmin) throw new ForbiddenException("Only administrators can delete properties.");
        var booking = await db.Bookings.Where(b => b.PropertyId == id && BookingStatuses.Active.Contains(b.Status)).Select(b => b.BookingNumber).FirstOrDefaultAsync(ct);
        if (booking is not null) throw new ConflictException($"This flat has a reservation, booking or sale on record ({booking}) and cannot be deleted.");
        entity.IsDeleted = true;
        entity.DeletedDate = DateTime.UtcNow;
        entity.Status = PropertyStatus.Inactive;
        entity.IsFeatured = false;
        var visits = await db.SiteVisits.Where(v => v.PropertyId == id && (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed)).ToListAsync(ct);
        foreach (var v in visits)
        {
            v.Status = SiteVisitStatus.Cancelled;
            v.Notes = string.Join(" · ", new[] { v.Notes, "Cancelled: property was deleted" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (v.LeadId.HasValue)
                db.LeadActivities.Add(new LeadActivity { LeadId = v.LeadId.Value, ActivityType = LeadActivityType.SiteVisit, CreatedByUserId = currentUser.UserId,
                    Description = $"Site visit cancelled because {entity.Title} was deleted." });
        }
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Deleted", nameof(Property), id, $"Property {entity.PropertyCode} \"{entity.Title}\" deleted{(visits.Count > 0 ? $" · {visits.Count} visit(s) cancelled" : "")}.", ct);
        return new PropertyDeleteResultDto(visits.Count);
    }

    public async Task SetStatusAsync(int id, PropertyStatus status, CancellationToken ct)
    {
        var entity = await db.Properties.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Property", id);
        EnsureCanEdit(entity);
        var old = entity.Status;
        if (old == status) return;
        if (PublicStatuses.Contains(status))
            Guard.Against(!await db.PropertyMedia.AnyAsync(m => m.PropertyId == id && m.MediaType == MediaType.Image, ct), "status", "Add at least one photo before publishing this listing.");
        entity.Status = status;
        if (PublicStatuses.Contains(status) && entity.PublishedDate is null) entity.PublishedDate = DateTime.UtcNow;
        entity.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("StatusChanged", nameof(Property), id, $"Property {entity.PropertyCode} status changed from {old.Label()} to {status.Label()}.", ct);
    }

    public async Task SetVerifiedAsync(int id, bool verified, CancellationToken ct)
    {
        if (!currentUser.IsAdmin) throw new ForbiddenException("Only administrators can verify listings.");
        var entity = await db.Properties.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Property", id);
        entity.IsVerified = verified;
        entity.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Verified", nameof(Property), id, $"Property {entity.PropertyCode} {(verified ? "marked" : "unmarked")} as verified.", ct);
    }

    public async Task SetFeaturedAsync(int id, bool featured, CancellationToken ct)
    {
        if (!currentUser.IsAdmin) throw new ForbiddenException("Only administrators can feature listings.");
        var entity = await db.Properties.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Property", id);
        entity.IsFeatured = featured;
        entity.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Featured", nameof(Property), id, $"Property {entity.PropertyCode} {(featured ? "marked" : "unmarked")} as featured.", ct);
    }

    /// <summary>
    /// Applies the final photo / floor-plan list from the property form in one transaction:
    /// media not in the list are removed (files deleted), captions and order are saved, and exactly one image becomes the cover.
    /// </summary>
    public async Task<IReadOnlyList<MediaDto>> SyncMediaAsync(int propertyId, MediaSyncDto dto, CancellationToken ct)
    {
        var property = await LoadEditableAsync(propertyId, ct);
        var all = await db.PropertyMedia.Where(m => m.PropertyId == propertyId).ToListAsync(ct);
        var keep = dto.Items.Select(i => i.Id).ToHashSet();
        Guard.Against(dto.Items.Any(i => all.All(m => m.Id != i.Id)), "items", "One of the images does not belong to this property.");
        var removed = all.Where(m => !keep.Contains(m.Id)).ToList();
        foreach (var m in removed) db.PropertyMedia.Remove(m);
        foreach (var group in dto.Items.Select((item, index) => (item, index, media: all.First(m => m.Id == item.Id))).GroupBy(x => x.media.MediaType))
        {
            var order = 0;
            foreach (var (item, _, media) in group.OrderBy(x => x.index))
            {
                media.SortOrder = order++;
                media.Caption = string.IsNullOrWhiteSpace(item.Caption) ? null : item.Caption.Trim()[..Math.Min(item.Caption.Trim().Length, 150)];
                media.IsCover = media.MediaType == MediaType.Image && item.IsCover;
            }
        }
        var images = all.Where(m => keep.Contains(m.Id) && m.MediaType == MediaType.Image).OrderBy(m => m.SortOrder).ToList();
        if (images.Count > 0 && images.Count(m => m.IsCover) != 1)
        {
            var cover = images.FirstOrDefault(m => m.IsCover) ?? images[0];
            foreach (var m in images) m.IsCover = m == cover;
        }
        property.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        foreach (var m in removed.Where(m => m.StoredFileName != null)) await storage.DeleteAsync(MediaFolder, m.StoredFileName!, ct);
        if (removed.Count > 0) await audit.LogAsync("MediaDeleted", nameof(Property), propertyId, $"Property {property.PropertyCode}: {removed.Count} image(s) removed.", ct);
        return all.Where(m => keep.Contains(m.Id)).OrderBy(m => m.MediaType).ThenByDescending(m => m.IsCover).ThenBy(m => m.SortOrder).Select(ToDto).ToList();
    }

    // ───────────────────────── Media ─────────────────────────

    public async Task<MediaDto> UploadMediaAsync(int propertyId, MediaType type, UploadFile file, string? caption, CancellationToken ct)
    {
        var property = await LoadEditableAsync(propertyId, ct);
        var kind = type switch { MediaType.Video => UploadKind.Video, MediaType.FloorPlan => UploadKind.FloorPlan, _ => UploadKind.Image };
        var contentType = await ValidateUploadAsync(kind, file);
        var stored = await storage.SaveAsync(file.Content, file.FileName, contentType, MediaFolder, ct);

        var sort = await db.PropertyMedia.Where(m => m.PropertyId == propertyId && m.MediaType == type).CountAsync(ct);
        var hasCover = await db.PropertyMedia.AnyAsync(m => m.PropertyId == propertyId && m.IsCover, ct);
        var media = new PropertyMedia
        {
            PropertyId = propertyId,
            MediaType = type,
            StoredFileName = stored.StoredFileName,
            Url = $"/api/files/media/{stored.StoredFileName}",
            Caption = string.IsNullOrWhiteSpace(caption) ? Path.GetFileNameWithoutExtension(file.FileName) : caption.Trim(),
            SortOrder = sort,
            IsCover = type == MediaType.Image && !hasCover
        };
        db.PropertyMedia.Add(media);
        property.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("MediaUploaded", nameof(Property), propertyId, $"Property {property.PropertyCode}: {(type == MediaType.FloorPlan ? "floor plan" : "photo")} uploaded.", ct);
        return ToDto(media);
    }

    public async Task<MediaDto> AddMediaUrlAsync(int propertyId, AddMediaUrlDto dto, CancellationToken ct)
    {
        await LoadEditableAsync(propertyId, ct);
        Guard.Against(!dto.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase), "url", "Only https URLs are allowed.");
        var sort = await db.PropertyMedia.CountAsync(m => m.PropertyId == propertyId && m.MediaType == dto.MediaType, ct);
        var hasCover = await db.PropertyMedia.AnyAsync(m => m.PropertyId == propertyId && m.IsCover, ct);
        var media = new PropertyMedia
        {
            PropertyId = propertyId, MediaType = dto.MediaType, Url = dto.Url, Caption = dto.Caption,
            SortOrder = sort, IsCover = dto.MediaType == MediaType.Image && !hasCover
        };
        db.PropertyMedia.Add(media);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("MediaAdded", nameof(Property), propertyId, dto.Url, ct);
        return ToDto(media);
    }

    public async Task DeleteMediaAsync(int propertyId, int mediaId, CancellationToken ct)
    {
        await LoadEditableAsync(propertyId, ct);
        var media = await db.PropertyMedia.FirstOrDefaultAsync(m => m.Id == mediaId && m.PropertyId == propertyId, ct)
                    ?? throw new NotFoundException("Media", mediaId);
        db.PropertyMedia.Remove(media);
        if (media.IsCover)
        {
            var next = await db.PropertyMedia.Where(m => m.PropertyId == propertyId && m.Id != mediaId && m.MediaType == MediaType.Image)
                .OrderBy(m => m.SortOrder).FirstOrDefaultAsync(ct);
            if (next != null) next.IsCover = true;
        }
        await db.SaveChangesAsync(ct);
        if (media.StoredFileName != null) await storage.DeleteAsync(MediaFolder, media.StoredFileName, ct);
        await audit.LogAsync("MediaDeleted", nameof(Property), propertyId, media.Caption ?? media.Url, ct);
    }

    public async Task SetCoverAsync(int propertyId, int mediaId, CancellationToken ct)
    {
        await LoadEditableAsync(propertyId, ct);
        var all = await db.PropertyMedia.Where(m => m.PropertyId == propertyId).ToListAsync(ct);
        var target = all.FirstOrDefault(m => m.Id == mediaId) ?? throw new NotFoundException("Media", mediaId);
        Guard.Against(target.MediaType != MediaType.Image, "mediaId", "Only images can be used as the cover.");
        foreach (var m in all) m.IsCover = m.Id == mediaId;
        await db.SaveChangesAsync(ct);
    }

    public async Task ReorderMediaAsync(int propertyId, IReadOnlyList<int> orderedIds, CancellationToken ct)
    {
        await LoadEditableAsync(propertyId, ct);
        var all = await db.PropertyMedia.Where(m => m.PropertyId == propertyId).ToListAsync(ct);
        for (var i = 0; i < orderedIds.Count; i++)
        {
            var m = all.FirstOrDefault(x => x.Id == orderedIds[i]);
            if (m != null) m.SortOrder = i;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateMediaCaptionAsync(int propertyId, int mediaId, string? caption, CancellationToken ct)
    {
        await LoadEditableAsync(propertyId, ct);
        var media = await db.PropertyMedia.FirstOrDefaultAsync(m => m.Id == mediaId && m.PropertyId == propertyId, ct)
                    ?? throw new NotFoundException("Media", mediaId);
        media.Caption = caption?.Trim();
        await db.SaveChangesAsync(ct);
    }

    public async Task<FileDownload> OpenMediaFileAsync(string storedFileName, CancellationToken ct)
    {
        var media = await db.PropertyMedia.AsNoTracking().FirstOrDefaultAsync(m => m.StoredFileName == storedFileName, ct)
                    ?? throw new NotFoundException("File", storedFileName);
        var stream = await storage.OpenReadAsync(MediaFolder, storedFileName, ct) ?? throw new NotFoundException("File", storedFileName);
        var ext = Path.GetExtension(storedFileName);
        return new FileDownload(stream, storedFileName, FileRules.ContentTypes.GetValueOrDefault(ext, "application/octet-stream"));
    }

    // ───────────────────────── Documents ─────────────────────────

    public async Task<DocumentDto> UploadDocumentAsync(int propertyId, string title, DocumentType type, bool isPublic, UploadFile file, CancellationToken ct)
    {
        await LoadEditableAsync(propertyId, ct);
        Guard.Against(string.IsNullOrWhiteSpace(title) || title.Length > 150, "title", "Document title is required (max 150 characters).");
        var contentType = await ValidateUploadAsync(UploadKind.Document, file);
        var stored = await storage.SaveAsync(file.Content, file.FileName, contentType, DocumentFolder, ct);
        var doc = new PropertyDocument
        {
            PropertyId = propertyId, Title = title.Trim(), DocumentType = type, IsPublic = isPublic,
            FileName = Path.GetFileName(file.FileName), StoredFileName = stored.StoredFileName,
            ContentType = contentType, SizeBytes = stored.SizeBytes, UploadedByUserId = currentUser.UserId
        };
        db.PropertyDocuments.Add(doc);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("DocumentUploaded", nameof(Property), propertyId, $"{doc.Title} ({doc.FileName})", ct);
        return new DocumentDto(doc.Id, doc.Title, doc.DocumentType, doc.FileName, doc.ContentType, doc.SizeBytes, doc.IsPublic, doc.CreatedDate, currentUser.UserName);
    }

    public async Task UpdateDocumentVisibilityAsync(int propertyId, int documentId, bool isPublic, CancellationToken ct)
    {
        await LoadEditableAsync(propertyId, ct);
        var doc = await db.PropertyDocuments.FirstOrDefaultAsync(d => d.Id == documentId && d.PropertyId == propertyId, ct)
                  ?? throw new NotFoundException("Document", documentId);
        doc.IsPublic = isPublic;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteDocumentAsync(int propertyId, int documentId, CancellationToken ct)
    {
        await LoadEditableAsync(propertyId, ct);
        var doc = await db.PropertyDocuments.FirstOrDefaultAsync(d => d.Id == documentId && d.PropertyId == propertyId, ct)
                  ?? throw new NotFoundException("Document", documentId);
        db.PropertyDocuments.Remove(doc);
        await db.SaveChangesAsync(ct);
        await storage.DeleteAsync(DocumentFolder, doc.StoredFileName, ct);
        await audit.LogAsync("DocumentDeleted", nameof(Property), propertyId, doc.Title, ct);
    }

    /// <summary>Public documents are downloadable by anyone; private ones require an authenticated staff user.</summary>
    public async Task<FileDownload> OpenDocumentAsync(int documentId, CancellationToken ct)
    {
        var doc = await db.PropertyDocuments.AsNoTracking().Include(d => d.Property).FirstOrDefaultAsync(d => d.Id == documentId, ct)
                  ?? throw new NotFoundException("Document", documentId);
        if (!doc.IsPublic)
        {
            // Private documents (title deeds, agreements…) are for staff only: Admin, Sales, or the agent who owns the listing.
            // Website (Customer) accounts are signed in too, so "authenticated" alone is not enough.
            if (!currentUser.IsAuthenticated) throw new ForbiddenException("Please sign in to download this document.");
            var allowed = currentUser.IsAdmin || currentUser.IsSales || (currentUser.IsAgent && doc.Property?.AgentId == currentUser.AgentId);
            if (!allowed) throw new ForbiddenException("This document is private.");
        }
        var stream = await storage.OpenReadAsync(DocumentFolder, doc.StoredFileName, ct) ?? throw new NotFoundException("File", doc.FileName);
        if (currentUser.IsAuthenticated) await audit.LogAsync("DocumentDownloaded", nameof(PropertyDocument), doc.Id, doc.Title, ct);
        return new FileDownload(stream, doc.FileName, doc.ContentType);
    }

    // ───────────────────────── Helpers ─────────────────────────

    public static IQueryable<Property> ApplyFilters(IQueryable<Property> q, PropertySearchQuery f)
    {
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var term = $"%{f.Q.Trim()}%";
            q = q.Where(p => EF.Functions.Like(p.Title, term) || EF.Functions.Like(p.Address, term) ||
                             EF.Functions.Like(p.PropertyCode, term) ||
                             (p.ProjectName != null && EF.Functions.Like(p.ProjectName, term)) ||
                             (p.Locality != null && EF.Functions.Like(p.Locality.Name, term)));
        }
        if (!string.IsNullOrWhiteSpace(f.Location))
        {
            var loc = $"%{f.Location.Trim()}%";
            q = q.Where(p => EF.Functions.Like(p.City, loc) || (p.Locality != null && EF.Functions.Like(p.Locality.Name, loc)));
        }
        if (f.Ids is { Count: > 0 }) q = q.Where(p => f.Ids.Contains(p.Id));
        if (f.Purpose.HasValue) q = q.Where(p => p.Purpose == f.Purpose);
        if (string.Equals(f.Category, "commercial", StringComparison.OrdinalIgnoreCase))
            q = q.Where(p => CommercialTypes.Contains(p.PropertyType));
        else if (string.Equals(f.Category, "residential", StringComparison.OrdinalIgnoreCase))
            q = q.Where(p => !CommercialTypes.Contains(p.PropertyType));
        if (f.Types is { Count: > 0 }) q = q.Where(p => f.Types.Contains(p.PropertyType));
        if (f.LocalityIds is { Count: > 0 }) q = q.Where(p => f.LocalityIds.Contains(p.LocalityId));
        if (f.MinPrice.HasValue) q = q.Where(p => p.Price >= f.MinPrice);
        if (f.MaxPrice.HasValue) q = q.Where(p => p.Price <= f.MaxPrice);
        if (f.Bhk is { Count: > 0 })
        {
            var exact = f.Bhk.Where(b => b < 4).ToList();
            var fourPlus = f.Bhk.Any(b => b >= 4);
            q = q.Where(p => p.Bhk != null && (exact.Contains(p.Bhk.Value) || (fourPlus && p.Bhk >= 4)));
        }
        if (f.MinArea.HasValue) q = q.Where(p => p.AreaSqFt >= f.MinArea);
        if (f.MaxArea.HasValue) q = q.Where(p => p.AreaSqFt <= f.MaxArea);
        if (f.Furnishing is { Count: > 0 }) q = q.Where(p => p.Furnishing != null && f.Furnishing.Contains(p.Furnishing.Value));
        if (f.AmenityIds is { Count: > 0 })
        {
            foreach (var amenityId in f.AmenityIds.Distinct())
                q = q.Where(p => p.Amenities.Any(a => a.AmenityId == amenityId));
        }
        if (f.Possession.HasValue) q = q.Where(p => p.Possession == f.Possession);
        if (f.Verified == true) q = q.Where(p => p.IsVerified);
        if (f.Featured == true) q = q.Where(p => p.IsFeatured);
        if (f.IsProject.HasValue) q = q.Where(p => p.IsProject == f.IsProject);
        if (f.North.HasValue && f.South.HasValue && f.East.HasValue && f.West.HasValue)
            q = q.Where(p => p.Latitude <= f.North && p.Latitude >= f.South && p.Longitude <= f.East && p.Longitude >= f.West);
        return q;
    }

    public static IQueryable<Property> ApplySort(IQueryable<Property> q, string? sort) => (sort ?? "latest").ToLowerInvariant() switch
    {
        "price_asc" => q.OrderBy(p => p.Price).ThenBy(p => p.Id),
        "price_desc" => q.OrderByDescending(p => p.Price).ThenBy(p => p.Id),
        "area_desc" => q.OrderByDescending(p => p.AreaSqFt).ThenBy(p => p.Id),
        "popular" => q.OrderByDescending(p => p.ViewCount).ThenBy(p => p.Id),
        "featured" => q.OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.IsVerified).ThenByDescending(p => p.CreatedDate),
        "title" => q.OrderBy(p => p.Title),
        "title_desc" => q.OrderByDescending(p => p.Title),
        "oldest" => q.OrderBy(p => p.CreatedDate).ThenBy(p => p.Id),
        _ => q.OrderByDescending(p => p.CreatedDate).ThenByDescending(p => p.Id)
    };

    private async Task<PropertyDetailDto> BuildDetailAsync(int id, bool publicOnly, CancellationToken ct)
    {
        var p = await db.Properties.AsNoTracking()
            .Include(x => x.Locality)
            .Include(x => x.Media)
            .Include(x => x.Amenities).ThenInclude(a => a.Amenity)
            .Include(x => x.Documents).ThenInclude(d => d.UploadedBy)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Property", id);

        AgentCardDto? agent = null;
        if (p.AgentId.HasValue)
            agent = await db.Agents.AsNoTracking().Where(a => a.Id == p.AgentId).Select(Projections.AgentCard).FirstOrDefaultAsync(ct);

        var enquiries = await db.Leads.CountAsync(l => l.PropertyId == id, ct);
        var nearby = await GetNearbyAsync(p.Latitude, p.Longitude, null, 5, ct);

        return new PropertyDetailDto
        {
            Id = p.Id, PropertyCode = p.PropertyCode, Title = p.Title, Slug = p.Slug, PropertyType = p.PropertyType, Purpose = p.Purpose,
            Price = p.Price, MaintenanceCharges = p.MaintenanceCharges, PriceNegotiable = p.PriceNegotiable,
            AreaSqFt = p.AreaSqFt, AreaValue = p.AreaValue, AreaUnit = p.AreaUnit, CarpetAreaSqFt = p.CarpetAreaSqFt, Bhk = p.Bhk, Bathrooms = p.Bathrooms, Balconies = p.Balconies,
            Floor = p.Floor, TotalFloors = p.TotalFloors, Parking = p.Parking, Furnishing = p.Furnishing, Possession = p.Possession,
            PossessionDate = p.PossessionDate, YearBuilt = p.YearBuilt, Facing = p.Facing, IsProject = p.IsProject,
            ProjectName = p.ProjectName, DeveloperName = p.DeveloperName, ReraNumber = p.ReraNumber,
            LocalityId = p.LocalityId, Locality = p.Locality?.Name ?? "", Address = p.Address, City = p.City, State = p.State, Pincode = p.Pincode,
            Latitude = p.Latitude, Longitude = p.Longitude, Description = p.Description, VideoUrl = p.VideoUrl,
            MetaTitle = p.MetaTitle, MetaDescription = p.MetaDescription, MetaKeywords = p.MetaKeywords,
            Status = p.Status, IsVerified = p.IsVerified, IsFeatured = p.IsFeatured, PublishedDate = p.PublishedDate,
            CreatedDate = p.CreatedDate, ModifiedDate = p.ModifiedDate, ViewCount = p.ViewCount, EnquiryCount = enquiries,
            AgentId = p.AgentId, Agent = agent,
            Media = p.Media.OrderBy(m => m.MediaType).ThenByDescending(m => m.IsCover).ThenBy(m => m.SortOrder).Select(ToDto).ToList(),
            Documents = p.Documents.Where(d => !publicOnly || d.IsPublic).OrderBy(d => d.DocumentType)
                .Select(d => new DocumentDto(d.Id, d.Title, d.DocumentType, d.FileName, d.ContentType, d.SizeBytes, d.IsPublic, d.CreatedDate, d.UploadedBy?.FullName))
                .ToList(),
            Amenities = p.Amenities.Where(a => a.Amenity != null).Select(a => a.Amenity!)
                .OrderBy(a => a.Name).Select(a => new AmenityDto(a.Id, a.Name, a.Icon, a.Category, a.IsActive)).ToList(),
            NearbyPlaces = nearby.Take(12).ToList()
        };
    }

    private static MediaDto ToDto(PropertyMedia m) => new(m.Id, m.MediaType, m.Url, m.Caption, m.SortOrder, m.IsCover);

    private static void Apply(Property e, PropertyUpsertDto d)
    {
        e.Title = d.Title.Trim();
        e.PropertyType = d.PropertyType;
        e.Purpose = d.Purpose;
        e.Price = d.Price;
        e.MaintenanceCharges = d.MaintenanceCharges;
        e.PriceNegotiable = d.PriceNegotiable;
        e.AreaSqFt = d.AreaSqFt;
        e.AreaUnit = d.AreaUnit ?? AreaUnit.SqFt;
        e.AreaValue = d.AreaValue is > 0 ? Math.Round(d.AreaValue.Value, 2) : d.AreaSqFt;
        e.CarpetAreaSqFt = d.CarpetAreaSqFt;
        var isLand = d.PropertyType == PropertyType.Plot;
        e.Bhk = isLand ? null : d.Bhk;
        e.Bathrooms = isLand ? null : d.Bathrooms;
        e.Balconies = isLand ? null : d.Balconies;
        e.Floor = isLand ? null : d.Floor;
        e.TotalFloors = isLand ? null : d.TotalFloors;
        e.Parking = d.Parking;
        e.Furnishing = isLand ? null : d.Furnishing;
        e.Possession = d.Possession;
        e.PossessionDate = d.Possession == PossessionStatus.UnderConstruction ? d.PossessionDate : null;
        e.YearBuilt = d.YearBuilt;
        e.Facing = d.Facing?.Trim();
        e.IsProject = d.IsProject;
        e.ProjectName = d.ProjectName?.Trim();
        e.DeveloperName = d.DeveloperName?.Trim();
        e.ReraNumber = d.ReraNumber?.Trim();
        e.LocalityId = d.LocalityId;
        e.Address = d.Address.Trim();
        e.City = d.City.Trim();
        e.State = string.IsNullOrWhiteSpace(d.State) ? "Gujarat" : d.State.Trim();
        e.Pincode = d.Pincode;
        e.Latitude = d.Latitude;
        e.Longitude = d.Longitude;
        e.Description = d.Description.Trim();
        e.VideoUrl = d.VideoUrl;
        e.MetaTitle = d.MetaTitle?.Trim();
        e.MetaDescription = d.MetaDescription?.Trim();
        e.MetaKeywords = d.MetaKeywords?.Trim();
        e.AgentId = d.AgentId;
        e.Status = d.Status;
        e.IsFeatured = d.IsFeatured;
        e.IsVerified = d.IsVerified;
    }

    private async Task ValidateReferencesAsync(PropertyUpsertDto dto, int? id, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        var locality = await db.Localities.AsNoTracking().FirstOrDefaultAsync(l => l.Id == dto.LocalityId, ct);
        if (locality is null) errors[nameof(dto.LocalityId)] = ["Select a valid location."];
        if (dto.AgentId.HasValue && !await db.Agents.AnyAsync(a => a.Id == dto.AgentId && a.IsActive, ct))
            errors[nameof(dto.AgentId)] = ["Select an active agent."];
        if (dto.AmenityIds.Count > 0)
        {
            var valid = await db.Amenities.CountAsync(a => dto.AmenityIds.Contains(a.Id), ct);
            if (valid != dto.AmenityIds.Distinct().Count()) errors[nameof(dto.AmenityIds)] = ["One or more amenities are invalid."];
        }
        if (!currentUser.IsAdmin && dto.IsVerified)
        {
            var currentlyVerified = id.HasValue && await db.Properties.AnyAsync(p => p.Id == id && p.IsVerified, ct);
            if (!currentlyVerified) errors[nameof(dto.IsVerified)] = ["Only administrators can mark a listing as verified."];
        }
        if (errors.Count > 0) throw new ValidationException(errors);
        // Fall back to the locality centre when no coordinates were given.
        if (locality != null && dto.Latitude == 0 && dto.Longitude == 0)
        {
            dto.Latitude = locality.Latitude;
            dto.Longitude = locality.Longitude;
        }
    }

    private async Task<string> UniqueSlugAsync(string? requested, Property entity, CancellationToken ct)
    {
        string baseSlug;
        if (!string.IsNullOrWhiteSpace(requested)) baseSlug = SlugHelper.Slugify(requested);
        else
        {
            var locality = await db.Localities.AsNoTracking().Where(l => l.Id == entity.LocalityId).Select(l => l.Name).FirstOrDefaultAsync(ct);
            baseSlug = SlugHelper.Slugify($"{entity.Title} {locality} {entity.City} {entity.PropertyCode}");
        }
        var slug = baseSlug;
        var i = 2;
        // Slugs are website addresses, so they are unique across all organizations.
        while (await db.Properties.IgnoreTenant().AnyAsync(p => p.Slug == slug && p.Id != entity.Id, ct)) slug = $"{baseSlug}-{i++}";
        return slug;
    }

    private async Task SetAmenitiesAsync(int propertyId, IEnumerable<int> amenityIds, CancellationToken ct)
    {
        var wanted = amenityIds.Distinct().ToHashSet();
        var existing = await db.PropertyAmenities.Where(a => a.PropertyId == propertyId).ToListAsync(ct);
        foreach (var e in existing.Where(e => !wanted.Contains(e.AmenityId))) db.PropertyAmenities.Remove(e);
        foreach (var id in wanted.Where(w => existing.All(e => e.AmenityId != w)))
            db.PropertyAmenities.Add(new PropertyAmenity { PropertyId = propertyId, AmenityId = id });
    }

    private async Task<Property> LoadEditableAsync(int propertyId, CancellationToken ct)
    {
        var p = await db.Properties.FirstOrDefaultAsync(x => x.Id == propertyId, ct) ?? throw new NotFoundException("Property", propertyId);
        EnsureCanEdit(p);
        return p;
    }

    private void EnsureCanView(Property p)
    {
        if (currentUser.IsAgent && p.AgentId != currentUser.AgentId && p.Status != PropertyStatus.Available)
            throw new ForbiddenException("This property is not assigned to you.");
    }

    private void EnsureCanEdit(Property p)
    {
        if (currentUser.IsAdmin) return;
        if (currentUser.IsAgent && p.AgentId == currentUser.AgentId) return;
        throw new ForbiddenException("You can only edit properties assigned to you.");
    }

    internal static async Task<string> ValidateUploadAsync(UploadKind kind, UploadFile file)
    {
        var header = new byte[16];
        var read = 0;
        if (file.Content.CanSeek) file.Content.Position = 0;
        while (read < header.Length)
        {
            var n = await file.Content.ReadAsync(header.AsMemory(read, header.Length - read));
            if (n == 0) break;
            read += n;
        }
        if (file.Content.CanSeek) file.Content.Position = 0;
        return FileRules.Validate(kind, file.FileName, file.Length, header.AsSpan(0, read));
    }
}
