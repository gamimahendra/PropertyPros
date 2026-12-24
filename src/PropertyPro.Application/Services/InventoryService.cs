using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>Who may see and do what in the inventory, bookings and Customer 360°.</summary>
public static class InventoryAccess
{
    /// <summary>Prices of flats are public, but booking values, payments and inventory totals are for Admin and Sales.</summary>
    public static bool CanSeeFinancials(ICurrentUser u) => u.IsAdmin || u.IsSales;
    public static bool CanBook(ICurrentUser u) => u.IsAdmin || u.IsSales;
    public static bool CanManage(ICurrentUser u) => u.IsAdmin;
    /// <summary>Cash receipts are only visible to organization admins.</summary>
    public static bool CanSeeCash(ICurrentUser u) => u.IsAdmin;
}

/// <summary>The single rule that turns a flat and its active booking into the colour on the grid.</summary>
public static class InventoryRules
{
    public static string UnitStatus(PropertyStatus propertyStatus, bool blocked, string? activeBookingStatus) =>
        blocked || propertyStatus == PropertyStatus.Inactive ? UnitStatuses.Blocked
        : activeBookingStatus == BookingStatuses.Completed || propertyStatus is PropertyStatus.Sold or PropertyStatus.Rented ? UnitStatuses.Sold
        : activeBookingStatus == BookingStatuses.Booked ? UnitStatuses.BookingInProgress
        : activeBookingStatus == BookingStatuses.Reserved ? UnitStatuses.Reserved
        : UnitStatuses.Available;

    /// <summary>
    /// Status counted on the dashboard. Tower flats are kept as drafts (not on the public site), so their own status
    /// would report sellable stock as "Draft"; they are counted by their place in the grid instead.
    /// </summary>
    public static PropertyStatus StockStatus(PropertyStatus propertyStatus, bool inTower, bool blocked, string? activeBookingStatus) =>
        !inTower || propertyStatus == PropertyStatus.Rented ? propertyStatus
        : UnitStatus(propertyStatus, blocked, activeBookingStatus) switch
        {
            UnitStatuses.Available => PropertyStatus.Available,
            UnitStatuses.Sold => PropertyStatus.Sold,
            UnitStatuses.Blocked => PropertyStatus.Inactive,
            _ => PropertyStatus.UnderOffer
        };

    public static decimal ListFinalPrice(decimal price, decimal? additional, decimal? discount) =>
        Math.Max(0, price + (additional ?? 0) - (discount ?? 0));

    /// <summary>"{F}{U}" → 501, "{W}-{F}{U}" → A-501. {U} is the 2-digit position on the floor.</summary>
    public static string UnitNumber(string? format, string? wing, int floor, int position)
    {
        var f = string.IsNullOrWhiteSpace(format) ? "{F}{U}" : format.Trim();
        var floorText = floor == 0 ? "G" : floor.ToString();
        return f.Replace("{W}", wing ?? "").Replace("{F}", floorText).Replace("{U}", position.ToString("00")).Trim('-', ' ');
    }

