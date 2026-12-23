using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

public class AgentService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit, IPasswordService passwords, IFileStorage storage, ISessionGuard sessions,
    SubscriptionLimits limits)
{
    public const string PhotoFolder = "agents";
    private const string PhotoPrefix = "/api/files/agents/";

    /// <summary>Uploads a profile photo (JPG/PNG/WebP, max 8 MB, content-checked) and stores its URL on the agent.</summary>
    public async Task<AgentListItemDto> UploadPhotoAsync(int id, UploadFile file, CancellationToken ct)
    {
        var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Agent", id);
        var contentType = await PropertyService.ValidateUploadAsync(UploadKind.Image, file);
        var stored = await storage.SaveAsync(file.Content, file.FileName, contentType, PhotoFolder, ct);
        var old = OwnStoredName(agent.PhotoUrl);
        agent.PhotoUrl = PhotoPrefix + stored.StoredFileName;
        agent.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (old != null) await storage.DeleteAsync(PhotoFolder, old, ct);
        await audit.LogAsync("Updated", nameof(Agent), id, $"Agent {agent.FullName}: profile photo updated.", ct);
        return await db.Agents.AsNoTracking().Where(a => a.Id == id).Select(Projections.AgentItem).FirstAsync(ct);
    }

    /// <summary>Opens an uploaded agent photo; only files referenced by an agent record are served.</summary>
    public async Task<FileDownload> OpenPhotoAsync(string storedFileName, CancellationToken ct)
    {
        var url = PhotoPrefix + storedFileName;
        if (!await db.Agents.AnyAsync(a => a.PhotoUrl == url, ct)) throw new NotFoundException("File", storedFileName);
        var stream = await storage.OpenReadAsync(PhotoFolder, storedFileName, ct) ?? throw new NotFoundException("File", storedFileName);
        return new FileDownload(stream, storedFileName, FileRules.ContentTypes.GetValueOrDefault(Path.GetExtension(storedFileName), "application/octet-stream"));
    }

    private static string? OwnStoredName(string? url) =>
        url != null && url.StartsWith(PhotoPrefix, StringComparison.Ordinal) ? url[PhotoPrefix.Length..] : null;

    /// <summary>Photo URLs must be an uploaded photo or an external https image — never data URLs or server paths.</summary>
    private static string? CheckPhotoUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        url = url.Trim();
        if (url.StartsWith(PhotoPrefix, StringComparison.Ordinal) && !url[PhotoPrefix.Length..].Contains('/')) return url;
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps) return url;
        throw new ValidationException("photoUrl", "Upload a photo or use an https image link.");
    }

    public async Task<IReadOnlyList<AgentCardDto>> PublicListAsync(CancellationToken ct) =>
        await db.Agents.AsNoTracking().Where(a => a.IsActive).OrderByDescending(a => a.ExperienceYears)
            .Select(Projections.AgentCard).ToListAsync(ct);

    public async Task<AgentCardDto> PublicGetAsync(int id, CancellationToken ct) =>
        await db.Agents.AsNoTracking().Where(a => a.Id == id && a.IsActive).Select(Projections.AgentCard).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Agent", id);

    /// <summary>All agents (admin list). Sort: fullName, -conversions, -salesValue, -assignedLeads, -experienceYears.</summary>
    public async Task<IReadOnlyList<AgentListItemDto>> ListAllAsync(string? q, bool? active, string? sort, CancellationToken ct)
    {
        var query = db.Agents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = $"%{q.Trim()}%";
            query = query.Where(a => EF.Functions.Like(a.FullName, t) || EF.Functions.Like(a.Phone, t) || EF.Functions.Like(a.Email, t) ||
                                     (a.Specialization != null && EF.Functions.Like(a.Specialization, t)) || EF.Functions.Like(a.Designation, t));
        }
        if (active.HasValue) query = query.Where(a => a.IsActive == active);
        var items = await query.Select(Projections.AgentItem).ToListAsync(ct);
        return (sort ?? "fullName") switch
        {
            "-conversions" => items.OrderByDescending(a => a.Conversions).ThenBy(a => a.FullName).ToList(),
            "-salesValue" => items.OrderByDescending(a => a.SalesValue).ThenBy(a => a.FullName).ToList(),
            "-assignedLeads" => items.OrderByDescending(a => a.AssignedLeads).ThenBy(a => a.FullName).ToList(),
            "-experienceYears" => items.OrderByDescending(a => a.ExperienceYears).ThenBy(a => a.FullName).ToList(),
            _ => items.OrderBy(a => a.FullName).ToList()
        };
    }

    public async Task<PagedResult<AgentListItemDto>> ListAsync(string? q, bool? active, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Agents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = $"%{q.Trim()}%";
            query = query.Where(a => EF.Functions.Like(a.FullName, t) || EF.Functions.Like(a.Phone, t) || EF.Functions.Like(a.Email, t));
        }
        if (active.HasValue) query = query.Where(a => a.IsActive == active);
        var total = await query.CountAsync(ct);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var items = await query.OrderByDescending(a => a.IsActive).ThenBy(a => a.FullName)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).Select(Projections.AgentItem).ToListAsync(ct);
        return PagedResult<AgentListItemDto>.Create(items, total, page, pageSize);
    }

    public async Task<AgentProfileDto> ProfileAsync(int id, CancellationToken ct)
    {
        if (currentUser.IsAgent && currentUser.AgentId != id) throw new ForbiddenException("You can only view your own agent profile.");
        var item = await db.Agents.AsNoTracking().Where(a => a.Id == id).Select(Projections.AgentItem).FirstOrDefaultAsync(ct)
                   ?? throw new NotFoundException("Agent", id);
        var agent = await db.Agents.AsNoTracking().FirstAsync(a => a.Id == id, ct);
        var properties = await db.Properties.AsNoTracking().Where(p => p.AgentId == id).OrderByDescending(p => p.CreatedDate).Take(12)
            .Select(Projections.PropertyCard).ToListAsync(ct);
        var leads = await db.Leads.AsNoTracking().Where(l => l.AssignedAgentId == id).OrderByDescending(l => l.CreatedDate).Take(10)
            .Select(Projections.LeadItem).ToListAsync(ct);
        var now = DateTime.UtcNow;
        var visits = await db.SiteVisits.AsNoTracking()
            .Where(v => v.AgentId == id && v.VisitDate >= now && (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed))
            .OrderBy(v => v.VisitDate).Take(10).Select(Projections.SiteVisit).ToListAsync(ct);
        var since = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-5);
        var deals = await db.Deals.AsNoTracking().Where(d => d.AgentId == id && d.ClosedDate >= since)
            .Select(d => new { d.ClosedDate, d.DealValue }).ToListAsync(ct);
        var monthly = Enumerable.Range(0, 6).Select(i => since.AddMonths(i)).Select(m =>
        {
            var inMonth = deals.Where(d => d.ClosedDate.Year == m.Year && d.ClosedDate.Month == m.Month).ToList();
            return new MonthlyValueDto(m.ToString("MMM"), inMonth.Count, inMonth.Sum(d => d.DealValue));
        }).ToList();
        var pipelineRows = await db.Leads.AsNoTracking().Where(l => l.AssignedAgentId == id)
            .GroupBy(l => l.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var pipeline = DashboardService.PipelineOrder
            .Select(s => new PipelineStageDto(s, pipelineRows.FirstOrDefault(r => r.Key == s)?.Count ?? 0, 0)).ToList();
        var closedLeads = pipeline.Where(p => p.Status is LeadStatus.Converted or LeadStatus.Lost).Sum(p => p.Count);
        var converted = pipeline.First(p => p.Status == LeadStatus.Converted).Count;

        return new AgentProfileDto
        {
            Agent = item, Bio = agent.Bio, Languages = agent.Languages, ReraNumber = agent.ReraNumber, MonthlyTarget = agent.MonthlyTarget,
            ConversionRate = closedLeads == 0 ? 0 : Math.Round(converted * 100.0 / closedLeads),
            Properties = properties, RecentLeads = leads, UpcomingVisits = visits, MonthlySales = monthly, Pipeline = pipeline
        };
    }

    public async Task<AgentUpsertDto> GetForEditAsync(int id, CancellationToken ct)
    {
        var a = await db.Agents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Agent", id);
        return new AgentUpsertDto
        {
            FullName = a.FullName, Designation = a.Designation, Phone = a.Phone, WhatsApp = a.WhatsApp, Email = a.Email,
            PhotoUrl = a.PhotoUrl, Bio = a.Bio, ExperienceYears = a.ExperienceYears, Languages = a.Languages,
            Specialization = a.Specialization, ReraNumber = a.ReraNumber, MonthlyTarget = a.MonthlyTarget, IsActive = a.IsActive
        };
    }

    public async Task<AgentListItemDto> CreateAsync(AgentUpsertDto dto, CancellationToken ct)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        if (await db.Agents.AnyAsync(a => a.Email == email, ct)) throw new ValidationException("email", "Another agent uses this email.");
        if (!string.IsNullOrWhiteSpace(dto.LoginPassword))
        {
            PasswordPolicy.Validate(dto.LoginPassword, "loginPassword");
            if (await db.Users.IgnoreTenant().AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), ct))
                throw new ValidationException("email", "A login with this email already exists.");
            await limits.EnsureCanAddAsync(SubscriptionLimits.Users, ct);
        }
        if (dto.IsActive) await limits.EnsureCanAddAsync(SubscriptionLimits.Agents, ct);
        var agent = new Agent();
        Apply(agent, dto);
        db.Agents.Add(agent);
        await db.SaveChangesAsync(ct);
        if (!string.IsNullOrWhiteSpace(dto.LoginPassword)) await SetLoginAsync(agent, dto.LoginPassword, ct);
        await audit.LogAsync("Created", nameof(Agent), agent.Id, $"Agent {agent.FullName} added.", ct);
        return await db.Agents.AsNoTracking().Where(a => a.Id == agent.Id).Select(Projections.AgentItem).FirstAsync(ct);
    }

    public async Task<AgentListItemDto> UpdateAsync(int id, AgentUpsertDto dto, CancellationToken ct)
    {
        var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Agent", id);
        var email = dto.Email.Trim().ToLowerInvariant();
        if (await db.Agents.AnyAsync(a => a.Email == email && a.Id != id, ct)) throw new ValidationException("email", "Another agent uses this email.");
        if (!string.IsNullOrWhiteSpace(dto.LoginPassword))
        {
            PasswordPolicy.Validate(dto.LoginPassword, "loginPassword");
            if (await db.Users.IgnoreTenant().AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant() && u.AgentId != id, ct))
                throw new ValidationException("email", "Another login already uses this email.");
        }
        var wasActive = agent.IsActive;
        if (!wasActive && dto.IsActive) await limits.EnsureCanAddAsync(SubscriptionLimits.Agents, ct);
        var oldPhoto = OwnStoredName(agent.PhotoUrl);
        Apply(agent, dto);
        agent.ModifiedDate = DateTime.UtcNow;
        // Deactivating from the edit form leaves nobody responsible, so open work is unassigned (use Deactivate to hand it over instead).
        if (wasActive && !agent.IsActive) await HandOverAsync(agent, null, "deactivated", ct);
        if (!wasActive && agent.IsActive) foreach (var u in await db.Users.Where(u => u.AgentId == id).ToListAsync(ct)) u.IsActive = true;
        await db.SaveChangesAsync(ct);
        if (oldPhoto != null && OwnStoredName(agent.PhotoUrl) != oldPhoto) await storage.DeleteAsync(PhotoFolder, oldPhoto, ct);
        if (!string.IsNullOrWhiteSpace(dto.LoginPassword)) await SetLoginAsync(agent, dto.LoginPassword, ct);
        await audit.LogAsync("Updated", nameof(Agent), id, $"Agent {agent.FullName} updated{(wasActive != agent.IsActive ? (agent.IsActive ? " and reactivated" : " and deactivated") : "")}.", ct);
        return await db.Agents.AsNoTracking().Where(a => a.Id == id).Select(Projections.AgentItem).FirstAsync(ct);
    }

    /// <summary>Everything still assigned to an agent — shown before deactivating or deleting them.</summary>
    public async Task<AgentImpactDto> ImpactAsync(int id, CancellationToken ct)
    {
        var a = await db.Agents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Agent", id);
        return new AgentImpactDto(a.Id, a.FullName,
            await OpenLeads(id).CountAsync(ct), await PendingFollowUps(id).CountAsync(ct), await UpcomingVisits(id).CountAsync(ct),
            await OpenProperties(id).CountAsync(ct), await db.Customers.CountAsync(c => c.AssignedAgentId == id, ct),
            await db.Users.AnyAsync(u => u.AgentId == id && u.IsActive, ct));
    }

    /// <summary>Deactivates an agent: open leads, pending follow-ups, upcoming visits, listings and customers move to <paramref name="reassignTo"/> (or become unassigned); the login is disabled.</summary>
    public async Task<AgentListItemDto> DeactivateAsync(int id, int? reassignTo, CancellationToken ct)
    {
        var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Agent", id);
        if (!agent.IsActive) throw new ConflictException($"{agent.FullName} is already inactive.");
        var target = await TargetAsync(id, reassignTo, ct);
        await HandOverAsync(agent, target, "deactivated", ct);
        agent.IsActive = false;
        agent.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await EndSessionsAsync(id, ct);
        await audit.LogAsync("Deactivated", nameof(Agent), id, $"Agent {agent.FullName} deactivated · work {(target is null ? "unassigned" : $"moved to {target.FullName}")}.", ct);
        return await db.Agents.AsNoTracking().Where(a => a.Id == id).Select(Projections.AgentItem).FirstAsync(ct);
    }

    public async Task<AgentListItemDto> ActivateAsync(int id, CancellationToken ct)
    {
        var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Agent", id);
        if (!agent.IsActive) await limits.EnsureCanAddAsync(SubscriptionLimits.Agents, ct);
        agent.IsActive = true;
        agent.ModifiedDate = DateTime.UtcNow;
        foreach (var u in await db.Users.Where(u => u.AgentId == id).ToListAsync(ct)) u.IsActive = true;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Activated", nameof(Agent), id, $"Agent {agent.FullName} reactivated.", ct);
        return await db.Agents.AsNoTracking().Where(a => a.Id == id).Select(Projections.AgentItem).FirstAsync(ct);
    }

    /// <summary>Soft-deletes an agent after handing their work to <paramref name="reassignTo"/>. Closed deals keep the agent for reporting.</summary>
    public async Task ArchiveAsync(int id, int? reassignTo, CancellationToken ct)
    {
        var agent = await db.Agents.FirstOrDefaultAsync(a => a.Id == id, ct) ?? throw new NotFoundException("Agent", id);
        var target = await TargetAsync(id, reassignTo, ct);
        await HandOverAsync(agent, target, "removed", ct);
        agent.IsDeleted = true;
        agent.IsActive = false;
        agent.DeletedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await EndSessionsAsync(id, ct);
        await audit.LogAsync("Deleted", nameof(Agent), id, $"Agent {agent.FullName} deleted{(target is null ? "" : $" · work moved to {target.FullName}")}.", ct);
    }

    /// <summary>Signs out the agent's login everywhere (its user was just disabled).</summary>
    private async Task EndSessionsAsync(int agentId, CancellationToken ct)
    {
        foreach (var userId in await db.Users.Where(u => u.AgentId == agentId).Select(u => u.Id).ToListAsync(ct))
            await sessions.RevokeAllAsync(userId, ct);
    }

    /// <summary>Creates the agent's sign-in (role Agent) or resets its password. Only a PBKDF2 hash is stored.</summary>
    private async Task SetLoginAsync(Agent agent, string password, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.AgentId == agent.Id, ct);
        var created = user is null;
        if (user is null)
        {
            var role = await db.Roles.FirstAsync(r => r.Name == RoleNames.Agent, ct);
            user = new User { FullName = agent.FullName, Email = agent.Email, NormalizedEmail = agent.Email.ToUpperInvariant(), Phone = agent.Phone, RoleId = role.Id, AgentId = agent.Id, IsActive = agent.IsActive, OrganizationId = agent.OrganizationId };
            db.Users.Add(user);
        }
        user.PasswordHash = passwords.Hash(user, password);
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
        await db.SaveChangesAsync(ct);
        if (!created) await sessions.RevokeAllAsync(user.Id, ct);
        await audit.LogAsync("LoginUpdated", nameof(Agent), agent.Id, $"Agent {agent.FullName}: sign-in {(created ? "created" : "password reset")}.", ct);
    }

    private IQueryable<Lead> OpenLeads(int id) => db.Leads.Where(l => l.AssignedAgentId == id && l.Status != LeadStatus.Converted && l.Status != LeadStatus.Lost);
    private IQueryable<FollowUp> PendingFollowUps(int id) => db.FollowUps.Where(f => f.AssignedAgentId == id && f.Status == FollowUpStatus.Pending);
    private IQueryable<SiteVisit> UpcomingVisits(int id) => db.SiteVisits.Where(v => v.AgentId == id && (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed));
    private IQueryable<Property> OpenProperties(int id) => db.Properties.Where(p => p.AgentId == id && p.Status != PropertyStatus.Sold && p.Status != PropertyStatus.Rented);

    private async Task<Agent?> TargetAsync(int fromId, int? toId, CancellationToken ct)
    {
        if (toId is null) return null;
        Guard.Against(toId == fromId, "reassignTo", "Choose a different agent to take over.");
        return await db.Agents.FirstOrDefaultAsync(a => a.Id == toId && a.IsActive, ct) ?? throw new ValidationException("reassignTo", "Choose an active agent to take over.");
    }

    private async Task HandOverAsync(Agent from, Agent? to, string reason, CancellationToken ct)
    {
        var toId = to?.Id;
        foreach (var l in await OpenLeads(from.Id).ToListAsync(ct))
        {
            l.AssignedAgentId = toId;
            l.ModifiedDate = DateTime.UtcNow;
            db.LeadActivities.Add(new LeadActivity
            {
                LeadId = l.Id, ActivityType = LeadActivityType.Assigned, CreatedByUserId = currentUser.UserId,
                Description = $"{from.FullName} was {reason}; lead {(to is null ? "is now unassigned" : $"reassigned to {to.FullName}")}."
            });
        }
        foreach (var f in await PendingFollowUps(from.Id).ToListAsync(ct)) f.AssignedAgentId = toId;
        foreach (var v in await UpcomingVisits(from.Id).ToListAsync(ct))
        {
            v.AgentId = toId;
            v.Notes = string.Join(" · ", new[] { v.Notes, $"Agent changed: {from.FullName} {reason}" }.Where(x => !string.IsNullOrWhiteSpace(x)));
        }
        foreach (var p in await OpenProperties(from.Id).ToListAsync(ct)) { p.AgentId = toId; p.ModifiedDate = DateTime.UtcNow; }
        foreach (var c in await db.Customers.Where(c => c.AssignedAgentId == from.Id).ToListAsync(ct)) c.AssignedAgentId = toId;
        foreach (var u in await db.Users.Where(u => u.AgentId == from.Id).ToListAsync(ct)) u.IsActive = false;
    }

    private static void Apply(Agent a, AgentUpsertDto d)
    {
        a.FullName = d.FullName.Trim();
        a.Designation = d.Designation.Trim();
        a.Phone = d.Phone.Trim();
        a.WhatsApp = string.IsNullOrWhiteSpace(d.WhatsApp) ? d.Phone.Trim() : d.WhatsApp.Trim();
        a.Email = d.Email.Trim().ToLowerInvariant();
        a.PhotoUrl = CheckPhotoUrl(d.PhotoUrl);
        a.Bio = d.Bio?.Trim();
        a.ExperienceYears = d.ExperienceYears;
        a.Languages = d.Languages?.Trim();
        a.Specialization = d.Specialization?.Trim();
        a.ReraNumber = d.ReraNumber?.Trim();
        a.MonthlyTarget = d.MonthlyTarget;
        a.IsActive = d.IsActive;
    }
}
