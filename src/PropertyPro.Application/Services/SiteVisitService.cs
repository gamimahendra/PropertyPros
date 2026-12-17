using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

public class SiteVisitService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit, IExclusiveLock exclusive)
{
    private IQueryable<SiteVisit> Scoped()
    {
        var q = db.SiteVisits.AsQueryable();
        if (currentUser.IsAgent) q = q.Where(v => v.AgentId == currentUser.AgentId);
        return q;
    }

    public async Task<PagedResult<SiteVisitDto>> ListAsync(SiteVisitQuery query, CancellationToken ct)
    {
        var q = Scoped().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var t = $"%{query.Q.Trim()}%";
            q = q.Where(v => (v.Customer != null && (EF.Functions.Like(v.Customer.FullName, t) || EF.Functions.Like(v.Customer.Phone, t))) ||
                             (v.Property != null && EF.Functions.Like(v.Property.Title, t)));
        }
        if (query.Status is { Count: > 0 }) q = q.Where(v => query.Status.Contains(v.Status));
        if (query.AgentId.HasValue) q = q.Where(v => v.AgentId == query.AgentId);
        if (query.PropertyId.HasValue) q = q.Where(v => v.PropertyId == query.PropertyId);
        if (query.CustomerId.HasValue) q = q.Where(v => v.CustomerId == query.CustomerId);
        if (query.From.HasValue) q = q.Where(v => v.VisitDate >= query.From);
        if (query.To.HasValue) { var to = DateRange.EndExclusive(query.To.Value); q = q.Where(v => v.VisitDate < to); }
        var total = await q.CountAsync(ct);
        q = (query.Sort ?? "").ToLowerInvariant() switch
        {
            "date_desc" or "-visitdate" => q.OrderByDescending(v => v.VisitDate),
            "created" => q.OrderByDescending(v => v.CreatedDate),
            _ => q.OrderBy(v => v.VisitDate)
        };
        var items = await q.Skip(query.Skip).Take(query.PageSize).Select(Projections.SiteVisit).ToListAsync(ct);
        return PagedResult<SiteVisitDto>.Create(items, total, query.Page, query.PageSize);
    }

    /// <summary>All visits in a date range (month calendar), not paged — capped at 1000.</summary>
    public async Task<IReadOnlyList<SiteVisitDto>> RangeAsync(DateTime from, DateTime to, int? agentId, CancellationToken ct)
    {
        Guard.Against(to <= from || (to - from).TotalDays > 62, "to", "Choose a range of up to two months.");
        var q = Scoped().AsNoTracking().Where(v => v.VisitDate >= from && v.VisitDate <= to);
        if (agentId.HasValue) q = q.Where(v => v.AgentId == agentId);
        return await q.OrderBy(v => v.VisitDate).Take(1000).Select(Projections.SiteVisit).ToListAsync(ct);
    }

    public async Task<SiteVisitDto> GetAsync(int id, CancellationToken ct) =>
        await Scoped().AsNoTracking().Where(v => v.Id == id).Select(Projections.SiteVisit).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Site visit", id);

    /// <summary>All scheduling changes are serialised so the agent-clash check and the save cannot interleave.</summary>
    private const string ScheduleLock = "site-visit-schedule";

    public Task<SiteVisitDto> CreateAsync(SiteVisitUpsertDto dto, CancellationToken ct) =>
        exclusive.RunAsync(ScheduleLock, () => CreateCoreAsync(dto, ct), ct);

    public Task<SiteVisitDto> UpdateAsync(int id, SiteVisitUpsertDto dto, CancellationToken ct) =>
        exclusive.RunAsync(ScheduleLock, () => UpdateCoreAsync(id, dto, ct), ct);

    public Task<SiteVisitDto> RescheduleAsync(int id, RescheduleDto dto, CancellationToken ct) =>
        exclusive.RunAsync(ScheduleLock, () => RescheduleCoreAsync(id, dto, ct), ct);

    private async Task<SiteVisitDto> CreateCoreAsync(SiteVisitUpsertDto dto, CancellationToken ct)
    {
        var (lead, agentId) = await ValidateAsync(dto, null, ct);
        var visit = new SiteVisit();
        Apply(visit, dto, agentId);
        db.SiteVisits.Add(visit);
        await db.SaveChangesAsync(ct);
        if (lead != null)
        {
            if (lead.Status is LeadStatus.New or LeadStatus.Contacted or LeadStatus.Interested)
            {
                lead.Status = LeadStatus.SiteVisit;
                lead.StatusChangedDate = DateTime.UtcNow;
            }
            db.LeadActivities.Add(new LeadActivity
            {
                LeadId = lead.Id, ActivityType = LeadActivityType.SiteVisit, CreatedByUserId = currentUser.UserId,
                Description = $"Site visit scheduled for {CrmSync.Fmt(visit.VisitDate)}."
            });
            await db.SaveChangesAsync(ct);
            await CrmSync.RefreshLeadsAsync(db, [lead.Id], ct);
        }
        await audit.LogAsync("Scheduled", nameof(SiteVisit), visit.Id, await DescribeAsync(visit, $"scheduled for {CrmSync.Fmt(visit.VisitDate)}", ct), ct);
        return await GetAsync(visit.Id, ct);
    }

    private async Task<SiteVisitDto> UpdateCoreAsync(int id, SiteVisitUpsertDto dto, CancellationToken ct)
    {
        var visit = await Scoped().FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Site visit", id);
        var (_, agentId) = await ValidateAsync(dto, id, ct);
        Apply(visit, dto, currentUser.IsAgent ? visit.AgentId : agentId);
        visit.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Updated", nameof(SiteVisit), id, await DescribeAsync(visit, $"updated ({CrmSync.Fmt(visit.VisitDate)})", ct), ct);
        return await GetAsync(id, ct);
    }

    public async Task<SiteVisitDto> ChangeStatusAsync(int id, SiteVisitStatusDto dto, CancellationToken ct)
    {
        var visit = await Scoped().Include(v => v.Lead).FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Site visit", id);
        Guard.Against(visit.Status is SiteVisitStatus.Completed or SiteVisitStatus.Cancelled && dto.Status != visit.Status &&
                      dto.Status is SiteVisitStatus.Scheduled or SiteVisitStatus.Confirmed, "status", "Use Reschedule to re-open a closed visit.");
        Guard.Against(dto.Status == SiteVisitStatus.Completed && visit.VisitDate > DateTime.UtcNow.AddHours(1), "status", "A visit can only be completed after its scheduled time.");
        if (visit.Status == dto.Status && dto.Status is SiteVisitStatus.Completed or SiteVisitStatus.Cancelled or SiteVisitStatus.NoShow)
            throw new ConflictException($"This visit is already {(dto.Status == SiteVisitStatus.NoShow ? "marked no-show" : dto.Status.ToString().ToLowerInvariant())}.");
        var old = visit.Status;
        visit.Status = dto.Status;
        if (!string.IsNullOrWhiteSpace(dto.Feedback)) visit.Feedback = dto.Feedback.Trim();
        if (dto.Rating.HasValue) visit.Rating = dto.Rating;
        visit.ModifiedDate = DateTime.UtcNow;
        if (visit.LeadId.HasValue)
        {
            db.LeadActivities.Add(new LeadActivity
            {
                LeadId = visit.LeadId.Value, ActivityType = LeadActivityType.SiteVisit, CreatedByUserId = currentUser.UserId,
                Description = $"Site visit {(dto.Status == SiteVisitStatus.NoShow ? "marked no-show" : dto.Status.ToString().ToLowerInvariant())}." + (string.IsNullOrWhiteSpace(dto.Feedback) ? "" : $" Feedback: {dto.Feedback.Trim()}")
            });
        }
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [visit.LeadId], ct);
        await audit.LogAsync(dto.Status.ToString(), nameof(SiteVisit), id, await DescribeAsync(visit, dto.Status == SiteVisitStatus.NoShow ? "marked no-show" : dto.Status.ToString().ToLowerInvariant(), ct), ct);
        return await GetAsync(id, ct);
    }

    private async Task<SiteVisitDto> RescheduleCoreAsync(int id, RescheduleDto dto, CancellationToken ct)
    {
        var visit = await Scoped().FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Site visit", id);
        Guard.Against(dto.NewDate < DateTime.UtcNow.AddMinutes(-5), "newDate", "The new date must be in the future.");
        Guard.Against(visit.Status == SiteVisitStatus.Completed, "status", "Completed visits cannot be rescheduled.");
        await EnsureNoClashAsync(visit.AgentId, dto.NewDate, visit.DurationMinutes, id, ct);
        var old = visit.VisitDate;
        visit.VisitDate = dto.NewDate;
        visit.Status = SiteVisitStatus.Scheduled;
        visit.ModifiedDate = DateTime.UtcNow;
        if (visit.LeadId.HasValue)
        {
            db.LeadActivities.Add(new LeadActivity
            {
                LeadId = visit.LeadId.Value, ActivityType = LeadActivityType.SiteVisit, CreatedByUserId = currentUser.UserId,
                Description = $"Site visit rescheduled from {CrmSync.Fmt(old)} to {CrmSync.Fmt(dto.NewDate)}." + (string.IsNullOrWhiteSpace(dto.Reason) ? "" : $" Reason: {dto.Reason}")
            });
        }
        if (!string.IsNullOrWhiteSpace(dto.Reason)) visit.Notes = string.Join(" · ", new[] { visit.Notes, $"Rescheduled: {dto.Reason.Trim()}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [visit.LeadId], ct);
        await audit.LogAsync("Rescheduled", nameof(SiteVisit), id, await DescribeAsync(visit, $"moved to {CrmSync.Fmt(dto.NewDate)}", ct), ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        var visit = await Scoped().FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Site visit", id);
        if (!currentUser.IsAdmin) throw new ForbiddenException("Only administrators can delete visits. Cancel the visit instead.");
        visit.IsDeleted = true;
        visit.DeletedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Deleted", nameof(SiteVisit), id, await DescribeAsync(visit, "deleted", ct), ct);
    }

    private async Task<(Lead? Lead, int? AgentId)> ValidateAsync(SiteVisitUpsertDto dto, int? id, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (!await db.Customers.AnyAsync(c => c.Id == dto.CustomerId, ct)) errors[nameof(dto.CustomerId)] = ["Customer not found."];
        var property = await db.Properties.AsNoTracking().FirstOrDefaultAsync(p => p.Id == dto.PropertyId, ct);
        if (property is null) errors[nameof(dto.PropertyId)] = ["Property not found."];
        Lead? lead = null;
        if (dto.LeadId.HasValue)
        {
            lead = await db.Leads.FirstOrDefaultAsync(l => l.Id == dto.LeadId, ct);
            if (lead is null || lead.CustomerId != dto.CustomerId) errors[nameof(dto.LeadId)] = ["Lead does not belong to this customer."];
        }
        if (id is null && dto.VisitDate < DateTime.UtcNow.AddMinutes(-5)) errors[nameof(dto.VisitDate)] = ["Visit date must be in the future."];
        var agentId = currentUser.IsAgent ? currentUser.AgentId : dto.AgentId ?? lead?.AssignedAgentId ?? property?.AgentId;
        if (agentId.HasValue && !await db.Agents.AnyAsync(a => a.Id == agentId && a.IsActive, ct)) errors[nameof(dto.AgentId)] = ["Select an active agent."];
        if (errors.Count > 0) throw new ValidationException(errors);
        await EnsureNoClashAsync(agentId, dto.VisitDate, dto.DurationMinutes, id, ct);
        return (lead, agentId);
    }

    private async Task EnsureNoClashAsync(int? agentId, DateTime start, int duration, int? excludeId, CancellationToken ct)
    {
        if (agentId is null) return;
        var end = start.AddMinutes(duration);
        var windowStart = start.AddHours(-8);
        var candidates = await db.SiteVisits.AsNoTracking()
            .Where(v => v.AgentId == agentId && v.Id != excludeId && v.VisitDate > windowStart && v.VisitDate < end &&
                        (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed))
            .Select(v => new { v.VisitDate, v.DurationMinutes }).ToListAsync(ct);
        if (candidates.Any(v => v.VisitDate.AddMinutes(v.DurationMinutes) > start))
            throw new ValidationException("visitDate", "The agent already has a site visit at this time. Pick another time.");
    }

    private async Task<string> DescribeAsync(SiteVisit v, string what, CancellationToken ct)
    {
        var customer = await db.Customers.IgnoreQueryFilters().Where(c => c.Id == v.CustomerId).Select(c => c.FullName).FirstOrDefaultAsync(ct) ?? "customer";
        var property = await db.Properties.IgnoreQueryFilters().Where(p => p.Id == v.PropertyId).Select(p => p.Title).FirstOrDefaultAsync(ct) ?? "property";
        return $"Site visit for {customer} at {property} {what}.";
    }

    private static void Apply(SiteVisit v, SiteVisitUpsertDto d, int? agentId)
    {
        v.CustomerId = d.CustomerId;
        v.PropertyId = d.PropertyId;
        v.LeadId = d.LeadId;
        v.AgentId = agentId;
        v.VisitDate = d.VisitDate;
        v.DurationMinutes = d.DurationMinutes;
        v.Status = d.Status;
        v.Notes = d.Notes?.Trim();
    }
}
