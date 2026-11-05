using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>
/// Follow-ups (reminders) linked to a lead or directly to a customer. Reminders are in-app only — nothing is emailed or texted.
/// Buckets: today = pending and due today; overdue = pending and due before today; upcoming = pending and due after today;
/// completed = completed or cancelled. "Today" uses the agency time zone (BusinessTime).
/// </summary>
public class FollowUpService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit)
{
    private IQueryable<FollowUp> Scoped()
    {
        var q = db.FollowUps.AsQueryable().Where(f => f.Customer != null && (f.LeadId == null || f.Lead != null));
        if (currentUser.IsAgent)
        {
            var agentId = currentUser.AgentId;
            q = q.Where(f => f.Lead != null
                ? f.Lead.AssignedAgentId == agentId
                : f.AssignedAgentId == agentId || f.Customer!.AssignedAgentId == agentId || f.Customer.Leads.Any(l => l.AssignedAgentId == agentId));
        }
        return q;
    }

    public async Task<PagedResult<FollowUpDto>> ListAsync(FollowUpQuery query, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var todayStart = BusinessTime.TodayStartUtc();
        var tomorrow = todayStart.AddDays(1);
        var bucket = (query.Bucket ?? "all").ToLowerInvariant();
        var q = Scoped().AsNoTracking();
        q = bucket switch
        {
            "today" => q.Where(f => f.Status == FollowUpStatus.Pending && f.DueDate >= todayStart && f.DueDate < tomorrow),
            "overdue" => q.Where(f => f.Status == FollowUpStatus.Pending && f.DueDate < todayStart),
            "upcoming" => q.Where(f => f.Status == FollowUpStatus.Pending && f.DueDate >= tomorrow),
            "pending" => q.Where(f => f.Status == FollowUpStatus.Pending),
            "completed" => q.Where(f => f.Status != FollowUpStatus.Pending),
            _ => q
        };
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var t = $"%{query.Q.Trim()}%";
            q = q.Where(f => EF.Functions.Like(f.Title, t) ||
                             (f.Customer != null && (EF.Functions.Like(f.Customer.FullName, t) || EF.Functions.Like(f.Customer.Phone, t))) ||
                             (f.Lead != null && EF.Functions.Like(f.Lead.LeadCode, t)) ||
                             (f.Lead != null && f.Lead.Property != null && EF.Functions.Like(f.Lead.Property.Title, t)) ||
                             (f.Notes != null && EF.Functions.Like(f.Notes, t)));
        }
        if (query.AgentId.HasValue) q = q.Where(f => f.AssignedAgentId == query.AgentId);
        if (query.LeadId.HasValue) q = q.Where(f => f.LeadId == query.LeadId);
        if (query.CustomerId.HasValue) q = q.Where(f => f.CustomerId == query.CustomerId);
        if (query.Type.HasValue) q = q.Where(f => f.FollowUpType == query.Type);
        if (query.Priority.HasValue) q = q.Where(f => f.Priority == query.Priority);
        var total = await q.CountAsync(ct);
        q = bucket == "completed" ? q.OrderByDescending(f => f.CompletedDate ?? f.ModifiedDate).ThenByDescending(f => f.Id) : q.OrderBy(f => f.DueDate).ThenBy(f => f.Id);
        var items = await q.Skip(query.Skip).Take(query.PageSize).Select(Projections.FollowUp(now)).ToListAsync(ct);
        return PagedResult<FollowUpDto>.Create(items, total, query.Page, query.PageSize);
    }

    public async Task<FollowUpSummaryDto> SummaryAsync(CancellationToken ct)
    {
        var todayStart = BusinessTime.TodayStartUtc();
        var tomorrow = todayStart.AddDays(1);
        var weekAgo = DateTime.UtcNow.AddDays(-7);
        var q = Scoped().AsNoTracking();
        var today = await q.CountAsync(f => f.Status == FollowUpStatus.Pending && f.DueDate >= todayStart && f.DueDate < tomorrow, ct);
        var overdue = await q.CountAsync(f => f.Status == FollowUpStatus.Pending && f.DueDate < todayStart, ct);
        var upcoming = await q.CountAsync(f => f.Status == FollowUpStatus.Pending && f.DueDate >= tomorrow, ct);
        var completed = await q.CountAsync(f => f.Status == FollowUpStatus.Completed && f.CompletedDate >= weekAgo, ct);
        var withoutNext = await WithoutAction().CountAsync(ct);
        return new FollowUpSummaryDto(today, overdue, upcoming, completed, withoutNext);
    }

    /// <summary>Open leads with no pending follow-up — every active lead should have a next action.</summary>
    public async Task<IReadOnlyList<LeadListItemDto>> LeadsWithoutNextActionAsync(CancellationToken ct) =>
        await WithoutAction().OrderByDescending(l => l.CreatedDate).Take(50).Select(Projections.LeadItem).ToListAsync(ct);

    private IQueryable<Lead> WithoutAction()
    {
        var leads = db.Leads.AsNoTracking().Where(l => l.Status != LeadStatus.Converted && l.Status != LeadStatus.Lost &&
                                                       !l.FollowUps.Any(f => f.Status == FollowUpStatus.Pending));
        if (currentUser.IsAgent) leads = leads.Where(l => l.AssignedAgentId == currentUser.AgentId);
        return leads;
    }

    public async Task<FollowUpDto> GetAsync(int id, CancellationToken ct) =>
        await Scoped().AsNoTracking().Where(f => f.Id == id).Select(Projections.FollowUp(DateTime.UtcNow)).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Follow-up", id);

    public async Task<FollowUpDto> CreateAsync(FollowUpUpsertDto dto, CancellationToken ct)
    {
        var f = new FollowUp { Status = FollowUpStatus.Pending };
        var (lead, customer) = await ApplyAsync(f, dto, isNew: true, ct);
        db.FollowUps.Add(f);
        if (lead != null) AddLeadActivity(lead.Id, LeadActivityType.FollowUp, $"{f.FollowUpType} follow-up \"{f.Title}\" scheduled for {CrmSync.Fmt(f.DueDate)}.");
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [f.LeadId], ct);
        await audit.LogAsync("Created", nameof(FollowUp), f.Id, $"Follow-up \"{f.Title}\" for {customer.FullName} scheduled for {CrmSync.Fmt(f.DueDate)}.", ct);
        return await GetAsync(f.Id, ct);
    }

    public async Task<FollowUpDto> UpdateAsync(int id, FollowUpUpsertDto dto, CancellationToken ct)
    {
        var f = await Scoped().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Follow-up", id);
        if (f.Status != FollowUpStatus.Pending) throw new ConflictException("Completed or cancelled follow-ups cannot be edited.");
        var oldLead = f.LeadId;
        var (_, customer) = await ApplyAsync(f, dto, isNew: false, ct);
        f.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [oldLead, f.LeadId], ct);
        await audit.LogAsync("Updated", nameof(FollowUp), id, $"Follow-up \"{f.Title}\" for {customer.FullName} updated (due {CrmSync.Fmt(f.DueDate)}).", ct);
        return await GetAsync(id, ct);
    }

    public async Task<FollowUpDto> CompleteAsync(int id, FollowUpCompleteDto dto, CancellationToken ct)
    {
        var f = await Scoped().Include(x => x.Lead).Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Follow-up", id);
        if (f.Status != FollowUpStatus.Pending) throw new ConflictException("This follow-up is already closed.");
        Guard.Against(string.IsNullOrWhiteSpace(dto.Outcome), nameof(dto.Outcome), "Record the outcome of the follow-up.");
        Guard.Against(dto.NextFollowUpDate.HasValue && dto.NextFollowUpDate < DateTime.UtcNow.AddMinutes(-1), nameof(dto.NextFollowUpDate), "The next follow-up must be in the future.");
        f.Status = FollowUpStatus.Completed;
        f.Outcome = dto.Outcome.Trim();
        f.CompletedDate = DateTime.UtcNow;
        f.ModifiedDate = DateTime.UtcNow;
        var lead = f.Lead;
        if (lead != null)
        {
            var activityType = f.FollowUpType switch
            {
                FollowUpType.WhatsApp => LeadActivityType.WhatsApp, FollowUpType.Email => LeadActivityType.Email,
                FollowUpType.Meeting => LeadActivityType.Meeting, _ => LeadActivityType.Call
            };
            AddLeadActivity(lead.Id, activityType, $"{f.FollowUpType} completed: {f.Outcome}");
            if (dto.NewLeadStatus.HasValue && dto.NewLeadStatus != lead.Status && dto.NewLeadStatus is not (LeadStatus.Converted or LeadStatus.Lost)
                && lead.Status is not (LeadStatus.Converted or LeadStatus.Lost))
            {
                AddLeadActivity(lead.Id, LeadActivityType.StatusChanged, $"Status changed from {lead.Status.Label()} to {dto.NewLeadStatus.Value.Label()}.");
                lead.Status = dto.NewLeadStatus.Value;
                lead.StatusChangedDate = DateTime.UtcNow;
            }
            lead.ModifiedDate = DateTime.UtcNow;
        }
        var stillOpen = lead == null || lead.Status is not (LeadStatus.Converted or LeadStatus.Lost);
        if (dto.NextFollowUpDate.HasValue && stillOpen)
        {
            db.FollowUps.Add(new FollowUp
            {
                LeadId = f.LeadId, CustomerId = f.CustomerId, AssignedAgentId = f.AssignedAgentId, Title = Trim($"Next step: {f.Title}", 150),
                Priority = f.Priority, FollowUpType = dto.NextFollowUpType ?? FollowUpType.Call, DueDate = dto.NextFollowUpDate.Value,
                Status = FollowUpStatus.Pending, Notes = Trim($"After: {f.Outcome}", 1000)
            });
        }
        if (f.Customer != null) f.Customer.LastActivityDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [f.LeadId], ct);
        await audit.LogAsync("Completed", nameof(FollowUp), id, $"Follow-up \"{f.Title}\" for {f.Customer?.FullName ?? "customer"} completed: {f.Outcome}", ct);
        return await GetAsync(id, ct);
    }

    public async Task<FollowUpDto> RescheduleAsync(int id, RescheduleDto dto, CancellationToken ct)
    {
        var f = await Scoped().Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Follow-up", id);
        if (f.Status != FollowUpStatus.Pending) throw new ConflictException("Only pending follow-ups can be rescheduled.");
        Guard.Against(dto.NewDate < DateTime.UtcNow.AddMinutes(-1), "dueDate", "Choose a future date and time.");
        f.DueDate = dto.NewDate;
        f.ModifiedDate = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(dto.Reason)) f.Notes = Trim(string.Join(" · ", new[] { f.Notes, $"Rescheduled: {dto.Reason.Trim()}" }.Where(x => !string.IsNullOrWhiteSpace(x))), 1000);
        if (f.LeadId.HasValue)
            AddLeadActivity(f.LeadId.Value, LeadActivityType.FollowUp, $"Follow-up moved to {CrmSync.Fmt(f.DueDate)}{(string.IsNullOrWhiteSpace(dto.Reason) ? "" : $" ({dto.Reason.Trim()})")}.");
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [f.LeadId], ct);
        await audit.LogAsync("Rescheduled", nameof(FollowUp), id, $"Follow-up \"{f.Title}\" moved to {CrmSync.Fmt(f.DueDate)}.", ct);
        return await GetAsync(id, ct);
    }

    public async Task CancelAsync(int id, CancellationToken ct)
    {
        var f = await Scoped().Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Follow-up", id);
        if (f.Status != FollowUpStatus.Pending) throw new ConflictException("This follow-up is already closed.");
        f.Status = FollowUpStatus.Cancelled;
        f.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await CrmSync.RefreshLeadsAsync(db, [f.LeadId], ct);
        await audit.LogAsync("Cancelled", nameof(FollowUp), id, $"Follow-up \"{f.Title}\" for {f.Customer?.FullName ?? "customer"} cancelled.", ct);
    }

    /// <summary>Validates the link (lead or customer), due date and agent, then copies the values onto the entity.</summary>
    private async Task<(Lead? Lead, Customer Customer)> ApplyAsync(FollowUp f, FollowUpUpsertDto dto, bool isNew, CancellationToken ct)
    {
        var toCustomer = string.Equals(dto.LinkedTo, "customer", StringComparison.OrdinalIgnoreCase) || (dto.LinkedTo is null && dto.LeadId is null);
        Lead? lead = null;
        Customer? customer;
        if (!toCustomer)
        {
            var leads = db.Leads.AsQueryable();
            if (currentUser.IsAgent) leads = leads.Where(l => l.AssignedAgentId == currentUser.AgentId);
            lead = await leads.FirstOrDefaultAsync(l => l.Id == dto.LeadId, ct) ?? throw new ValidationException("leadId", "Select a lead.");
            if (isNew && lead.Status is LeadStatus.Converted or LeadStatus.Lost) throw new ValidationException("leadId", "This lead is closed — no follow-up needed.");
            customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == lead.CustomerId, ct) ?? throw new ValidationException("leadId", "The lead's customer was not found.");
        }
        else
        {
            var customers = db.Customers.AsQueryable();
            if (currentUser.IsAgent) customers = customers.Where(c => c.AssignedAgentId == currentUser.AgentId || c.Leads.Any(l => l.AssignedAgentId == currentUser.AgentId));
            customer = await customers.FirstOrDefaultAsync(c => c.Id == dto.CustomerId, ct) ?? throw new ValidationException("customerId", "Select a customer.");
        }
        Guard.Against(isNew && dto.DueDate < DateTime.UtcNow.AddMinutes(-5), "dueDate", "Choose a date and time in the future.");
        if (dto.AssignedAgentId.HasValue)
            Guard.Against(!await db.Agents.AnyAsync(a => a.Id == dto.AssignedAgentId && a.IsActive, ct), "assignedAgentId", "Choose an active agent.");

        f.LeadId = lead?.Id;
        f.CustomerId = customer.Id;
        f.Title = string.IsNullOrWhiteSpace(dto.Title) ? Trim($"{dto.FollowUpType} {customer.FullName}", 150) : dto.Title.Trim();
        f.Priority = dto.Priority ?? lead?.Priority ?? LeadPriority.Medium;
        f.FollowUpType = dto.FollowUpType;
        f.DueDate = dto.DueDate;
        f.Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim();
        f.AssignedAgentId = currentUser.IsAgent ? currentUser.AgentId : dto.AssignedAgentId ?? lead?.AssignedAgentId ?? customer.AssignedAgentId;
        return (lead, customer);
    }

    private void AddLeadActivity(int leadId, LeadActivityType type, string text) =>
        db.LeadActivities.Add(new LeadActivity { LeadId = leadId, ActivityType = type, Description = Trim(text, 2000), CreatedByUserId = currentUser.UserId });

    private static string Trim(string s, int max) => s.Length > max ? s[..max] : s;
}
