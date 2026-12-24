using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

public class CustomerService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit)
{
    private IQueryable<Customer> Scoped()
    {
        var q = db.Customers.AsQueryable();
        if (currentUser.IsAgent)
        {
            var agentId = currentUser.AgentId;
            q = q.Where(c => c.AssignedAgentId == agentId || c.Leads.Any(l => l.AssignedAgentId == agentId));
        }
        return q;
    }

    public async Task<PagedResult<CustomerListItemDto>> ListAsync(CustomerQuery query, CancellationToken ct)
    {
        var q = Scoped().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var t = $"%{query.Q.Trim()}%";
            // Customer ID search: "CUS-00012", "cus12" or "12".
            var digits = System.Text.RegularExpressions.Regex.Match(query.Q.Trim(), @"^(?:cus-?)?0*(\d{1,9})$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var idTerm = digits.Success && int.TryParse(digits.Groups[1].Value, out var parsedId) ? parsedId : -1;
            q = q.Where(c => EF.Functions.Like(c.FullName, t) || EF.Functions.Like(c.Phone, t) ||
                             (c.AlternatePhone != null && EF.Functions.Like(c.AlternatePhone, t)) ||
                             (c.Email != null && EF.Functions.Like(c.Email, t)) ||
                             (c.Requirement != null && EF.Functions.Like(c.Requirement, t)) ||
                             (c.City != null && EF.Functions.Like(c.City, t)) ||
                             (c.PreferredLocation != null && EF.Functions.Like(c.PreferredLocation, t)) ||
                             c.Id == idTerm ||
                             db.Bookings.Any(b => b.CustomerId == c.Id && (EF.Functions.Like(b.BookingNumber, t) ||
                                 (b.Property!.UnitNumber != null && EF.Functions.Like(b.Property.UnitNumber, t)) || EF.Functions.Like(b.Property!.PropertyCode, t))));
        }
        if (query.CustomerType.HasValue) q = q.Where(c => c.CustomerType == query.CustomerType);
        if (query.Source.HasValue) q = q.Where(c => c.Source == query.Source);
        if (!string.IsNullOrWhiteSpace(query.City)) q = q.Where(c => c.City == query.City);
        if (query.AgentId.HasValue) q = q.Where(c => c.AssignedAgentId == query.AgentId);
        var total = await q.CountAsync(ct);
        q = (query.Sort ?? "-lastActivityDate") switch
        {
            "name" or "fullName" => q.OrderBy(c => c.FullName),
            "-fullName" => q.OrderByDescending(c => c.FullName),
            "activity" or "-lastActivityDate" => q.OrderByDescending(c => c.LastActivityDate ?? c.CreatedDate).ThenByDescending(c => c.Id),
            "lastActivityDate" => q.OrderBy(c => c.LastActivityDate ?? c.CreatedDate).ThenBy(c => c.Id),
            "enquiries" or "-enquiryCount" => q.OrderByDescending(c => c.Leads.Count(l => !l.IsDeleted)).ThenBy(c => c.FullName),
            "enquiryCount" => q.OrderBy(c => c.Leads.Count(l => !l.IsDeleted)).ThenBy(c => c.FullName),
            _ => q.OrderByDescending(c => c.CreatedDate).ThenByDescending(c => c.Id)
        };
        var rows = await q.Skip(query.Skip).Take(query.PageSize).Select(Projections.CustomerItem).ToListAsync(ct);
        var items = rows.Select(r => r with { PreferredPropertyTypes = ParseTypes(r.PreferredTypesRaw) }).ToList();
        return PagedResult<CustomerListItemDto>.Create(items, total, query.Page, query.PageSize);
    }

    public async Task<CustomerDetailDto> GetAsync(int id, CancellationToken ct)
    {
        var c = await Scoped().AsNoTracking().Include(x => x.AssignedAgent).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Customer", id);
        return ToDetail(c);
    }