    public static IReadOnlyList<string> SplitWings(string? csv) =>
        (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

public class InventoryService(IAppDbContext db, ICurrentUser user, IAuditService audit, SubscriptionLimits limits, BookingService bookings)
{
    // ───────── Projects ─────────
    public async Task<IReadOnlyList<ProjectDto>> ProjectsAsync(CancellationToken ct) =>
        await db.Projects.AsNoTracking().OrderBy(p => p.Name)
            .Select(p => new ProjectDto(p.Id, p.Name, p.Code, p.ReraNumber, p.Address, p.City, p.LocalityId, p.Locality != null ? p.Locality.Name : null,
                p.Description, p.Buildings.Count(b => !b.IsDeleted), db.Properties.Count(x => x.ProjectId == p.Id)))
            .ToListAsync(ct);

    public async Task<ProjectDto> SaveProjectAsync(int? id, ProjectUpsertDto dto, CancellationToken ct)
    {
        EnsureManager();
        var name = Clean(dto.Name, "name", "Project name", 150, required: true)!;
        Guard.Against(await db.Projects.AnyAsync(p => p.Name == name && p.Id != (id ?? 0), ct), "name", "A project with this name already exists.");
        if (dto.LocalityId is { } loc) Guard.Against(!await db.Localities.AnyAsync(l => l.Id == loc, ct), "localityId", "Choose a valid locality.");
        Project p;
        if (id is { } existing) p = await db.Projects.FirstOrDefaultAsync(x => x.Id == existing, ct) ?? throw new NotFoundException("Project", existing);
        else
        {
            await limits.EnsureCanAddAsync(SubscriptionLimits.Projects, ct);
            p = new Project();
            db.Projects.Add(p);
        }
        p.Name = name;
        p.Code = Clean(dto.Code, "code", "Code", 30);
        p.ReraNumber = Clean(dto.ReraNumber, "reraNumber", "RERA number", 60);
        p.Address = Clean(dto.Address, "address", "Address", 300);
        p.City = Clean(dto.City, "city", "City", 80) ?? "Ahmedabad";
        p.LocalityId = dto.LocalityId;
        p.Description = Clean(dto.Description, "description", "Description", 2000);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(id is null ? "Created" : "Updated", nameof(Project), p.Id, $"Project \"{p.Name}\" {(id is null ? "created" : "updated")}.", ct);
        return (await ProjectsAsync(ct)).First(x => x.Id == p.Id);
    }

    public async Task DeleteProjectAsync(int id, CancellationToken ct)
    {
        EnsureManager();
        var p = await db.Projects.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Project", id);
        Guard.Against(await db.Properties.AnyAsync(x => x.ProjectId == id, ct), "project", "Remove or move the flats of this project before deleting it.");
        p.IsDeleted = true; p.DeletedDate = DateTime.UtcNow;
        foreach (var b in await db.Buildings.Where(b => b.ProjectId == id).ToListAsync(ct)) { b.IsDeleted = true; b.DeletedDate = DateTime.UtcNow; }
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Deleted", nameof(Project), id, $"Project \"{p.Name}\" deleted.", ct);
    }

    // ───────── Buildings ─────────
    public async Task<IReadOnlyList<BuildingDto>> BuildingsAsync(int? projectId, CancellationToken ct)
    {
        var rows = await db.Buildings.AsNoTracking().Where(b => projectId == null || b.ProjectId == projectId).OrderBy(b => b.SortOrder).ThenBy(b => b.Name)
            .Select(b => new { b.Id, b.ProjectId, b.Name, b.Wings, b.TotalFloors, b.SortOrder, Units = db.Properties.Count(p => p.BuildingId == b.Id) })
            .ToListAsync(ct);
        return rows.Select(b => new BuildingDto(b.Id, b.ProjectId, b.Name, InventoryRules.SplitWings(b.Wings), b.TotalFloors, b.SortOrder, b.Units)).ToList();
    }

    public async Task<BuildingDto> SaveBuildingAsync(int? id, BuildingUpsertDto dto, CancellationToken ct)
    {
        EnsureManager();
        Guard.Against(!await db.Projects.AnyAsync(p => p.Id == dto.ProjectId, ct), "projectId", "Choose a project.");
        var name = Clean(dto.Name, "name", "Building name", 100, required: true)!;
        Guard.Against(dto.TotalFloors is < 1 or > 200, "totalFloors", "Floors must be between 1 and 200.");
        var wings = (dto.Wings ?? []).Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Guard.Against(wings.Any(w => w.Length > 20 || w.Contains(',')), "wings", "Wing names must be up to 20 characters, without commas.");
        Guard.Against(await db.Buildings.AnyAsync(b => b.ProjectId == dto.ProjectId && b.Name == name && b.Id != (id ?? 0), ct), "name", "This project already has a building with this name.");
        Building b;
        if (id is { } existing)
        {
            b = await db.Buildings.FirstOrDefaultAsync(x => x.Id == existing, ct) ?? throw new NotFoundException("Building", existing);
            Guard.Against(b.ProjectId != dto.ProjectId && await db.Properties.AnyAsync(p => p.BuildingId == existing, ct), "projectId", "A building with flats cannot move to another project.");
            var removed = InventoryRules.SplitWings(b.Wings).Except(wings, StringComparer.OrdinalIgnoreCase).ToList();
            Guard.Against(removed.Count > 0 && await db.Properties.AnyAsync(p => p.BuildingId == existing && removed.Contains(p.Wing!), ct), "wings", "A wing that has flats cannot be removed.");
        }
        else { b = new Building(); db.Buildings.Add(b); }
        b.ProjectId = dto.ProjectId; b.Name = name; b.Wings = wings.Count > 0 ? string.Join(',', wings) : null;
        b.TotalFloors = dto.TotalFloors; b.SortOrder = dto.SortOrder;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(id is null ? "Created" : "Updated", nameof(Building), b.Id, $"Building \"{b.Name}\" {(id is null ? "created" : "updated")}.", ct);
        return (await BuildingsAsync(b.ProjectId, ct)).First(x => x.Id == b.Id);
    }

    public async Task DeleteBuildingAsync(int id, CancellationToken ct)
    {
        EnsureManager();
        var b = await db.Buildings.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Building", id);
        Guard.Against(await db.Properties.AnyAsync(x => x.BuildingId == id, ct), "building", "Remove or move the flats of this building before deleting it.");
        b.IsDeleted = true; b.DeletedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Deleted", nameof(Building), id, $"Building \"{b.Name}\" deleted.", ct);
    }

