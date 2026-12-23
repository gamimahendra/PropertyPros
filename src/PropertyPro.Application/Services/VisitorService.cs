using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>
/// QR code visitor entry: property QR codes, public self-registration, the staff visitor workflow (status, check-in/out,
/// follow-ups, assignment), CRM conversion (customer / lead) and the visitor dashboard.
/// Visitors are matched by their normalised 10-digit mobile number, so a repeat visitor gets a new visit row, never a
/// second visitor or customer. Bookings are never created here: "Booking Confirmed" only links a deal that staff
/// already closed through the lead's Convert action.
/// </summary>
public class VisitorService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit, IExclusiveLock exclusive, SettingsService settings,
    ITenantContext tenant, ISubscriptionAccess access)
{
    /// <summary>A QR registration is written into the property owner's organization, and only while its subscription is active.</summary>
    private async Task<IDisposable> QrScopeAsync(int organizationId, CancellationToken ct)
    {
        var org = await access.GetAsync(organizationId, ct);
        if (org is null || !org.IsOperational || !org.HasFeature(PlanFeatures.QrVisitors))
            throw new ValidationException("propertyId", "Visitor registration for this property is not available right now. Please contact the site office.");
        return tenant.Use(organizationId, org.IsInternal);
    }

    /// <summary>A second submission for the same person and property inside this window is treated as a duplicate.</summary>
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromMinutes(30);
    private const string QrActor = "QR self-registration";

    // ---------------------------------------------------------------- QR codes

    public static string NewToken() => Base64Url(RandomNumberGenerator.GetBytes(32)); // 256-bit, 43 characters

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string QrUrl(string baseUrl, string token) => $"{baseUrl.TrimEnd('/')}/visit/{token}";

    public async Task<VisitorQrDto> GetQrAsync(int propertyId, string baseUrl, CancellationToken ct)
    {
        // Same visibility as the property screens: agents only see the properties assigned to them.
        var property = await db.Properties.AsNoTracking().Include(p => p.Locality).FirstOrDefaultAsync(p => p.Id == propertyId, ct);
        if (property is null || (currentUser.IsAgent && property.AgentId != currentUser.AgentId)) throw new NotFoundException("Property", propertyId);
        var qr = await db.VisitorQrCodes.AsNoTracking().FirstOrDefaultAsync(q => q.PropertyId == propertyId, ct);
        var visits = await db.VisitorVisits.CountAsync(v => v.PropertyId == propertyId, ct);
        return ToQrDto(property, qr, baseUrl, visits);
    }

    private static VisitorQrDto ToQrDto(Property p, PropertyVisitorQrCode? qr, string baseUrl, int visits) =>
        new(p.Id, p.Title, p.PropertyCode, string.Join(", ", new[] { p.Address, p.Locality?.Name, p.City }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct()), qr != null, qr?.IsEnabled ?? false, qr?.Version ?? 0, qr != null ? QrUrl(baseUrl, qr.Token) : null,
            qr?.CreatedDate, qr?.RegeneratedAt, visits);

    /// <summary>Creates the property's QR code, or (regenerate = true) replaces its token so every old print stops working.</summary>
    public Task<VisitorQrDto> GenerateQrAsync(int propertyId, bool regenerate, string baseUrl, CancellationToken ct) =>
        exclusive.RunAsync($"visitor-qr:{propertyId}", async () =>
        {
            RequireAdmin();
            var property = await db.Properties.Include(p => p.Locality).FirstOrDefaultAsync(p => p.Id == propertyId, ct) ?? throw new NotFoundException("Property", propertyId);
            var qr = await db.VisitorQrCodes.FirstOrDefaultAsync(q => q.PropertyId == propertyId, ct);
            string action;
            if (qr is null)
            {
                qr = new PropertyVisitorQrCode { PropertyId = propertyId, Token = NewToken(), CreatedByUserId = currentUser.UserId };
                db.VisitorQrCodes.Add(qr);
                action = "QR code generated";
            }
            else if (regenerate)
            {
                qr.Token = NewToken();
                qr.Version++;
                qr.IsEnabled = true;
                qr.RegeneratedAt = DateTime.UtcNow;
                qr.UpdatedByUserId = currentUser.UserId;
                qr.ModifiedDate = DateTime.UtcNow;
                action = $"QR code regenerated (version {qr.Version}); the previous QR link no longer works";
            }
            else action = "";
            await db.SaveChangesAsync(ct);
            if (action.Length > 0) await audit.LogAsync("VisitorQr", nameof(Property), propertyId, $"{property.PropertyCode} {property.Title}: {action}.", ct);
            var visits = await db.VisitorVisits.CountAsync(v => v.PropertyId == propertyId, ct);
            return ToQrDto(property, qr, baseUrl, visits);
        }, ct);

    public async Task<VisitorQrDto> SetQrEnabledAsync(int propertyId, bool enabled, string baseUrl, CancellationToken ct)
    {
        RequireAdmin();
        var property = await db.Properties.Include(p => p.Locality).FirstOrDefaultAsync(p => p.Id == propertyId, ct) ?? throw new NotFoundException("Property", propertyId);
        var qr = await db.VisitorQrCodes.FirstOrDefaultAsync(q => q.PropertyId == propertyId, ct)
                 ?? throw new ValidationException("qr", "Generate the QR code first.");
        if (qr.IsEnabled != enabled)
        {
            qr.IsEnabled = enabled;
            qr.UpdatedByUserId = currentUser.UserId;
            qr.ModifiedDate = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await audit.LogAsync("VisitorQr", nameof(Property), propertyId, $"{property.PropertyCode} {property.Title}: QR code {(enabled ? "enabled" : "disabled")}.", ct);
        }
        var visits = await db.VisitorVisits.CountAsync(v => v.PropertyId == propertyId, ct);
        return ToQrDto(property, qr, baseUrl, visits);
    }

    // ---------------------------------------------------------------- Public page

    /// <summary>Resolves a QR token for the public page. Unknown, disabled and regenerated (old) tokens all return null.</summary>
    public async Task<PublicVisitPageDto?> GetPublicPageAsync(string token, CancellationToken ct)
    {
        var qr = await ResolveTokenAsync(token, ct);
        if (qr is null) return null;
        var p = await db.Properties.AsNoTracking().Where(x => x.Id == qr.PropertyId)
            .Select(x => new
            {
                x.Title, x.ProjectName, x.City, Locality = x.Locality != null ? x.Locality.Name : null,
                Image = x.Media.Where(m => m.MediaType == MediaType.Image).OrderByDescending(m => m.IsCover).ThenBy(m => m.SortOrder).Select(m => m.Url).FirstOrDefault()
            }).FirstOrDefaultAsync(ct);
        if (p is null) return null;
        var site = await settings.GetAsync(ct);
        var location = string.Join(", ", new[] { p.Locality, p.City }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return new PublicVisitPageDto(site.Company.Name, site.LogoDataUrl, p.Title, location.Length > 0 ? location : null, p.Image, p.ProjectName);
    }

    private async Task<PropertyVisitorQrCode?> ResolveTokenAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(token) || token.Length is < 32 or > 64 || !Regex.IsMatch(token, "^[A-Za-z0-9_-]+$")) return null;
        var qr = await db.VisitorQrCodes.AsNoTracking().FirstOrDefaultAsync(q => q.Token == token, ct);
        if (qr is null || !qr.IsEnabled) return null;
        // The property must still exist (soft-deleted properties are hidden by the query filter) and not be withdrawn.
        var ok = await db.Properties.AnyAsync(p => p.Id == qr.PropertyId && p.Status != PropertyStatus.Inactive, ct);
        return ok ? qr : null;
    }

    /// <summary>Public self-registration after scanning a property's QR code.</summary>
    public async Task<VisitorRegistrationResult> RegisterAsync(string token, VisitorRegistrationDto r, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(r.Website)) throw new ValidationException("form", "Submission rejected.");
        Guard.Against(!r.Consent, nameof(r.Consent), "Please accept the consent to continue.");
        var qr = await ResolveTokenAsync(token, ct) ?? throw new NotFoundException("This QR code is not valid or has been disabled. Please ask the site staff for help.");
        var input = new VisitInput(qr.PropertyId, qr.Id, "QR", r.FullName, r.Mobile, r.Email, r.City, r.InterestedType, r.Configuration, r.BudgetRange,
            r.Purpose, r.ReferenceSource, r.Remarks, r.SubmissionId == Guid.Empty ? Guid.NewGuid() : r.SubmissionId, DateTime.UtcNow, null);
        var (visit, visitor, repeat, _) = await RecordVisitAsync(input, ct);
        return new VisitorRegistrationResult(visitor.VisitorCode, repeat, "Thank you for visiting! Our sales executive will assist you shortly.");
    }

    // ---------------------------------------------------------------- Core: record a visit

    private sealed record VisitInput(int PropertyId, int? QrCodeId, string EntrySource, string FullName, string Mobile, string? Email, string? City,
        string? InterestedType, string? Configuration, string? BudgetRange, string? Purpose, string? ReferenceSource, string? Remarks,
        Guid SubmissionId, DateTime? ConsentAt, int? AgentId);

    /// <summary>
    /// Records one visit. Serialised per mobile number (one visitor per number, no double visits from double submits).
    /// Returns the existing visit when the same submission or a near-identical one (same person + property within
    /// <see cref="DuplicateWindow"/>) was already saved.
    /// </summary>
    private async Task<(VisitorVisit Visit, PropertyVisitor Visitor, bool Repeat, bool Duplicate)> RecordVisitAsync(VisitInput i, CancellationToken ct)
    {
        var name = Clean(i.FullName, 100) ?? throw new ValidationException("fullName", "Enter the full name.");
        Guard.Against(name.Length < 2, "fullName", "Enter the full name.");
        var phone = CustomerService.NormalizePhone(i.Mobile ?? "");
        Guard.Against(phone.Length != 10 || phone[0] is < '6' or > '9', "mobile", "Enter a valid 10-digit Indian mobile number.");
        var type = OneOf(i.InterestedType, VisitPropertyTypes.All, "interestedType");
        var purpose = OneOf(i.Purpose, VisitPurposes.All, "purpose") ?? VisitPurposes.NewInquiry;
        var source = OneOf(i.ReferenceSource, VisitReferenceSources.All, "referenceSource") ?? VisitReferenceSources.WalkIn;

        return await exclusive.RunAsync($"visitor-phone:{phone}", async () =>
        {
            var same = await db.VisitorVisits.IgnoreSoftDelete().Include(v => v.Visitor).FirstOrDefaultAsync(v => v.SubmissionId == i.SubmissionId, ct);
            if (same is not null) return (same, same.Visitor!, false, true);

            var unrestricted = tenant.Unrestricted;
            var property = await (unrestricted ? db.Properties.IgnoreTenant() : db.Properties).FirstOrDefaultAsync(p => p.Id == i.PropertyId, ct)
                           ?? throw new ValidationException("propertyId", "Property not found.");
            using var scope = unrestricted ? await QrScopeAsync(property.OrganizationId, ct) : null;
            var visitor = await db.Visitors.FirstOrDefaultAsync(v => v.NormalizedPhone == phone, ct);
            var now = DateTime.UtcNow;
            if (visitor is not null)
            {
                var since = now - DuplicateWindow;
                var recent = await db.VisitorVisits.Where(v => v.VisitorId == visitor.Id && v.PropertyId == property.Id && v.VisitedAt >= since
                                                               && v.Status != VisitorStatuses.Cancelled && v.Status != VisitorStatuses.CheckedOut)
                    .OrderByDescending(v => v.VisitedAt).FirstOrDefaultAsync(ct);
                if (recent is not null) { recent.Visitor = visitor; return (recent, visitor, false, true); }
            }

            var repeat = visitor is not null && await db.VisitorVisits.AnyAsync(v => v.VisitorId == visitor.Id, ct);
            if (visitor is null)
            {
                visitor = new PropertyVisitor { FullName = name, Phone = Clean(i.Mobile, 20)!, NormalizedPhone = phone, VisitorCode = $"TMP-{Guid.NewGuid():N}"[..20] };
                db.Visitors.Add(visitor);
            }
            else visitor.FullName = name; // keep the latest spelling the visitor gave
            visitor.Email = Clean(i.Email, 150) ?? visitor.Email;
            visitor.City = Clean(i.City, 80) ?? visitor.City;
            visitor.ModifiedDate = now;

            // CRM match by mobile number: never create a customer or lead here, only link to existing ones.
            visitor.CustomerId ??= (await CustomerService.FindByPhoneAsync(db, phone, ct))?.Id;
            Lead? lead = null;
            if (visitor.CustomerId is { } cid)
                lead = await db.Leads.Where(l => l.CustomerId == cid && l.Status != LeadStatus.Converted && l.Status != LeadStatus.Lost
                                                 && (l.PropertyId == property.Id || l.PropertyId == null))
                    .OrderByDescending(l => l.PropertyId == property.Id).ThenByDescending(l => l.CreatedDate).FirstOrDefaultAsync(ct);

            var agentId = i.AgentId ?? lead?.AssignedAgentId ?? property.AgentId;
            if (agentId is { } a && !await db.Agents.AnyAsync(x => x.Id == a && x.IsActive, ct)) agentId = null;
            var visit = new VisitorVisit
            {
                Visitor = visitor, PropertyId = property.Id, QrCodeId = i.QrCodeId, SubmissionId = i.SubmissionId, EntrySource = i.EntrySource,
                VisitedAt = now, InterestedType = type, Configuration = Clean(i.Configuration, 30), BudgetRange = Clean(i.BudgetRange, 40),
                Purpose = repeat && purpose == VisitPurposes.NewInquiry ? "RepeatVisit" : purpose, ReferenceSource = source,
                Remarks = Clean(i.Remarks, 1000), ConsentAt = i.ConsentAt, Status = VisitorStatuses.Registered,
                AssignedAgentId = agentId, LeadId = lead?.Id, CreatedByUserId = i.EntrySource == "QR" ? null : currentUser.UserId
            };
            db.VisitorVisits.Add(visit);
            await db.SaveChangesAsync(ct);
            if (visitor.VisitorCode.StartsWith("TMP-")) visitor.VisitorCode = $"VIS-{visitor.Id:00000}";
            var actor = i.EntrySource == "QR" ? QrActor : ActorName();
            db.VisitorStatusHistory.Add(new VisitorStatusChange
            {
                VisitId = visit.Id, ToStatus = VisitorStatuses.Registered, ChangedByUserId = i.EntrySource == "QR" ? null : currentUser.UserId, ChangedByName = actor,
                Note = i.EntrySource == "QR" ? "Registered by scanning the property QR code." : "Visitor added by staff."
            });
            if (lead is not null)
            {
                db.LeadActivities.Add(new LeadActivity
                {
                    LeadId = lead.Id, ActivityType = LeadActivityType.SiteVisit, CreatedByUserId = i.EntrySource == "QR" ? null : currentUser.UserId,
                    Description = $"Walked in at {property.Title} ({(i.EntrySource == "QR" ? "QR registration" : "added by staff")}, visitor {visitor.VisitorCode})."
                });
                var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == lead.CustomerId, ct);
                if (customer is not null) customer.LastActivityDate = now;
            }
            await db.SaveChangesAsync(ct);
            await audit.LogAsync("Created", "Visitor", visit.Id,
                $"{visitor.VisitorCode} {visitor.FullName} registered at {property.Title}{(repeat ? " (repeat visitor)" : "")}{(lead != null ? $", linked to {lead.LeadCode}" : "")}.",
                ct, userName: i.EntrySource == "QR" ? "QR Visitor" : null);
            return (visit, visitor, repeat, false);
        }, ct);
    }

    // ---------------------------------------------------------------- Staff: list, details, edit

    /// <summary>Agents see visits assigned to them and visits to properties they manage; Admin and Sales see all.</summary>
    private IQueryable<VisitorVisit> Scoped()
    {
        var q = db.VisitorVisits.Where(v => v.Visitor != null && v.Property != null);
        if (currentUser.IsAgent)
        {
            var me = currentUser.AgentId ?? -1;
            q = q.Where(v => v.AssignedAgentId == me || v.Property!.AgentId == me);
        }
        return q;
    }

    private IQueryable<VisitorVisit> Filter(VisitorQuery query)
    {
        var q = Scoped().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var s = query.Q.Trim();
            var digits = new string(s.Where(char.IsDigit).ToArray());
            q = q.Where(v => v.Visitor!.FullName.Contains(s) || v.Visitor.VisitorCode.Contains(s) || v.Property!.Title.Contains(s)
                             || (digits.Length >= 3 && v.Visitor.NormalizedPhone.Contains(digits)) || (v.Visitor.Email != null && v.Visitor.Email.Contains(s)));
        }
        if (query.Status is { Count: > 0 }) q = q.Where(v => query.Status.Contains(v.Status));
        if (query.PropertyId.HasValue) q = q.Where(v => v.PropertyId == query.PropertyId);
        if (query.AgentId.HasValue) q = query.AgentId == 0 ? q.Where(v => v.AssignedAgentId == null) : q.Where(v => v.AssignedAgentId == query.AgentId);
        if (query.From.HasValue) q = q.Where(v => v.VisitedAt >= query.From.Value);
        if (query.To.HasValue) { var to = DateRange.EndExclusive(query.To.Value); q = q.Where(v => v.VisitedAt < to); }
        if (query.View == "repeat") q = q.Where(v => db.VisitorVisits.Count(o => o.VisitorId == v.VisitorId) > 1);
        if (query.View == "followup") q = q.Where(v => v.FollowUps.Any(f => f.Status == "Pending"));
        if (query.View == "onsite") q = q.Where(v => VisitorStatuses.OnSite.Contains(v.Status) && v.CheckedOutAt == null);
        return q;
    }

    private IQueryable<VisitorListItemDto> Project(IQueryable<VisitorVisit> q) => q.Select(v => new VisitorListItemDto
    {
        Id = v.Id, VisitorId = v.VisitorId, VisitorCode = v.Visitor!.VisitorCode, FullName = v.Visitor.FullName, Phone = v.Visitor.Phone,
        Email = v.Visitor.Email, City = v.Visitor.City, PropertyId = v.PropertyId, PropertyTitle = v.Property!.Title, VisitedAt = v.VisitedAt,
        InterestedType = v.InterestedType, Configuration = v.Configuration, BudgetRange = v.BudgetRange, Purpose = v.Purpose,
        ReferenceSource = v.ReferenceSource, Remarks = v.Remarks, EntrySource = v.EntrySource, Status = v.Status,
        CheckedInAt = v.CheckedInAt, CheckedOutAt = v.CheckedOutAt, AssignedAgentId = v.AssignedAgentId,
        AssignedAgentName = v.AssignedAgent != null ? v.AssignedAgent.FullName : null,
        NextFollowUpDate = v.FollowUps.Where(f => f.Status == "Pending").Min(f => (DateTime?)f.DueDate),
        CustomerId = v.Visitor.CustomerId, LeadId = v.LeadId, LeadCode = v.Lead != null ? v.Lead.LeadCode : null, DealId = v.DealId,
        VisitCount = db.VisitorVisits.Count(o => o.VisitorId == v.VisitorId)
    });

    public async Task<PagedResult<VisitorListItemDto>> ListAsync(VisitorQuery query, CancellationToken ct)
    {
        var q = Filter(query);
        var total = await q.CountAsync(ct);
        IOrderedQueryable<VisitorVisit> ordered = query.Sort switch
        {
            "visitedAt" => q.OrderBy(v => v.VisitedAt),
            "name" => q.OrderBy(v => v.Visitor!.FullName),
            "-name" => q.OrderByDescending(v => v.Visitor!.FullName),
            "property" => q.OrderBy(v => v.Property!.Title),
            "-property" => q.OrderByDescending(v => v.Property!.Title),
            "status" => q.OrderBy(v => v.Status),
            "-status" => q.OrderByDescending(v => v.Status),
            "followUp" => q.OrderBy(v => v.FollowUps.Where(f => f.Status == "Pending").Min(f => (DateTime?)f.DueDate) ?? DateTime.MaxValue),
            "-followUp" => q.OrderByDescending(v => v.FollowUps.Where(f => f.Status == "Pending").Min(f => (DateTime?)f.DueDate) ?? DateTime.MinValue),
            _ => q.OrderByDescending(v => v.VisitedAt)
        };
        var items = await Project(ordered.ThenByDescending(v => v.Id).Skip(query.Skip).Take(query.PageSize)).ToListAsync(ct);
        return PagedResult<VisitorListItemDto>.Create(items, total, query.Page, query.PageSize);
    }

    public async Task<VisitorDetailDto> GetAsync(int id, CancellationToken ct)
    {
        var item = await Project(Scoped().AsNoTracking().Where(v => v.Id == id)).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Visitor", id);
        var visits = await Scoped().AsNoTracking().Where(v => v.VisitorId == item.VisitorId).OrderByDescending(v => v.VisitedAt)
            .Select(v => new VisitorVisitSummaryDto(v.Id, v.Property!.Title, v.VisitedAt, v.Status, v.Purpose, v.EntrySource, v.AssignedAgent != null ? v.AssignedAgent.FullName : null))
            .ToListAsync(ct);
        var history = await db.VisitorStatusHistory.AsNoTracking().Where(h => h.VisitId == id).OrderByDescending(h => h.CreatedDate).ThenByDescending(h => h.Id)
            .Select(h => new VisitorStatusHistoryDto(h.Id, h.FromStatus, h.ToStatus, h.Note, h.ChangedByName, h.CreatedDate)).ToListAsync(ct);
        var followUps = await db.VisitorFollowUps.AsNoTracking().Where(f => f.VisitId == id).OrderBy(f => f.Status == "Pending" ? 0 : 1).ThenBy(f => f.DueDate)
            .Select(f => new VisitorFollowUpDto(f.Id, f.DueDate, f.FollowUpType, f.Notes, f.Status, f.Outcome, f.CompletedDate, f.AssignedAgent != null ? f.AssignedAgent.FullName : null))
            .ToListAsync(ct);
        var deals = item.CustomerId is { } cid
            ? await db.Deals.AsNoTracking().Where(d => d.CustomerId == cid).OrderByDescending(d => d.ClosedDate)
                .Select(d => new VisitorDealOptionDto(d.Id, d.Property != null ? d.Property.Title : "", d.DealValue, d.ClosedDate)).ToListAsync(ct)
            : [];
        var consent = await db.VisitorVisits.AsNoTracking().Where(v => v.Id == id).Select(v => v.ConsentAt).FirstAsync(ct);
        return new VisitorDetailDto(item, visits, history, followUps, deals, consent);
    }

    public async Task<VisitorListItemDto> CreateAsync(VisitorUpsertDto dto, CancellationToken ct)
    {
        Guard.Against(!await db.Properties.AnyAsync(p => p.Id == dto.PropertyId, ct), nameof(dto.PropertyId), "Select a property.");
        if (dto.AssignedAgentId is { } a) await RequireAgentAsync(a, ct);
        var input = new VisitInput(dto.PropertyId, null, "Manual", dto.FullName, dto.Mobile, dto.Email, dto.City, dto.InterestedType, dto.Configuration,
            dto.BudgetRange, dto.Purpose, dto.ReferenceSource, dto.Remarks, dto.SubmissionId is { } s && s != Guid.Empty ? s : Guid.NewGuid(), null,
            dto.AssignedAgentId ?? (currentUser.IsAgent ? currentUser.AgentId : null));
        var (visit, _, _, duplicate) = await RecordVisitAsync(input, ct);
        if (duplicate && dto.SubmissionId is null)
            throw new ConflictException("This visitor was already registered at this property in the last 30 minutes. Open the existing entry instead.");
        return (await GetAsync(visit.Id, ct)).Visit;
    }

    public Task<VisitorListItemDto> UpdateAsync(int id, VisitorUpsertDto dto, CancellationToken ct)
    {
        var phone = CustomerService.NormalizePhone(dto.Mobile ?? "");
        Guard.Against(phone.Length != 10 || phone[0] is < '6' or > '9', "mobile", "Enter a valid 10-digit Indian mobile number.");
        return exclusive.RunAsync($"visitor-phone:{phone}", async () =>
        {
            var visit = await Scoped().Include(v => v.Visitor).FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Visitor", id);
            var visitor = visit.Visitor!;
            if (visitor.NormalizedPhone != phone)
            {
                if (await db.Visitors.AnyAsync(v => v.NormalizedPhone == phone && v.Id != visitor.Id, ct))
                    throw new ConflictException("Another visitor already uses this mobile number.");
                Guard.Against(visitor.CustomerId != null, "mobile", "This visitor is linked to a customer. Change the number on the customer profile instead.");
                visitor.NormalizedPhone = phone;
                visitor.Phone = Clean(dto.Mobile, 20)!;
            }
            if (dto.PropertyId != visit.PropertyId)
            {
                Guard.Against(!await db.Properties.AnyAsync(p => p.Id == dto.PropertyId, ct), nameof(dto.PropertyId), "Select a property.");
                visit.PropertyId = dto.PropertyId;
            }
            visitor.FullName = Clean(dto.FullName, 100) ?? visitor.FullName;
            visitor.Email = Clean(dto.Email, 150);
            visitor.City = Clean(dto.City, 80);
            visitor.ModifiedDate = DateTime.UtcNow;
            visit.InterestedType = OneOf(dto.InterestedType, VisitPropertyTypes.All, "interestedType");
            visit.Configuration = Clean(dto.Configuration, 30);
            visit.BudgetRange = Clean(dto.BudgetRange, 40);
            visit.Purpose = OneOf(dto.Purpose, VisitPurposes.All, "purpose") ?? visit.Purpose;
            visit.ReferenceSource = OneOf(dto.ReferenceSource, VisitReferenceSources.All, "referenceSource") ?? visit.ReferenceSource;
            visit.Remarks = Clean(dto.Remarks, 1000);
            if (dto.AssignedAgentId != visit.AssignedAgentId && CanAssign())
            {
                if (dto.AssignedAgentId is { } a) await RequireAgentAsync(a, ct);
                visit.AssignedAgentId = dto.AssignedAgentId;
            }
            visit.ModifiedDate = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await audit.LogAsync("Updated", "Visitor", id, $"{visitor.VisitorCode} {visitor.FullName}: visit details updated.", ct);
            return (await GetAsync(id, ct)).Visit;
        }, ct);
    }

    // ---------------------------------------------------------------- Workflow

    public async Task<VisitorListItemDto> AssignAsync(int id, int? agentId, CancellationToken ct)
    {
        Guard.Against(!CanAssign(), "agentId", "Only an administrator or sales manager can reassign visitors.");
        var visit = await Scoped().Include(v => v.Visitor).FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Visitor", id);
        string? name = null;
        if (agentId is { } a) name = await RequireAgentAsync(a, ct);
        visit.AssignedAgentId = agentId;
        visit.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Assigned", "Visitor", id, $"{visit.Visitor!.VisitorCode} {visit.Visitor.FullName}: assigned to {name ?? "nobody"}.", ct);
        return (await GetAsync(id, ct)).Visit;
    }

    public async Task<VisitorListItemDto> ChangeStatusAsync(int id, VisitorStatusDto dto, CancellationToken ct)
    {
        var status = OneOf(dto.Status, VisitorStatuses.All, "status")!;
        var visit = await Scoped().Include(v => v.Visitor).FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Visitor", id);
        Guard.Against(visit.Status == status && status != VisitorStatuses.BookingConfirmed, "status", "The visit already has this status.");
        var now = DateTime.UtcNow;
        if (status == VisitorStatuses.BookingConfirmed)
        {
            // A booking is never created here: staff must first close the deal through the lead's Convert action.
            Guard.Against(visit.Visitor!.CustomerId is null, "dealId", "Convert the visitor to a customer and close the deal from the lead first.");
            Guard.Against(dto.DealId is null, "dealId", "Select the confirmed booking (closed deal) for this visitor.");
            var deal = await db.Deals.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dto.DealId && d.CustomerId == visit.Visitor.CustomerId, ct);
            Guard.Against(deal is null, "dealId", "That booking does not belong to this visitor.");
            visit.DealId = deal!.Id;
            if (deal.LeadId != 0 && visit.LeadId is null) visit.LeadId = deal.LeadId;
        }
        else if (visit.Status == VisitorStatuses.BookingConfirmed) visit.DealId = null;
        if (status == VisitorStatuses.CheckedIn) visit.CheckedInAt ??= now;
        if (status is VisitorStatuses.PropertyShown or VisitorStatuses.Interested or VisitorStatuses.Negotiation) visit.CheckedInAt ??= now;
        if (status == VisitorStatuses.CheckedOut)
        {
            Guard.Against(visit.CheckedOutAt.HasValue, "status", "This visitor has already checked out.");
            visit.CheckedInAt ??= visit.VisitedAt;
            visit.CheckedOutAt = now;
        }
        var from = visit.Status;
        visit.Status = status;
        visit.ModifiedDate = now;
        db.VisitorStatusHistory.Add(new VisitorStatusChange
        {
            VisitId = id, FromStatus = from, ToStatus = status, Note = Clean(dto.Note, 500), ChangedByUserId = currentUser.UserId, ChangedByName = ActorName()
        });
        if (visit.LeadId is { } leadId && status is VisitorStatuses.CheckedOut or VisitorStatuses.Interested or VisitorStatuses.NotInterested or VisitorStatuses.BookingConfirmed)
            db.LeadActivities.Add(new LeadActivity
            {
                LeadId = leadId, ActivityType = LeadActivityType.SiteVisit, CreatedByUserId = currentUser.UserId,
                Description = $"Walk-in visit {visit.Visitor!.VisitorCode}: {StatusLabel(status)}{(string.IsNullOrWhiteSpace(dto.Note) ? "" : $" — {dto.Note.Trim()}")}"
            });
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("StatusChanged", "Visitor", id, $"{visit.Visitor!.VisitorCode} {visit.Visitor.FullName}: {StatusLabel(from)} → {StatusLabel(status)}.", ct);
        return (await GetAsync(id, ct)).Visit;
    }

    public async Task<VisitorFollowUpDto> AddFollowUpAsync(int id, VisitorFollowUpCreateDto dto, CancellationToken ct)
    {
        var visit = await Scoped().Include(v => v.Visitor).FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Visitor", id);
        Guard.Against(dto.DueDate < DateTime.UtcNow.AddMinutes(-5), nameof(dto.DueDate), "Choose a future date and time.");
        Guard.Against(dto.DueDate > DateTime.UtcNow.AddYears(1), nameof(dto.DueDate), "Choose a date within the next year.");
        var type = OneOf(dto.FollowUpType, ["Call", "WhatsApp", "Email", "Meeting"], "followUpType") ?? "Call";
        var f = new VisitorFollowUp
        {
            VisitId = id, DueDate = dto.DueDate, FollowUpType = type, Notes = Clean(dto.Notes, 1000), Status = "Pending",
            AssignedAgentId = visit.AssignedAgentId ?? currentUser.AgentId, CreatedByUserId = currentUser.UserId
        };
        db.VisitorFollowUps.Add(f);
        if (visit.Status is not (VisitorStatuses.BookingConfirmed or VisitorStatuses.Cancelled or VisitorStatuses.Negotiation or VisitorStatuses.FollowUpRequired))
        {
            db.VisitorStatusHistory.Add(new VisitorStatusChange
            {
                VisitId = id, FromStatus = visit.Status, ToStatus = VisitorStatuses.FollowUpRequired, ChangedByUserId = currentUser.UserId, ChangedByName = ActorName(),
                Note = $"Follow-up scheduled for {CrmSync.Fmt(dto.DueDate)}."
            });
            if (visit.Status == VisitorStatuses.CheckedIn || VisitorStatuses.OnSite.Contains(visit.Status)) visit.CheckedInAt ??= visit.VisitedAt;
            visit.Status = VisitorStatuses.FollowUpRequired;
            visit.ModifiedDate = DateTime.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("FollowUp", "Visitor", id, $"{visit.Visitor!.VisitorCode} {visit.Visitor.FullName}: {type} follow-up scheduled for {CrmSync.Fmt(dto.DueDate)}.", ct);
        return new VisitorFollowUpDto(f.Id, f.DueDate, f.FollowUpType, f.Notes, f.Status, null, null, null);
    }

    public async Task CloseFollowUpAsync(int id, int followUpId, bool completed, string? outcome, CancellationToken ct)
    {
        _ = await Scoped().AnyAsync(v => v.Id == id, ct) ? 0 : throw new NotFoundException("Visitor", id);
        var f = await db.VisitorFollowUps.FirstOrDefaultAsync(x => x.Id == followUpId && x.VisitId == id, ct) ?? throw new NotFoundException("Follow-up", followUpId);
        Guard.Against(f.Status != "Pending", "status", "This follow-up is already closed.");
        f.Status = completed ? "Completed" : "Cancelled";
        f.Outcome = Clean(outcome, 1000);
        f.CompletedDate = DateTime.UtcNow;
        f.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("FollowUp", "Visitor", id, $"Follow-up #{followUpId} {f.Status.ToLowerInvariant()}.", ct);
    }

    /// <summary>Archives (soft-deletes) a visit. History stays in the database for audit.</summary>
    public async Task ArchiveAsync(int id, CancellationToken ct)
    {
        RequireAdmin();
        var visit = await db.VisitorVisits.Include(v => v.Visitor).FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Visitor", id);
        visit.IsDeleted = true;
        visit.DeletedDate = DateTime.UtcNow;
        var pending = await db.VisitorFollowUps.Where(f => f.VisitId == id && f.Status == "Pending").ToListAsync(ct);
        foreach (var f in pending) { f.Status = "Cancelled"; f.Outcome = "Visit archived"; f.CompletedDate = DateTime.UtcNow; }
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Archived", "Visitor", id, $"{visit.Visitor?.VisitorCode} {visit.Visitor?.FullName}: visit archived.", ct);
    }

    // ---------------------------------------------------------------- CRM conversion

    /// <summary>Links the visitor to the customer with the same mobile number, or creates one. Never creates duplicates.</summary>
    public async Task<VisitorConvertResult> ConvertToCustomerAsync(int id, CancellationToken ct)
    {
        var visit = await Scoped().AsNoTracking().Include(v => v.Visitor).FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Visitor", id);
        return await exclusive.RunAsync($"visitor-phone:{visit.Visitor!.NormalizedPhone}", async () =>
        {
            var (customer, created) = await EnsureCustomerAsync(id, ct);
            return new VisitorConvertResult(customer.Id, null, null, created,
                created ? $"Customer {customer.FullName} created." : $"Linked to the existing customer {customer.FullName} (same mobile number).");
        }, ct);
    }

    /// <summary>Links the visit to the customer's open lead for this property, or creates a lead. Never a second open lead.</summary>
    public async Task<VisitorConvertResult> ConvertToLeadAsync(int id, CancellationToken ct)
    {
        var probe = await Scoped().AsNoTracking().Include(v => v.Visitor).FirstOrDefaultAsync(v => v.Id == id, ct) ?? throw new NotFoundException("Visitor", id);
        return await exclusive.RunAsync($"visitor-phone:{probe.Visitor!.NormalizedPhone}", async () =>
        {
            var (customer, customerCreated) = await EnsureCustomerAsync(id, ct);
            var visit = await db.VisitorVisits.Include(v => v.Visitor).Include(v => v.Property).FirstAsync(v => v.Id == id, ct);
            if (visit.LeadId is { } existingId && await db.Leads.FirstOrDefaultAsync(l => l.Id == existingId, ct) is { } linked)
                return new VisitorConvertResult(customer.Id, linked.Id, linked.LeadCode, false, $"Already linked to lead {linked.LeadCode}.");

            var property = visit.Property!;
            var open = await db.Leads.Where(l => l.CustomerId == customer.Id && l.Status != LeadStatus.Converted && l.Status != LeadStatus.Lost
                                                 && (l.PropertyId == property.Id || l.PropertyId == null))
                .OrderByDescending(l => l.PropertyId == property.Id).ThenByDescending(l => l.CreatedDate).FirstOrDefaultAsync(ct);
            var created = open is null;
            var lead = open ?? new Lead
            {
                CustomerId = customer.Id, PropertyId = property.Id, Requirement = Clean($"Walk-in visit · {property.Title}", 500)!,
                Notes = BuildLeadNotes(visit), Purpose = property.Purpose, PropertyType = MapType(visit.InterestedType) ?? property.PropertyType,
                Bhk = ParseBhk(visit.Configuration) ?? property.Bhk, PreferredLocation = null, Source = MapSource(visit.ReferenceSource),
                Priority = LeadPriority.High, Status = LeadStatus.SiteVisit, AssignedAgentId = visit.AssignedAgentId ?? property.AgentId ?? customer.AssignedAgentId,
                StatusChangedDate = DateTime.UtcNow, LeadCode = $"TMP-{Guid.NewGuid():N}"[..20]
            };
            if (created)
            {
                db.Leads.Add(lead);
                await db.SaveChangesAsync(ct);
                lead.LeadCode = $"LD-{lead.Id:00000}";
                db.LeadActivities.Add(new LeadActivity
                {
                    LeadId = lead.Id, ActivityType = LeadActivityType.Created, CreatedByUserId = currentUser.UserId,
                    Description = $"Lead created from walk-in visitor {visit.Visitor!.VisitorCode} ({EntryLabel(visit.EntrySource)}, source: {SourceLabel(visit.ReferenceSource)})."
                });
            }
            db.LeadActivities.Add(new LeadActivity
            {
                LeadId = lead.Id, ActivityType = LeadActivityType.SiteVisit, CreatedByUserId = currentUser.UserId,
                Description = $"Visited {property.Title} on {CrmSync.Fmt(visit.VisitedAt)} (visitor {visit.Visitor!.VisitorCode})."
            });
            visit.LeadId = lead.Id;
            visit.ModifiedDate = DateTime.UtcNow;
            customer.LastActivityDate = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await CrmSync.RefreshLeadsAsync(db, [lead.Id], ct);
            await audit.LogAsync(created ? "Created" : "Linked", nameof(Lead), lead.Id,
                $"{lead.LeadCode} ({customer.FullName}): {(created ? "lead created" : "linked")} from walk-in visitor {visit.Visitor.VisitorCode}.", ct);
            var msg = created ? $"Lead {lead.LeadCode} created{(customerCreated ? " with a new customer" : "")}." : $"Linked to the existing open lead {lead.LeadCode}.";
            return new VisitorConvertResult(customer.Id, lead.Id, lead.LeadCode, created, msg);
        }, ct);
    }

    private async Task<(Customer Customer, bool Created)> EnsureCustomerAsync(int visitId, CancellationToken ct)
    {
        var visit = await db.VisitorVisits.Include(v => v.Visitor).Include(v => v.Property).FirstAsync(v => v.Id == visitId, ct);
        var visitor = visit.Visitor!;
        if (visitor.CustomerId is { } cid && await db.Customers.FirstOrDefaultAsync(c => c.Id == cid, ct) is { } linked) return (linked, false);
        var existing = await CustomerService.FindByPhoneAsync(db, visitor.NormalizedPhone, ct);
        var created = existing is null;
        var customer = existing ?? new Customer
        {
            FullName = visitor.FullName, Phone = visitor.Phone, Email = visitor.Email, City = visitor.City, CustomerType = CustomerType.Buyer,
            Source = MapSource(visit.ReferenceSource), AssignedAgentId = visit.AssignedAgentId ?? visit.Property?.AgentId,
            PreferredBhk = ParseBhk(visit.Configuration), PreferredPropertyTypes = MapType(visit.InterestedType)?.ToString(),
            Requirement = $"Walk-in visitor at {visit.Property?.Title}", Notes = $"Created from walk-in visitor {visitor.VisitorCode} ({SourceLabel(visit.ReferenceSource)})."
        };
        if (created)
        {
            db.Customers.Add(customer);
        }
        customer.LastActivityDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        visitor.CustomerId = customer.Id;
        visitor.ModifiedDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(created ? "Created" : "Linked", nameof(Customer), customer.Id,
            $"Customer {customer.FullName} {(created ? "created" : "linked")} from walk-in visitor {visitor.VisitorCode}.", ct);
        return (customer, created);
    }

    // ---------------------------------------------------------------- Dashboard & export

    public async Task<VisitorDashboardDto> DashboardAsync(DateTime? from, DateTime? to, CancellationToken ct)
    {
        var todayStart = BusinessTime.TodayStartUtc();
        var localToday = BusinessTime.ToLocal(DateTime.UtcNow).Date;
        var weekStart = todayStart.AddDays(-(((int)localToday.DayOfWeek + 6) % 7)); // Monday
        var monthStart = todayStart.AddDays(-(localToday.Day - 1));
        var periodFrom = from ?? monthStart;
        var periodTo = to.HasValue ? DateRange.EndExclusive(to.Value) : DateTime.UtcNow.AddMinutes(1);
        var all = Scoped().AsNoTracking();

        var today = await all.CountAsync(v => v.VisitedAt >= todayStart, ct);
        var yesterday = await all.CountAsync(v => v.VisitedAt >= todayStart.AddDays(-1) && v.VisitedAt < todayStart, ct);
        var week = await all.CountAsync(v => v.VisitedAt >= weekStart, ct);
        var month = await all.CountAsync(v => v.VisitedAt >= monthStart, ct);
        var onSite = await all.CountAsync(v => v.VisitedAt >= todayStart && v.CheckedOutAt == null && VisitorStatuses.OnSite.Contains(v.Status), ct);

        var period = all.Where(v => v.VisitedAt >= periodFrom && v.VisitedAt < periodTo);
        var periodCount = await period.CountAsync(ct);
        var interested = await period.CountAsync(v => VisitorStatuses.Interest.Contains(v.Status), ct);
        var repeat = await period.CountAsync(v => db.VisitorVisits.Any(o => o.VisitorId == v.VisitorId && o.VisitedAt < v.VisitedAt), ct);
        var converted = await period.CountAsync(v => v.LeadId != null, ct);
        var bookings = await period.CountAsync(v => v.Status == VisitorStatuses.BookingConfirmed && v.DealId != null, ct);
        var now = DateTime.UtcNow;
        var pendingFollow = await all.SelectMany(v => v.FollowUps).CountAsync(f => f.Status == "Pending", ct);
        var overdueFollow = await all.SelectMany(v => v.FollowUps).CountAsync(f => f.Status == "Pending" && f.DueDate < now, ct);

        // Daily (last 14 days) and monthly (last 6 months) trends, grouped in business time.
        var dailyFrom = todayStart.AddDays(-13);
        var dailyTimes = await all.Where(v => v.VisitedAt >= dailyFrom).Select(v => v.VisitedAt).ToListAsync(ct);
        var daily = Enumerable.Range(0, 14).Select(i => localToday.AddDays(i - 13))
            .Select(d => new CountPoint(d.Day == 1 || d == localToday.AddDays(-13) ? d.ToString("d MMM") : d.Day.ToString(), dailyTimes.Count(t => BusinessTime.ToLocal(t).Date == d))).ToList();
        var firstMonth = new DateTime(localToday.Year, localToday.Month, 1).AddMonths(-5);
        var monthlyFrom = todayStart.AddDays(-(localToday - firstMonth).TotalDays);
        var monthlyTimes = await all.Where(v => v.VisitedAt >= monthlyFrom).Select(v => v.VisitedAt).ToListAsync(ct);
        var monthly = Enumerable.Range(0, 6).Select(i => firstMonth.AddMonths(i))
            .Select(m => new CountPoint(m.ToString("MMM yy"), monthlyTimes.Count(t => { var l = BusinessTime.ToLocal(t); return l.Year == m.Year && l.Month == m.Month; }))).ToList();

        var byProperty = (await period.GroupBy(v => v.Property!.Title).Select(g => new { g.Key, C = g.Count() }).OrderByDescending(x => x.C).Take(8).ToListAsync(ct))
            .Select(x => new CountPoint(x.Key, x.C)).ToList();
        var bySource = (await period.GroupBy(v => v.ReferenceSource).Select(g => new { g.Key, C = g.Count() }).OrderByDescending(x => x.C).ToListAsync(ct))
            .Select(x => new CountPoint(SourceLabel(x.Key), x.C)).ToList();
        var byStatus = (await period.GroupBy(v => v.Status).Select(g => new { g.Key, C = g.Count() }).ToListAsync(ct))
            .OrderBy(x => Array.IndexOf(VisitorStatuses.All, x.Key)).Select(x => new CountPoint(StatusLabel(x.Key), x.C)).ToList();
        var byAgent = (await period.GroupBy(v => v.AssignedAgent != null ? v.AssignedAgent.FullName : "Unassigned")
                .Select(g => new
                {
                    g.Key, C = g.Count(), I = g.Count(v => VisitorStatuses.Interest.Contains(v.Status)), B = g.Count(v => v.Status == VisitorStatuses.BookingConfirmed)
                }).OrderByDescending(x => x.C).Take(10).ToListAsync(ct))
            .Select(x => new VisitorAgentPerformanceDto(x.Key, x.C, x.I, x.B)).ToList();

        var rate = periodCount == 0 ? 0 : Math.Round(bookings * 100m / periodCount, 1);
        return new VisitorDashboardDto(today, yesterday, week, month, interested, repeat, pendingFollow, overdueFollow, converted, bookings, rate, onSite,
            daily, monthly, byProperty, bySource, byStatus, byAgent);
    }

    public async Task<(byte[] Content, string FileName)> ExportCsvAsync(VisitorQuery query, CancellationToken ct)
    {
        var q = Filter(query).OrderByDescending(v => v.VisitedAt);
        var rows = await Project(q.Take(10_000)).ToListAsync(ct);
        var sb = new StringBuilder();
        string[] head = ["Visitor ID", "Name", "Mobile", "Email", "City", "Property", "Visit date/time", "Interested type", "Configuration", "Budget",
            "Purpose", "Reference source", "Entry", "Status", "Checked in", "Checked out", "Sales executive", "Next follow-up", "Lead", "Visits", "Remarks"];
        sb.AppendLine(string.Join(",", head.Select(Csv)));
        static string D(DateTime? d) => d.HasValue ? BusinessTime.ToLocal(d.Value).ToString("dd-MMM-yyyy HH:mm") : "";
        foreach (var r in rows)
            sb.AppendLine(string.Join(",", new[]
            {
                r.VisitorCode, r.FullName, r.Phone, r.Email ?? "", r.City ?? "", r.PropertyTitle, D(r.VisitedAt), r.InterestedType ?? "", r.Configuration ?? "",
                r.BudgetRange ?? "", PurposeLabel(r.Purpose), SourceLabel(r.ReferenceSource), EntryLabel(r.EntrySource), StatusLabel(r.Status), D(r.CheckedInAt),
                D(r.CheckedOutAt), r.AssignedAgentName ?? "", D(r.NextFollowUpDate), r.LeadCode ?? "", r.VisitCount.ToString(), r.Remarks ?? ""
            }.Select(Csv)));
        await audit.LogAsync("Exported", "Visitor", null, $"Visitor list exported ({rows.Count} rows).", ct);
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return (bytes, $"visitors-{BusinessTime.ToLocal(DateTime.UtcNow):yyyyMMdd-HHmm}.csv");
    }

    // ---------------------------------------------------------------- Helpers

    private void RequireAdmin()
    {
        if (!currentUser.IsAdmin) throw new ForbiddenException("Only an administrator can manage property QR codes and archive visitors.");
    }

    private bool CanAssign() => currentUser.IsAdmin || currentUser.IsSales;

    private async Task<string> RequireAgentAsync(int agentId, CancellationToken ct) =>
        await db.Agents.Where(a => a.Id == agentId && a.IsActive).Select(a => a.FullName).FirstOrDefaultAsync(ct)
        ?? throw new ValidationException("agentId", "Select an active sales executive.");

    private string ActorName() => string.IsNullOrWhiteSpace(currentUser.UserName) ? "Staff" : currentUser.UserName!;

    /// <summary>Trims, strips control characters and caps the length. Angular escapes output, so no HTML encoding is stored.</summary>
    private static string? Clean(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var s = new string(value.Where(c => !char.IsControl(c) || c is '\n').ToArray()).Trim();
        if (s.Length == 0) return null;
        return s.Length > max ? s[..max] : s;
    }

    private static string? OneOf(string? value, string[] allowed, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var match = allowed.FirstOrDefault(a => string.Equals(a, value.Trim(), StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ValidationException(field, "Choose one of the listed options.");
    }

    private static int? ParseBhk(string? configuration)
    {
        var m = Regex.Match(configuration ?? "", @"(\d)\s*(BHK|RK)?", RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, out var b) && b is >= 1 and <= 10 ? b : null;
    }

    private static PropertyType? MapType(string? t) => t switch
    {
        "Flat" => PropertyType.Apartment, "Villa" => PropertyType.Villa, "Shop" => PropertyType.Shop, "Office" => PropertyType.Office, "Plot" => PropertyType.Plot, _ => null
    };

    private static LeadSource MapSource(string s) => s switch
    {
        "WalkIn" => LeadSource.Direct, "Website" => LeadSource.Website, "Referral" => LeadSource.Referral, "Broker" => LeadSource.Referral, _ => LeadSource.Other
    };

    private static string BuildLeadNotes(VisitorVisit v)
    {
        var parts = new List<string> { $"Walk-in visitor {v.Visitor?.VisitorCode} — source: {SourceLabel(v.ReferenceSource)}, purpose: {PurposeLabel(v.Purpose)}" };
        if (!string.IsNullOrEmpty(v.Configuration)) parts.Add($"Configuration: {v.Configuration}");
        if (!string.IsNullOrEmpty(v.BudgetRange)) parts.Add($"Budget: {v.BudgetRange}");
        if (!string.IsNullOrEmpty(v.Remarks)) parts.Add($"Remarks: {v.Remarks}");
        var text = string.Join(". ", parts);
        return text.Length > 2000 ? text[..2000] : text;
    }

    public static string StatusLabel(string s) => s switch
    {
        "CheckedIn" => "Checked In", "PropertyShown" => "Property Shown", "NotInterested" => "Not Interested", "FollowUpRequired" => "Follow-up Required",
        "BookingConfirmed" => "Booking Confirmed", "CheckedOut" => "Checked Out", _ => s
    };

    public static string SourceLabel(string s) => s switch { "WalkIn" => "Walk-in", "SocialMedia" => "Social Media", _ => s };
    public static string PurposeLabel(string s) => s switch { "NewInquiry" => "New Inquiry", "PropertyVisit" => "Property Visit", "RepeatVisit" => "Repeat Visit", _ => s };
    private static string EntryLabel(string s) => s == "QR" ? "QR self-registration" : "added by staff";

    private static string Csv(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value; // formula-injection guard for Excel
        return value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r') ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }
}
