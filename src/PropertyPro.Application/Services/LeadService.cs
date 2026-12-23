using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

public class LeadService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit, IExclusiveLock exclusive)
{
    /// <summary>Allowed forward moves in the pipeline. Converted/Lost are terminal (re-open goes back to Contacted).</summary>
    private static readonly LeadStatus[] Pipeline =
        [LeadStatus.New, LeadStatus.Contacted, LeadStatus.Interested, LeadStatus.SiteVisit, LeadStatus.Negotiation, LeadStatus.Converted];

    internal IQueryable<Lead> Scoped()
    {
        var q = db.Leads.AsQueryable();
        if (currentUser.IsAgent) q = q.Where(l => l.AssignedAgentId == currentUser.AgentId);
        return q;
    }

    public async Task<PagedResult<LeadListItemDto>> ListAsync(LeadQuery query, CancellationToken ct)
    {
        var q = Filter(Scoped().AsNoTracking(), query);
        var total = await q.CountAsync(ct);
        var items = await Sort(q, query.Sort).Skip(query.Skip).Take(query.PageSize).Select(Projections.LeadItem).ToListAsync(ct);
        return PagedResult<LeadListItemDto>.Create(items, total, query.Page, query.PageSize);
    }

    /// <summary>Every matching lead (Kanban board) — capped at 500.</summary>
    public async Task<IReadOnlyList<LeadListItemDto>> BoardAsync(LeadQuery query, CancellationToken ct)
    {
        query.Status = null;
        return await Filter(Scoped().AsNoTracking(), query).OrderByDescending(l => l.CreatedDate).Take(500).Select(Projections.LeadItem).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<LeadActivityDto>> ActivitiesAsync(int id, LeadActivityType? type, CancellationToken ct)
    {
        if (!await Scoped().AnyAsync(l => l.Id == id, ct)) throw new NotFoundException("Lead", id);
        var q = db.LeadActivities.AsNoTracking().Where(a => a.LeadId == id);
        if (type.HasValue) q = q.Where(a => a.ActivityType == type);
        return await q.OrderByDescending(a => a.CreatedDate)
            .Select(a => new LeadActivityDto(a.Id, a.ActivityType, a.Description, a.CreatedBy != null ? a.CreatedBy.FullName : null, a.CreatedDate))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<PipelineStageDto>> GetPipelineAsync(LeadQuery query, CancellationToken ct)
    {
        query.Status = null;
        var rows = await Filter(Scoped().AsNoTracking(), query)
            .GroupBy(l => l.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), Value = g.Sum(l => l.BudgetMax ?? l.BudgetMin ?? 0) })
            .ToListAsync(ct);
        return Enum.GetValues<LeadStatus>()
            .Select(s => rows.FirstOrDefault(r => r.Status == s) is { } r ? new PipelineStageDto(s, r.Count, r.Value) : new PipelineStageDto(s, 0, 0))
            .ToList();
    }

    public async Task<LeadDetailDto> GetAsync(int id, CancellationToken ct)
    {
        var lead = await Scoped().AsNoTracking().Where(l => l.Id == id).Select(Projections.LeadItem).FirstOrDefaultAsync(ct)
                   ?? throw new NotFoundException("Lead", id);
        var entity = await db.Leads.AsNoTracking().FirstAsync(l => l.Id == id, ct);
        var now = DateTime.UtcNow;
        var activities = await db.LeadActivities.AsNoTracking().Where(a => a.LeadId == id)
            .OrderByDescending(a => a.CreatedDate)
            .Select(a => new LeadActivityDto(a.Id, a.ActivityType, a.Description, a.CreatedBy != null ? a.CreatedBy.FullName : null, a.CreatedDate))
            .ToListAsync(ct);
        var followUps = await db.FollowUps.AsNoTracking().Where(f => f.LeadId == id).OrderByDescending(f => f.DueDate)
            .Select(Projections.FollowUp(now)).ToListAsync(ct);
        var visits = await db.SiteVisits.AsNoTracking().Where(v => v.LeadId == id).OrderByDescending(v => v.VisitDate)
            .Select(Projections.SiteVisit).ToListAsync(ct);
        var deal = await db.Deals.AsNoTracking().Include(d => d.Property).Include(d => d.Customer).Include(d => d.Agent)
            .FirstOrDefaultAsync(d => d.LeadId == id, ct);
        return new LeadDetailDto
        {
            Lead = lead, LostReason = entity.LostReason, ConvertedDate = entity.ConvertedDate,
            Activities = activities, FollowUps = followUps, SiteVisits = visits,
            Deal = deal is null ? null : Projections.ToDto(deal)
        };
    }