    /// <summary>Bulk-creates flats from a template listing. Existing flat numbers are skipped, never overwritten.</summary>
    public async Task<GenerateUnitsResultDto> GenerateUnitsAsync(GenerateUnitsDto dto, CancellationToken ct)
    {
        EnsureManager();
        var building = await db.Buildings.AsNoTracking().FirstOrDefaultAsync(b => b.Id == dto.BuildingId, ct) ?? throw new NotFoundException("Building", dto.BuildingId);
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == building.ProjectId, ct);
        var wings = InventoryRules.SplitWings(building.Wings);
        var wing = string.IsNullOrWhiteSpace(dto.Wing) ? null : dto.Wing.Trim();
        Guard.Against(wings.Count > 0 && (wing is null || !wings.Contains(wing, StringComparer.OrdinalIgnoreCase)), "wing", "Choose one of this building's wings.");
        Guard.Against(wings.Count == 0 && wing is not null, "wing", "This building has no wings.");
        if (wing is not null) wing = wings.First(w => w.Equals(wing, StringComparison.OrdinalIgnoreCase));
        Guard.Against(dto.FromFloor < 0 || dto.ToFloor < dto.FromFloor, "toFloor", "'To floor' must be the same as or above 'From floor'.");
        Guard.Against(building.TotalFloors > 0 && dto.ToFloor > building.TotalFloors, "toFloor", $"This building has {building.TotalFloors} floors.");
        Guard.Against(dto.UnitsPerFloor is < 1 or > 50, "unitsPerFloor", "Units per floor must be between 1 and 50.");
        Guard.Against(dto.PriceIncrementPerFloor is < 0, "priceIncrementPerFloor", "The floor rise cannot be negative.");
        var count = (dto.ToFloor - dto.FromFloor + 1) * dto.UnitsPerFloor;
        Guard.Against(count > 1000, "unitsPerFloor", "Create at most 1,000 flats at a time.");
        var format = string.IsNullOrWhiteSpace(dto.NumberFormat) ? "{F}{U}" : dto.NumberFormat.Trim();
        Guard.Against(!format.Contains("{F}") || !format.Contains("{U}") || format.Length > 20, "numberFormat", "The number format must contain {F} (floor) and {U} (unit).");
        var template = await db.Properties.AsNoTracking().Include(p => p.Amenities).FirstOrDefaultAsync(p => p.Id == dto.TemplatePropertyId, ct)
            ?? throw new ValidationException("templatePropertyId", "Choose a template listing from your properties.");