    public async Task<CustomerProfileDto> GetProfileAsync(int id, CancellationToken ct)
    {
        var detail = await GetAsync(id, ct);
        var now = DateTime.UtcNow;
        var leads = await db.Leads.AsNoTracking().Where(l => l.CustomerId == id).OrderByDescending(l => l.CreatedDate)
            .Select(Projections.LeadItem).ToListAsync(ct);
        var visits = await db.SiteVisits.AsNoTracking().Where(v => v.CustomerId == id).OrderByDescending(v => v.VisitDate)
            .Select(Projections.SiteVisit).ToListAsync(ct);
        var followUps = await db.FollowUps.AsNoTracking().Where(f => f.CustomerId == id).OrderByDescending(f => f.DueDate)
            .Select(Projections.FollowUp(now)).ToListAsync(ct);
        var propertyIds = leads.Where(l => l.PropertyId.HasValue).Select(l => l.PropertyId!.Value)
            .Concat(visits.Select(v => v.PropertyId)).Distinct().ToList();
        var interested = await db.Properties.AsNoTracking().Where(p => propertyIds.Contains(p.Id))
            .Select(Projections.PropertyCard).ToListAsync(ct);
        var leadIds = leads.Select(l => l.Id).ToList();
        var activities = await db.LeadActivities.AsNoTracking().Where(a => leadIds.Contains(a.LeadId))
            .OrderByDescending(a => a.CreatedDate).Take(60)
            .Select(a => new { a.CreatedDate, a.ActivityType, a.Description, By = a.CreatedBy != null ? a.CreatedBy.FullName : null, Code = a.Lead != null ? a.Lead.LeadCode : "" })
            .ToListAsync(ct);

        var timeline = activities.Select(a => new CustomerActivityDto(a.CreatedDate, a.ActivityType.ToString(), $"{a.Code} · {Humanize(a.ActivityType)}", a.Description, a.By))
            .Concat(visits.Select(v => new CustomerActivityDto(v.VisitDate, "SiteVisit", $"Site visit · {v.Status}", v.PropertyTitle, v.AgentName)))
            .Concat(followUps.Where(f => f.Status == FollowUpStatus.Completed && f.CompletedDate.HasValue)
                .Select(f => new CustomerActivityDto(f.CompletedDate!.Value, "FollowUp", $"{f.FollowUpType} follow-up completed", f.Outcome, f.AssignedAgentName)))
            .OrderByDescending(a => a.Date).Take(80).ToList();

        return new CustomerProfileDto
        {
            Customer = detail, InterestedProperties = interested, Enquiries = leads,
            SiteVisits = visits, FollowUps = followUps, Activity = timeline
        };
    }

    public async Task<CustomerDetailDto> CreateAsync(CustomerUpsertDto dto, CancellationToken ct)
    {
        if (await PhoneTakenAsync(db, dto.Phone, null, ct))
            throw new ValidationException("phone", "Another customer already uses this phone number.");
        await ValidateAgentAsync(dto.AssignedAgentId, ct);
        var c = new Customer { LastActivityDate = DateTime.UtcNow };
        Apply(c, dto);
        if (currentUser.IsAgent) c.AssignedAgentId = currentUser.AgentId;
        db.Customers.Add(c);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Created", nameof(Customer), c.Id, $"Customer {c.FullName} added.", ct);
        return await GetAsync(c.Id, ct);
    }

    public async Task<CustomerDetailDto> UpdateAsync(int id, CustomerUpsertDto dto, CancellationToken ct)
    {
        var c = await Scoped().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Customer", id);
        if (await PhoneTakenAsync(db, dto.Phone, id, ct))
            throw new ValidationException("phone", "Another customer already uses this phone number.");
        await ValidateAgentAsync(dto.AssignedAgentId, ct);
        var previousAgent = c.AssignedAgentId;
        Apply(c, dto);
        if (currentUser.IsAgent) c.AssignedAgentId = previousAgent;
        c.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Updated", nameof(Customer), id, $"Customer {c.FullName} updated.", ct);
        return await GetAsync(id, ct);
    }

    public async Task ArchiveAsync(int id, CancellationToken ct)
    {
        if (!currentUser.IsAdmin) throw new ForbiddenException("Only administrators can delete customers.");
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Customer", id);
        if (await db.Leads.AnyAsync(l => l.CustomerId == id && l.Status != LeadStatus.Converted && l.Status != LeadStatus.Lost, ct))
            throw new ConflictException("This customer has active leads. Close or mark them lost first.");
        // Money and flats hang on this record: it must stay reachable for receipts, balances and the sale history.
        var booking = await db.Bookings.Where(b => b.CustomerId == id && (BookingStatuses.Active.Contains(b.Status) || b.Payments.Any(p => p.Status == CustomerPaymentStatuses.Received)))
            .Select(b => b.BookingNumber).FirstOrDefaultAsync(ct);
        if (booking is not null) throw new ConflictException($"This customer has a booking or payment on record ({booking}) and cannot be deleted.");
        c.IsDeleted = true;
        c.DeletedDate = DateTime.UtcNow;
        // Nothing should stay scheduled for a removed customer.
        foreach (var f in await db.FollowUps.Where(f => f.CustomerId == id && f.Status == FollowUpStatus.Pending).ToListAsync(ct)) f.Status = FollowUpStatus.Cancelled;
        foreach (var v in await db.SiteVisits.Where(v => v.CustomerId == id && (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed)).ToListAsync(ct))
            v.Status = SiteVisitStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Deleted", nameof(Customer), id, $"Customer {c.FullName} deleted.", ct);
    }