    public async Task<LeadDetailDto> CreateAsync(LeadUpsertDto dto, CancellationToken ct)
    {
        var customerId = await ResolveCustomerAsync(dto, ct);
        await ValidateRefsAsync(dto, ct);
        var lead = new Lead { CustomerId = customerId, CreatedByUserId = currentUser.UserId };
        Apply(lead, dto);
        if (currentUser.IsAgent) lead.AssignedAgentId = currentUser.AgentId;
        lead.StatusChangedDate = DateTime.UtcNow;
        lead.LeadCode = $"TMP-{Guid.NewGuid():N}"[..20];
        db.Leads.Add(lead);
        await db.SaveChangesAsync(ct);
        lead.LeadCode = $"LD-{lead.Id:00000}";
        AddActivity(lead.Id, LeadActivityType.Created, $"Lead created ({lead.Source.Label()}).");
        if (dto.NextFollowUpDate.HasValue) AddFollowUp(lead, dto.NextFollowUpDate.Value, FollowUpType.Call, "First follow-up");
        await TouchCustomerAsync(customerId, ct);
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [lead.Id], ct);
        await audit.LogAsync("Created", nameof(Lead), lead.Id, await DescribeAsync(lead, "Lead created.", ct), ct);
        return await GetAsync(lead.Id, ct);
    }

    public async Task<LeadDetailDto> UpdateAsync(int id, LeadUpsertDto dto, CancellationToken ct)
    {
        var lead = await Scoped().FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Lead", id);
        await ValidateRefsAsync(dto, ct);
        var oldStatus = lead.Status;
        var oldAgent = lead.AssignedAgentId;
        var oldNext = lead.NextFollowUpDate;
        if (dto.CustomerId.HasValue && dto.CustomerId != lead.CustomerId)
        {
            Guard.Against(!await db.Customers.AnyAsync(c => c.Id == dto.CustomerId, ct), nameof(dto.CustomerId), "Customer not found.");
            lead.CustomerId = dto.CustomerId.Value;
        }
        Guard.Against(dto.Status == LeadStatus.Converted && oldStatus != LeadStatus.Converted, nameof(dto.Status), "Use the Convert action to close a lead as converted.");
        Guard.Against(dto.Status == LeadStatus.Lost && oldStatus != LeadStatus.Lost, nameof(dto.Status), "Use Mark lost so the reason is recorded.");
        if (oldStatus == LeadStatus.Lost && dto.Status != LeadStatus.Lost) lead.LostReason = null;
        Apply(lead, dto);
        if (currentUser.IsAgent) lead.AssignedAgentId = oldAgent;
        lead.ModifiedDate = DateTime.UtcNow;
        if (oldStatus != lead.Status)
        {
            lead.StatusChangedDate = DateTime.UtcNow;
            AddActivity(id, LeadActivityType.StatusChanged, $"Status changed from {oldStatus.Label()} to {lead.Status.Label()}.");
        }
        if (oldAgent != lead.AssignedAgentId) AddActivity(id, LeadActivityType.Assigned, await AgentLabelAsync(lead.AssignedAgentId, ct));
        AddActivity(id, LeadActivityType.Note, "Lead details updated.");
        if (dto.NextFollowUpDate.HasValue && dto.NextFollowUpDate != oldNext &&
            !await db.FollowUps.AnyAsync(f => f.LeadId == id && f.Status == FollowUpStatus.Pending && f.DueDate == dto.NextFollowUpDate, ct))
            AddFollowUp(lead, dto.NextFollowUpDate.Value, FollowUpType.Call, "Follow-up from lead update");
        await TouchCustomerAsync(lead.CustomerId, ct);
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [id], ct);
        await audit.LogAsync("Updated", nameof(Lead), id, await DescribeAsync(lead, oldStatus != lead.Status ? $"Status changed from {oldStatus.Label()} to {lead.Status.Label()}." : "Lead details updated.", ct), ct);
        return await GetAsync(id, ct);
    }

    public async Task ChangeStatusAsync(int id, LeadStatusChangeDto dto, CancellationToken ct)
    {
        var lead = await Scoped().FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Lead", id);
        Guard.Against(dto.Status == LeadStatus.Converted, nameof(dto.Status), "Use the Convert action to close a lead as converted.");
        Guard.Against(dto.Status == LeadStatus.Lost, nameof(dto.Status), "Use the Mark Lost action and provide a reason.");
        Guard.Against(lead.Status is LeadStatus.Converted or LeadStatus.Lost, nameof(dto.Status), "This lead is closed. Reopen it by editing the lead.");
        if (lead.Status == dto.Status) return;
        var old = lead.Status;
        lead.Status = dto.Status;
        lead.StatusChangedDate = DateTime.UtcNow;
        lead.ModifiedDate = DateTime.UtcNow;
        if (old == LeadStatus.Lost) lead.LostReason = null;
        var text = $"Status changed from {old.Label()} to {dto.Status.Label()}." + (string.IsNullOrWhiteSpace(dto.Note) ? "" : $" {dto.Note}");
        AddActivity(id, LeadActivityType.StatusChanged, text);
        await TouchCustomerAsync(lead.CustomerId, ct);
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [id], ct);
        await audit.LogAsync("StatusChanged", nameof(Lead), id, await DescribeAsync(lead, text, ct), ct);
    }

    public async Task SetPriorityAsync(int id, LeadPriority priority, CancellationToken ct)
    {
        var lead = await Scoped().FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Lead", id);
        if (lead.Priority == priority) return;
        var text = $"Priority changed from {lead.Priority} to {priority}.";
        lead.Priority = priority;
        lead.ModifiedDate = DateTime.UtcNow;
        AddActivity(id, LeadActivityType.PriorityChanged, text);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("PriorityChanged", nameof(Lead), id, await DescribeAsync(lead, text, ct), ct);
    }

    public async Task AssignAsync(int id, int? agentId, CancellationToken ct)
    {
        if (currentUser.IsAgent) throw new ForbiddenException("Agents cannot re-assign leads.");
        var lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Lead", id);
        if (agentId.HasValue) Guard.Against(!await db.Agents.AnyAsync(a => a.Id == agentId && a.IsActive, ct), "agentId", "Select an active agent.");
        lead.AssignedAgentId = agentId;
        lead.ModifiedDate = DateTime.UtcNow;
        var pending = await db.FollowUps.Where(f => f.LeadId == id && f.Status == FollowUpStatus.Pending).ToListAsync(ct);
        foreach (var f in pending) f.AssignedAgentId = agentId;
        var label = await AgentLabelAsync(agentId, ct);
        AddActivity(id, LeadActivityType.Assigned, label);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Assigned", nameof(Lead), id, await DescribeAsync(lead, label, ct), ct);
    }

    public async Task<LeadActivityDto> AddNoteAsync(int id, LeadNoteDto dto, CancellationToken ct)
    {
        var lead = await Scoped().FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Lead", id);
        var a = AddActivity(id, dto.ActivityType, dto.Note.Trim());
        lead.ModifiedDate = DateTime.UtcNow;
        await TouchCustomerAsync(lead.CustomerId, ct);
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [id], ct);
        return new LeadActivityDto(a.Id, a.ActivityType, a.Description, currentUser.UserName, a.CreatedDate);
    }

    /// <summary>
    /// Converts a lead into a deal. Serialised per property so two leads cannot sell the same property at the same
    /// moment (the "already sold" check and the save happen under one lock).
    /// </summary>
    public Task<DealDto> ConvertAsync(int id, LeadConvertDto dto, CancellationToken ct) =>
        exclusive.RunAsync($"property-sale:{dto.PropertyId}", () => ConvertCoreAsync(id, dto, ct), ct);

    private async Task<DealDto> ConvertCoreAsync(int id, LeadConvertDto dto, CancellationToken ct)
    {
        var lead = await Scoped().FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Lead", id);
        Guard.Against(lead.Status == LeadStatus.Converted, "status", "This lead is already converted.");
        Guard.Against(lead.Status == LeadStatus.Lost, "status", "This lead is lost. Reopen it by editing the lead before converting.");
        var property = await db.Properties.FirstOrDefaultAsync(p => p.Id == dto.PropertyId, ct)
                       ?? throw new ValidationException(nameof(dto.PropertyId), "Property not found.");
        Guard.Against(property.Status is PropertyStatus.Sold or PropertyStatus.Rented, nameof(dto.PropertyId), "This property is already sold or rented.");
        var held = await db.Bookings.AsNoTracking().Where(b => b.PropertyId == property.Id && BookingStatuses.Active.Contains(b.Status)).Select(b => b.BookingNumber).FirstOrDefaultAsync(ct);
        Guard.Against(held is not null, nameof(dto.PropertyId), $"This flat already has a booking ({held}). Complete or cancel it in Flat Inventory first.");

        var deal = new Deal
        {
            LeadId = id, PropertyId = property.Id, CustomerId = lead.CustomerId, AgentId = lead.AssignedAgentId ?? property.AgentId,
            DealType = property.Purpose, DealValue = dto.DealValue, Commission = dto.Commission,
            ClosedDate = dto.ClosedDate ?? DateTime.UtcNow, Notes = dto.Notes
        };
        db.Deals.Add(deal);
        var old = lead.Status;
        lead.Status = LeadStatus.Converted;
        lead.PropertyId = property.Id;
        lead.ConvertedDate = deal.ClosedDate;
        lead.StatusChangedDate = DateTime.UtcNow;
        lead.NextFollowUpDate = null;
        lead.ModifiedDate = DateTime.UtcNow;
        property.Status = property.Purpose == PropertyPurpose.Rent ? PropertyStatus.Rented : PropertyStatus.Sold;
        property.ModifiedDate = DateTime.UtcNow;
        var pending = await db.FollowUps.Where(f => f.LeadId == id && f.Status == FollowUpStatus.Pending).ToListAsync(ct);
        foreach (var f in pending) { f.Status = FollowUpStatus.Cancelled; f.Outcome = "Lead converted"; }
        var text = $"Deal closed for {property.Title} at {PriceFormatter.Format(dto.DealValue)}.";
        AddActivity(id, LeadActivityType.Converted, text);
        await TouchCustomerAsync(lead.CustomerId, ct);
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [id], ct);
        await audit.LogAsync("Converted", nameof(Lead), id, await DescribeAsync(lead, text, ct), ct);
        deal = await db.Deals.AsNoTracking().Include(d => d.Property).Include(d => d.Customer).Include(d => d.Agent).FirstAsync(d => d.Id == deal.Id, ct);
        return Projections.ToDto(deal);
    }

    public async Task MarkLostAsync(int id, string reason, CancellationToken ct)
    {
        var lead = await Scoped().FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Lead", id);
        Guard.Against(lead.Status == LeadStatus.Converted, "status", "Converted leads cannot be marked lost.");
        var old = lead.Status;
        lead.Status = LeadStatus.Lost;
        lead.LostReason = reason.Trim();
        lead.NextFollowUpDate = null;
        lead.StatusChangedDate = DateTime.UtcNow;
        lead.ModifiedDate = DateTime.UtcNow;
        var pending = await db.FollowUps.Where(f => f.LeadId == id && f.Status == FollowUpStatus.Pending).ToListAsync(ct);
        foreach (var f in pending) { f.Status = FollowUpStatus.Cancelled; f.Outcome = "Lead lost"; }
        Guard.Against(string.IsNullOrWhiteSpace(reason), "reason", "Enter the reason the lead was lost.");
        AddActivity(id, LeadActivityType.Lost, $"Marked lost: {reason.Trim()}");
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [id], ct);
        await audit.LogAsync("Lost", nameof(Lead), id, await DescribeAsync(lead, $"Marked lost: {reason.Trim()}", ct), ct);
    }

    public async Task ArchiveAsync(int id, CancellationToken ct)
    {
        if (!currentUser.IsAdmin) throw new ForbiddenException("Only administrators can delete leads.");
        var lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == id, ct) ?? throw new NotFoundException("Lead", id);
        lead.IsDeleted = true;
        lead.DeletedDate = DateTime.UtcNow;
        foreach (var f in await db.FollowUps.Where(f => f.LeadId == id && f.Status == FollowUpStatus.Pending).ToListAsync(ct)) f.Status = FollowUpStatus.Cancelled;
        foreach (var v in await db.SiteVisits.Where(v => v.LeadId == id && (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed)).ToListAsync(ct))
            v.Status = SiteVisitStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Deleted", nameof(Lead), id, await DescribeAsync(lead, "Lead deleted.", ct), ct);
    }

    // ───────────────────────── Helpers ─────────────────────────

    internal LeadActivity AddActivity(int leadId, LeadActivityType type, string description)
    {
        var a = new LeadActivity { LeadId = leadId, ActivityType = type, Description = description, CreatedByUserId = currentUser.UserId };
        db.LeadActivities.Add(a);
        return a;
    }

    private void AddFollowUp(Lead lead, DateTime due, FollowUpType type, string notes) =>
        db.FollowUps.Add(new FollowUp
        {
            LeadId = lead.Id, CustomerId = lead.CustomerId, AssignedAgentId = lead.AssignedAgentId, Title = notes, Priority = lead.Priority,
            DueDate = due, FollowUpType = type, Notes = notes, Status = FollowUpStatus.Pending
        });

    /// <summary>"LD-00012 (Rahul Patel): …" — the text shown in the dashboard's recent-activity feed.</summary>
    private async Task<string> DescribeAsync(Lead lead, string text, CancellationToken ct)
    {
        var name = await db.Customers.IgnoreSoftDelete().Where(c => c.Id == lead.CustomerId).Select(c => c.FullName).FirstOrDefaultAsync(ct) ?? "customer";
        return $"{lead.LeadCode} ({name}): {text}";
    }

    private async Task<string> AgentLabelAsync(int? agentId, CancellationToken ct)
    {
        if (agentId is null) return "Lead unassigned.";
        var name = await db.Agents.Where(a => a.Id == agentId).Select(a => a.FullName).FirstOrDefaultAsync(ct);
        return $"Assigned to {name}.";
    }

    private async Task TouchCustomerAsync(int customerId, CancellationToken ct)
    {
        var c = await db.Customers.FirstOrDefaultAsync(x => x.Id == customerId, ct);
        if (c != null) c.LastActivityDate = DateTime.UtcNow;
    }

    private async Task<int> ResolveCustomerAsync(LeadUpsertDto dto, CancellationToken ct)
    {
        if (dto.CustomerId.HasValue)
        {
            Guard.Against(!await db.Customers.AnyAsync(c => c.Id == dto.CustomerId, ct), nameof(dto.CustomerId), "Customer not found.");
            return dto.CustomerId.Value;
        }
        var phone = dto.CustomerPhone!.Trim();
        var existing = await CustomerService.FindByPhoneAsync(db, phone, ct);
        if (existing != null) return existing.Id;
        var customer = new Customer
        {
            FullName = dto.CustomerName!.Trim(), Phone = phone, Email = dto.CustomerEmail?.Trim(),
            CustomerType = dto.Purpose == PropertyPurpose.Rent ? CustomerType.Tenant : CustomerType.Buyer,
            City = "Ahmedabad", Requirement = dto.Requirement, BudgetMin = dto.BudgetMin, BudgetMax = dto.BudgetMax,
            PreferredLocation = dto.PreferredLocation, PreferredPropertyTypes = dto.PropertyType?.ToString(), PreferredBhk = dto.Bhk,
            Source = dto.Source, AssignedAgentId = currentUser.IsAgent ? currentUser.AgentId : dto.AssignedAgentId,
            LastActivityDate = DateTime.UtcNow
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Created", nameof(Customer), customer.Id, $"Customer {customer.FullName} added.", ct);
        return customer.Id;
    }

    private async Task ValidateRefsAsync(LeadUpsertDto dto, CancellationToken ct)
    {
        if (dto.PropertyId.HasValue)
            Guard.Against(!await db.Properties.AnyAsync(p => p.Id == dto.PropertyId, ct), nameof(dto.PropertyId), "Property not found.");
        if (dto.AssignedAgentId.HasValue)
            Guard.Against(!await db.Agents.AnyAsync(a => a.Id == dto.AssignedAgentId && a.IsActive, ct), nameof(dto.AssignedAgentId), "Select an active agent.");
        if (dto.NextFollowUpDate.HasValue)
            Guard.Against(dto.NextFollowUpDate < DateTime.UtcNow.AddDays(-1), nameof(dto.NextFollowUpDate), "Next follow-up cannot be in the past.");
    }

    private static void Apply(Lead l, LeadUpsertDto d)
    {
        l.PropertyId = d.PropertyId;
        l.Requirement = d.Requirement?.Trim();
        l.Purpose = d.Purpose;
        l.BudgetMin = d.BudgetMin;
        l.BudgetMax = d.BudgetMax;
        l.PreferredLocation = d.PreferredLocation?.Trim();
        l.PropertyType = d.PropertyType;
        l.Bhk = d.Bhk;
        l.Source = d.Source;
        l.AssignedAgentId = d.AssignedAgentId;
        if (d.Status is not LeadStatus.Converted) l.Status = d.Status;
        l.Priority = d.Priority;
        l.Notes = d.Notes?.Trim();
    }

    private static IQueryable<Lead> Filter(IQueryable<Lead> q, LeadQuery f)
    {
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var t = $"%{f.Q.Trim()}%";
            q = q.Where(l => EF.Functions.Like(l.LeadCode, t) ||
                             (l.Customer != null && (EF.Functions.Like(l.Customer.FullName, t) || EF.Functions.Like(l.Customer.Phone, t) ||
                                                     (l.Customer.Email != null && EF.Functions.Like(l.Customer.Email, t)))) ||
                             (l.Requirement != null && EF.Functions.Like(l.Requirement, t)) ||
                             (l.PreferredLocation != null && EF.Functions.Like(l.PreferredLocation, t)) ||
                             (l.Property != null && EF.Functions.Like(l.Property.Title, t)));
        }
        if (f.Status is { Count: > 0 }) q = q.Where(l => f.Status.Contains(l.Status));
        if (f.AgentId.HasValue) q = f.AgentId == 0 ? q.Where(l => l.AssignedAgentId == null) : q.Where(l => l.AssignedAgentId == f.AgentId);
        if (f.Source.HasValue) q = q.Where(l => l.Source == f.Source);
        if (f.Priority.HasValue) q = q.Where(l => l.Priority == f.Priority);
        if (f.From.HasValue) q = q.Where(l => l.CreatedDate >= f.From);
        if (f.To.HasValue) { var to = DateRange.EndExclusive(f.To.Value); q = q.Where(l => l.CreatedDate < to); }
        if (f.BudgetMin.HasValue) q = q.Where(l => (l.BudgetMax ?? l.BudgetMin) >= f.BudgetMin);
        if (f.BudgetMax.HasValue) q = q.Where(l => (l.BudgetMin ?? l.BudgetMax) <= f.BudgetMax);
        if (!string.IsNullOrWhiteSpace(f.Location))
        {
            var loc = $"%{f.Location.Trim()}%";
            q = q.Where(l => (l.PreferredLocation != null && EF.Functions.Like(l.PreferredLocation, loc)) ||
                             (l.Property != null && l.Property.Locality != null && EF.Functions.Like(l.Property.Locality.Name, loc)));
        }
        if (f.CustomerId.HasValue) q = q.Where(l => l.CustomerId == f.CustomerId);
        if (f.PropertyId.HasValue) q = q.Where(l => l.PropertyId == f.PropertyId);
        if (f.FollowUpDue == true)
        {
            var end = DateTime.UtcNow.AddDays(1);
            q = q.Where(l => l.NextFollowUpDate != null && l.NextFollowUpDate < end);
        }
        return q;
    }

    /// <summary>Sort keys used by the admin table: "field" or "-field" (descending).</summary>
    private static IQueryable<Lead> Sort(IQueryable<Lead> q, string? sort)
    {
        var s = string.IsNullOrWhiteSpace(sort) ? "-createdDate" : sort;
        var desc = s.StartsWith('-');
        // Enums are stored as text, so rank them explicitly instead of sorting alphabetically.
        System.Linq.Expressions.Expression<Func<Lead, int>> priorityRank = l =>
            l.Priority == LeadPriority.Hot ? 4 : l.Priority == LeadPriority.High ? 3 : l.Priority == LeadPriority.Medium ? 2 : 1;
        System.Linq.Expressions.Expression<Func<Lead, int>> statusRank = l =>
            l.Status == LeadStatus.New ? 1 : l.Status == LeadStatus.Contacted ? 2 : l.Status == LeadStatus.Interested ? 3 :
            l.Status == LeadStatus.SiteVisit ? 4 : l.Status == LeadStatus.Negotiation ? 5 : l.Status == LeadStatus.Converted ? 6 : 7;
        return s.TrimStart('-').ToLowerInvariant() switch
        {
            "customername" or "name" => desc ? q.OrderByDescending(l => l.Customer!.FullName) : q.OrderBy(l => l.Customer!.FullName),
            "budgetmax" or "budget" => desc ? q.OrderByDescending(l => l.BudgetMax ?? l.BudgetMin) : q.OrderBy(l => l.BudgetMax ?? l.BudgetMin),
            "status" => desc ? q.OrderByDescending(statusRank).ThenByDescending(l => l.CreatedDate) : q.OrderBy(statusRank).ThenByDescending(l => l.CreatedDate),
            "priority" => desc ? q.OrderByDescending(priorityRank).ThenByDescending(l => l.CreatedDate) : q.OrderBy(priorityRank).ThenByDescending(l => l.CreatedDate),
            "lastcontactdate" => desc ? q.OrderByDescending(l => l.LastContactDate) : q.OrderBy(l => l.LastContactDate == null).ThenBy(l => l.LastContactDate),
            "nextfollowupdate" or "followup" => desc ? q.OrderByDescending(l => l.NextFollowUpDate) : q.OrderBy(l => l.NextFollowUpDate == null).ThenBy(l => l.NextFollowUpDate),
            "createddate" when !desc => q.OrderBy(l => l.CreatedDate).ThenBy(l => l.Id),
            "oldest" => q.OrderBy(l => l.CreatedDate).ThenBy(l => l.Id),
            _ => q.OrderByDescending(l => l.CreatedDate).ThenByDescending(l => l.Id)
        };
    }

    public static bool IsActive(LeadStatus s) => s is not (LeadStatus.Converted or LeadStatus.Lost);
    public static IReadOnlyList<LeadStatus> Stages => Pipeline;
}