        // Duplicates are judged by the flat's position, not its spelling: "C-101", "C101" and "101" in wing C are the same flat,
        // so re-running with another number format never creates a second flat for one unit.
        static string Norm(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        var wingKey = wing is null ? "" : Norm(wing);
        var existing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var n in await db.Properties.Where(p => p.BuildingId == building.Id && p.Wing == wing && p.UnitNumber != null).Select(p => p.UnitNumber!).ToListAsync(ct))
        {
            var k = Norm(n);
            existing.Add(k);
            if (wingKey.Length > 0 && k.Length > wingKey.Length && k.StartsWith(wingKey, StringComparison.Ordinal)) existing.Add(k[wingKey.Length..]);
        }
        var plan = new List<(int Floor, int Unit, string Number)>();
        for (var f = dto.FromFloor; f <= dto.ToFloor; f++)
            for (var u = 1; u <= dto.UnitsPerFloor; u++)
                plan.Add((f, u, InventoryRules.UnitNumber(format, wing, f, u)));
        Guard.Against(plan.Select(x => x.Number).Distinct(StringComparer.OrdinalIgnoreCase).Count() != plan.Count, "numberFormat", "The number format gives duplicate flat numbers.");
        Guard.Against(plan.Any(x => x.Number.Length > 20), "numberFormat", "Flat numbers must be at most 20 characters.");
        var toCreate = plan.Where(x => !existing.Contains(Norm(x.Number)) && !existing.Contains(Norm(InventoryRules.UnitNumber("{F}{U}", wing, x.Floor, x.Unit)))).ToList();
        if (toCreate.Count > 0) await limits.EnsureCanAddAsync(SubscriptionLimits.Properties, ct, toCreate.Count);