    public async Task<IReadOnlyList<PickerItemDto>> PickerAsync(string? q, CancellationToken ct)
    {
        var query = Scoped().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = $"%{q.Trim()}%";
            query = query.Where(c => EF.Functions.Like(c.FullName, t) || EF.Functions.Like(c.Phone, t));
        }
        return await query.OrderBy(c => c.FullName).Take(50).Select(c => new PickerItemDto(c.Id, c.FullName, c.Phone)).ToListAsync(ct);
    }

    private async Task ValidateAgentAsync(int? agentId, CancellationToken ct)
    {
        if (agentId.HasValue)
            Guard.Against(!await db.Agents.AnyAsync(a => a.Id == agentId && a.IsActive, ct), "assignedAgentId", "Select an active agent.");
    }

    private static void Apply(Customer c, CustomerUpsertDto d)
    {
        c.FullName = d.FullName.Trim();
        c.Phone = d.Phone.Trim();
        c.AlternatePhone = d.AlternatePhone?.Trim();
        c.Email = d.Email?.Trim();
        c.CustomerType = d.CustomerType;
        c.City = d.City?.Trim();
        c.Requirement = d.Requirement?.Trim();
        c.BudgetMin = d.BudgetMin;
        c.BudgetMax = d.BudgetMax;
        c.PreferredLocation = string.Join(", ", (d.PreferredLocation ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) is { Length: > 0 } locs ? locs : null;
        var types = (d.PreferredPropertyTypes ?? (d.PreferredPropertyType.HasValue ? [d.PreferredPropertyType.Value] : [])).Distinct().ToList();
        c.PreferredPropertyTypes = types.Count > 0 ? string.Join(",", types) : null;
        c.PreferredBhk = d.PreferredBhk;
        c.Source = d.Source;
        c.Notes = d.Notes?.Trim();
        c.AssignedAgentId = d.AssignedAgentId;
    }

    private static CustomerDetailDto ToDetail(Customer c) => new()
    {
        Id = c.Id, FullName = c.FullName, Phone = c.Phone, AlternatePhone = c.AlternatePhone, Email = c.Email,
        CustomerType = c.CustomerType, City = c.City, Requirement = c.Requirement, BudgetMin = c.BudgetMin, BudgetMax = c.BudgetMax,
        PreferredLocation = c.PreferredLocation, PreferredPropertyTypes = c.PreferredTypeList(),
        PreferredPropertyType = c.PreferredTypeList().Cast<PropertyType?>().FirstOrDefault(), PreferredBhk = c.PreferredBhk,
        Source = c.Source, Notes = c.Notes, AssignedAgentId = c.AssignedAgentId, AssignedAgentName = c.AssignedAgent?.FullName,
        CreatedDate = c.CreatedDate, LastActivityDate = c.LastActivityDate
    };

    private static string Humanize(LeadActivityType t) => t switch
    {
        LeadActivityType.StatusChanged => "Status changed",
        LeadActivityType.PriorityChanged => "Priority changed",
        LeadActivityType.SiteVisit => "Site visit",
        LeadActivityType.FollowUp => "Follow-up",
        _ => t.ToString()
    };

    public static IReadOnlyList<PropertyType> ParseTypes(string? csv) => new Customer { PreferredPropertyTypes = csv }.PreferredTypeList();

    /// <summary>Phone numbers are compared on their last 10 digits so "+91 98765 43210" and "9876543210" match.</summary>
    public static string NormalizePhone(string phone) { var d = new string(phone.Where(char.IsDigit).ToArray()); return d.Length > 10 ? d[^10..] : d; }

    public static async Task<bool> PhoneTakenAsync(IAppDbContext db, string phone, int? exceptId, CancellationToken ct)
    {
        var norm = NormalizePhone(phone);
        if (norm.Length < 4) return false;
        var tail = $"%{norm[^4..]}";
        var candidates = await db.Customers.AsNoTracking().Where(c => c.Id != exceptId && EF.Functions.Like(c.Phone, tail)).Select(c => c.Phone).ToListAsync(ct);
        return candidates.Any(p => NormalizePhone(p) == norm);
    }

    public static async Task<Customer?> FindByPhoneAsync(IAppDbContext db, string phone, CancellationToken ct)
    {
        var norm = NormalizePhone(phone);
        if (norm.Length < 4) return null;
        var tail = $"%{norm[^4..]}";
        var candidates = await db.Customers.Where(c => EF.Functions.Like(c.Phone, tail)).ToListAsync(ct);
        return candidates.FirstOrDefault(c => NormalizePhone(c.Phone) == norm);
    }
}