        var created = new List<Property>();
        foreach (var (floor, _, number) in toCreate)
        {
            // The number format may already carry the wing ("A-101" / "A101"); never repeat it ("A-A-101").
            var label = wing is null ? $"{building.Name}-{number}"
                : number.StartsWith(wing, StringComparison.OrdinalIgnoreCase) ? $"{building.Name} {number}" : $"{building.Name} {wing}-{number}";
            var p = new Property
            {
                PropertyCode = $"TMP{Guid.NewGuid():N}"[..12], Slug = $"tmp-{Guid.NewGuid():N}",
                Title = Truncate($"{project.Name} {label}{(template.Bhk is { } bhk ? $" · {bhk} BHK" : "")}", 150),
                PropertyType = template.PropertyType, Purpose = template.Purpose,
                Price = template.Price + (dto.PriceIncrementPerFloor ?? 0) * Math.Max(0, floor - dto.FromFloor),
                MaintenanceCharges = template.MaintenanceCharges, PriceNegotiable = template.PriceNegotiable,
                AreaSqFt = template.AreaSqFt, AreaValue = template.AreaValue, AreaUnit = template.AreaUnit, CarpetAreaSqFt = template.CarpetAreaSqFt,
                SuperBuiltUpAreaSqFt = template.SuperBuiltUpAreaSqFt, Bhk = template.Bhk, Bathrooms = template.Bathrooms, Balconies = template.Balconies,
                Floor = floor, TotalFloors = building.TotalFloors > 0 ? building.TotalFloors : template.TotalFloors, Parking = template.Parking,
                Furnishing = template.Furnishing, Possession = template.Possession, PossessionDate = template.PossessionDate, YearBuilt = template.YearBuilt,
                Facing = template.Facing, IsProject = true, ProjectName = project.Name, DeveloperName = template.DeveloperName,
                ReraNumber = project.ReraNumber ?? template.ReraNumber, LocalityId = project.LocalityId ?? template.LocalityId,
                Address = project.Address ?? template.Address, City = project.City, State = template.State, Pincode = template.Pincode,
                Latitude = template.Latitude, Longitude = template.Longitude, Description = template.Description, AgentId = template.AgentId,
                AdditionalCharges = template.AdditionalCharges, DiscountAmount = template.DiscountAmount,
                ProjectId = project.Id, BuildingId = building.Id, Wing = wing, UnitNumber = number,
                Status = PropertyStatus.Draft
            };
            foreach (var a in template.Amenities) p.Amenities.Add(new PropertyAmenity { AmenityId = a.AmenityId });
            created.Add(p);
            db.Properties.Add(p);
        }
        await db.SaveChangesAsync(ct);
        foreach (var p in created)
        {
            p.PropertyCode = $"PP-{1000 + p.Id}";
            p.Slug = $"{SlugHelper.Slugify(p.Title)}-{p.PropertyCode.ToLowerInvariant()}";
            db.UnitStatusHistory.Add(new UnitStatusChange { PropertyId = p.Id, Action = "Created", ToStatus = UnitStatuses.Available, ChangedByUserId = user.UserId });
        }
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Created", nameof(Building), building.Id,
            $"{created.Count} flats created in {building.Name}{(wing is null ? "" : $" wing {wing}")} (floors {dto.FromFloor}–{dto.ToFloor}).", ct);
        return new GenerateUnitsResultDto(created.Count, plan.Count - toCreate.Count, created.Select(c => c.UnitNumber!).ToList());
    }

    // ───────── Grid ─────────
    public async Task<InventoryFiltersDto> FiltersAsync(int? projectId, int? buildingId, CancellationToken ct)
    {
        var projects = await ProjectsAsync(ct);
        var buildings = projectId is null ? [] : await BuildingsAsync(projectId, ct);
        var units = db.Properties.AsNoTracking().Where(p => p.ProjectId != null && (projectId == null || p.ProjectId == projectId) && (buildingId == null || p.BuildingId == buildingId));
        var wings = buildingId is { } bId ? InventoryRules.SplitWings(await db.Buildings.Where(b => b.Id == bId).Select(b => b.Wings).FirstOrDefaultAsync(ct)) : [];
        var floors = await units.Where(p => p.Floor != null).Select(p => p.Floor!.Value).Distinct().OrderByDescending(f => f).ToListAsync(ct);
        var bhks = await units.Where(p => p.Bhk != null).Select(p => p.Bhk!.Value).Distinct().OrderBy(b => b).ToListAsync(ct);
        var types = await units.Select(p => p.PropertyType).Distinct().ToListAsync(ct);
        return new InventoryFiltersDto(projects, buildings, wings, floors, bhks, types.OrderBy(t => t).ToList());
    }

    public async Task<InventoryResultDto> GridAsync(InventoryQuery q, CancellationToken ct)
    {
        await bookings.ExpireReservationsAsync(ct);
        var fin = InventoryAccess.CanSeeFinancials(user);
        var units = db.Properties.AsNoTracking().Where(p => p.ProjectId != null);
        if (q.ProjectId is { } pid) units = units.Where(p => p.ProjectId == pid);
        if (q.BuildingId is { } bid) units = units.Where(p => p.BuildingId == bid);
        if (!string.IsNullOrWhiteSpace(q.Wing)) units = units.Where(p => p.Wing == q.Wing);
        if (q.Floor is { } fl) units = units.Where(p => p.Floor == fl);
        if (q.PropertyType is { } pt) units = units.Where(p => p.PropertyType == pt);
        if (q.Bhk is { } bhk) units = units.Where(p => bhk >= 5 ? p.Bhk >= 5 : p.Bhk == bhk);
        if (q.MinPrice is { } min) units = units.Where(p => p.Price >= min);
        if (q.MaxPrice is { } max) units = units.Where(p => p.Price <= max);

        var rows = await units
            .Select(p => new
            {
                p.Id, p.PropertyCode, p.Title, p.ProjectId, ProjectName = p.Project != null ? p.Project.Name : null, p.BuildingId,
                BuildingName = p.Building != null ? p.Building.Name : null, BuildingSort = p.Building != null ? p.Building.SortOrder : 0,
                p.Wing, p.Floor, p.UnitNumber, p.PropertyType, p.Bhk, p.CarpetAreaSqFt, p.AreaSqFt, p.Price, p.AdditionalCharges, p.DiscountAmount,
                p.Status, p.IsBlocked,
                Booking = db.Bookings.Where(b => b.PropertyId == p.Id && BookingStatuses.Active.Contains(b.Status))
                    .Select(b => new { b.Id, b.BookingNumber, b.Status, b.FinalPrice, CustomerName = b.Customer!.FullName,
                        Paid = b.Payments.Where(x => x.Status == CustomerPaymentStatuses.Received).Sum(x => (decimal?)x.Amount) ?? 0 })
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var all = rows.Select(r =>
        {
            var status = InventoryRules.UnitStatus(r.Status, r.IsBlocked, r.Booking?.Status);
            return new
            {
                Dto = new InventoryUnitDto
                {
                    Id = r.Id, PropertyCode = r.PropertyCode, Title = r.Title, ProjectId = r.ProjectId, ProjectName = r.ProjectName, BuildingId = r.BuildingId,
                    BuildingName = r.BuildingName, Wing = r.Wing, Floor = r.Floor, UnitNumber = r.UnitNumber ?? r.PropertyCode, PropertyType = r.PropertyType,
                    Bhk = r.Bhk, CarpetAreaSqFt = r.CarpetAreaSqFt, AreaSqFt = r.AreaSqFt, Price = r.Price,
                    FinalPrice = r.Booking?.FinalPrice ?? InventoryRules.ListFinalPrice(r.Price, r.AdditionalCharges, r.DiscountAmount),
                    Status = status, BookingId = fin ? r.Booking?.Id : null, BookingNumber = fin ? r.Booking?.BookingNumber : null,
                    CustomerName = fin ? r.Booking?.CustomerName : null
                },
                r.BuildingSort,
                Outstanding = r.Booking is { Status: BookingStatuses.Booked or BookingStatuses.Reserved } b ? Math.Max(0, b.FinalPrice - b.Paid) : 0m
            };
        }).ToList();

        var summary = new InventorySummaryDto
        {
            Total = all.Count,
            Available = all.Count(x => x.Dto.Status == UnitStatuses.Available),
            Reserved = all.Count(x => x.Dto.Status == UnitStatuses.Reserved),
            Booked = all.Count(x => x.Dto.Status == UnitStatuses.BookingInProgress),
            Sold = all.Count(x => x.Dto.Status == UnitStatuses.Sold),
            Blocked = all.Count(x => x.Dto.Status == UnitStatuses.Blocked),
            TotalValue = fin ? all.Sum(x => x.Dto.FinalPrice) : null,
            SoldValue = fin ? all.Where(x => x.Dto.Status == UnitStatuses.Sold).Sum(x => x.Dto.FinalPrice) : null,
            AvailableValue = fin ? all.Where(x => x.Dto.Status == UnitStatuses.Available).Sum(x => x.Dto.FinalPrice) : null,
            OutstandingBookingPayments = fin ? all.Sum(x => x.Outstanding) : null
        };
        var list = all.Where(x => string.IsNullOrWhiteSpace(q.Status) || x.Dto.Status == q.Status)
            .OrderBy(x => x.Dto.ProjectName).ThenBy(x => x.BuildingSort).ThenBy(x => x.Dto.BuildingName).ThenBy(x => x.Dto.Wing)
            .ThenByDescending(x => x.Dto.Floor).ThenBy(x => x.Dto.UnitNumber.Length).ThenBy(x => x.Dto.UnitNumber)
            .Select(x => x.Dto).ToList();
        return new InventoryResultDto(summary, list, fin, InventoryAccess.CanBook(user), InventoryAccess.CanManage(user));
    }

    public async Task<UnitDetailDto> UnitAsync(int propertyId, CancellationToken ct)
    {
        await bookings.ExpireReservationsAsync(ct);
        var grid = await GridAsync(new InventoryQuery(), ct);
        var unit = grid.Units.FirstOrDefault(u => u.Id == propertyId);
        var p = await db.Properties.AsNoTracking().FirstOrDefaultAsync(x => x.Id == propertyId && x.ProjectId != null, ct) ?? throw new NotFoundException("Flat", propertyId);
        if (unit is null) throw new NotFoundException("Flat", propertyId);
        var media = await db.PropertyMedia.AsNoTracking().Where(m => m.PropertyId == propertyId).OrderByDescending(m => m.IsCover).ThenBy(m => m.SortOrder)
            .Select(m => new { m.MediaType, m.Url }).ToListAsync(ct);
        var fin = InventoryAccess.CanSeeFinancials(user);
        var activeId = await db.Bookings.Where(b => b.PropertyId == propertyId && BookingStatuses.Active.Contains(b.Status)).Select(b => (int?)b.Id).FirstOrDefaultAsync(ct);
        var booking = fin && activeId is { } id ? await bookings.GetAsync(id, ct) : null;
        var history = await db.UnitStatusHistory.AsNoTracking().Where(h => h.PropertyId == propertyId).OrderByDescending(h => h.CreatedDate).Take(50)
            .Select(h => new UnitHistoryDto(h.CreatedDate, h.Action, h.FromStatus, h.ToStatus, fin ? h.Reason : null, h.ChangedBy != null ? h.ChangedBy.FullName : null,
                fin && h.BookingId != null ? db.Bookings.Where(b => b.Id == h.BookingId).Select(b => b.BookingNumber).FirstOrDefault() : null))
            .ToListAsync(ct);
        return new UnitDetailDto
        {
            Unit = unit, Facing = p.Facing, Parking = p.Parking, SuperBuiltUpAreaSqFt = p.SuperBuiltUpAreaSqFt,
            AdditionalCharges = p.AdditionalCharges ?? 0, DiscountAmount = p.DiscountAmount ?? 0, Remarks = p.InventoryRemarks,
            BlockReason = p.IsBlocked ? p.BlockReason : null, Slug = p.Status is PropertyStatus.Available or PropertyStatus.UnderOffer ? p.Slug : null,
            Photos = media.Where(m => m.MediaType == MediaType.Image).Select(m => m.Url).Take(12).ToList(),
            FloorPlans = media.Where(m => m.MediaType == MediaType.FloorPlan).Select(m => m.Url).ToList(),
            Booking = booking, History = history, CanSeeFinancials = fin, CanBook = InventoryAccess.CanBook(user), CanManage = InventoryAccess.CanManage(user),
            CanRelease = booking?.CanRelease ?? false
        };
    }

    public async Task<UnitDetailDto> SetBlockedAsync(int propertyId, BlockUnitDto dto, CancellationToken ct)
    {
        EnsureManager();
        var p = await db.Properties.FirstOrDefaultAsync(x => x.Id == propertyId && x.ProjectId != null, ct) ?? throw new NotFoundException("Flat", propertyId);
        var active = await db.Bookings.Where(b => b.PropertyId == propertyId && BookingStatuses.Active.Contains(b.Status)).Select(b => b.Status).FirstOrDefaultAsync(ct);
        var before = InventoryRules.UnitStatus(p.Status, p.IsBlocked, active);
        if (dto.Blocked)
        {
            Guard.Against(active is not null, "blocked", "This flat has an active reservation or booking. Cancel it before blocking the flat.");
            Guard.Against(string.IsNullOrWhiteSpace(dto.Reason), "reason", "Give a reason for blocking the flat.");
        }
        p.IsBlocked = dto.Blocked;
        p.BlockReason = dto.Blocked ? Clean(dto.Reason, "reason", "Reason", 300) : null;
        var after = InventoryRules.UnitStatus(p.Status, p.IsBlocked, active);
        db.UnitStatusHistory.Add(new UnitStatusChange { PropertyId = p.Id, Action = dto.Blocked ? "Blocked" : "Unblocked", FromStatus = before, ToStatus = after,
            Reason = dto.Blocked ? p.BlockReason : Clean(dto.Reason, "reason", "Reason", 300), ChangedByUserId = user.UserId });
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(dto.Blocked ? "Blocked" : "Unblocked", nameof(Property), p.Id, $"Flat {p.UnitNumber} ({p.PropertyCode}) {(dto.Blocked ? "blocked" : "unblocked")}.", ct);
        return await UnitAsync(propertyId, ct);
    }

    private void EnsureManager() { if (!InventoryAccess.CanManage(user)) throw new ForbiddenException(); }

    internal static string? Clean(string? value, string field, string label, int max, bool required = false)
    {
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v)) { Guard.Against(required, field, $"{label} is required."); return null; }
        Guard.Against(v.Length > max, field, $"{label} must be at most {max} characters.");
        return v;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
