using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Application.Services;

/// <summary>
/// Super Admin operations: organizations, subscription periods, payments, plans and platform settings. Every method is
/// reached only through endpoints with the SuperAdmin policy, and every change is written to SubscriptionAuditLog.
/// Dates come from <see cref="IClock"/> (server time, India calendar), never from the browser.
/// </summary>
public class PlatformService(
    IAppDbContext db, IClock clock, ISubscriptionAccess access, IPasswordService passwords, ISessionGuard sessions,
    IExclusiveLock exclusive, ICurrentUser currentUser, IAuditService audit)
{
    private const string CreateLock = "organization-create";
    private static string OrgLock(int id) => $"organization:{id}";

    // ───────────────────────── Directory and dashboard ─────────────────────────

    private sealed record Money(decimal Billed, decimal Verified, decimal Pending);

    private async Task<List<OrganizationRowDto>> RowsAsync(CancellationToken ct)
    {
        var today = clock.Today;
        var orgs = await db.Organizations.AsNoTracking().Include(o => o.Plan).Where(o => !o.IsInternal).ToListAsync(ct);
        var billed = await db.OrganizationSubscriptions.AsNoTracking().Where(s => s.Status == "Active")
            .GroupBy(s => s.OrganizationId).Select(g => new { g.Key, Sum = g.Sum(s => s.FinalAmount) }).ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
        var paid = await db.SubscriptionPayments.AsNoTracking().Where(p => p.Status != PaymentStatuses.Rejected)
            .GroupBy(p => new { p.OrganizationId, p.Status }).Select(g => new { g.Key.OrganizationId, g.Key.Status, Sum = g.Sum(p => p.Amount) }).ToListAsync(ct);
        return orgs.Select(o =>
        {
            var b = billed.GetValueOrDefault(o.Id);
            var v = paid.Where(p => p.OrganizationId == o.Id && p.Status == PaymentStatuses.Verified).Sum(p => p.Sum);
            var pe = paid.Where(p => p.OrganizationId == o.Id && p.Status == PaymentStatuses.Pending).Sum(p => p.Sum);
            return Row(o, today, new Money(b, v, pe));
        }).ToList();
    }

    private static OrganizationRowDto Row(Organization o, DateOnly today, Money m)
    {
        var state = SubscriptionRules.State(o.Status, o.IsInternal, o.SubscriptionEndDate, today);
        int? remaining = o.SubscriptionEndDate is { } end ? SubscriptionRules.RemainingDays(end, today) : null;
        return new OrganizationRowDto(o.Id, o.Name, o.OrganizationType, o.AdminName, o.Email, o.Mobile, o.City, o.PlanId, o.Plan?.Name,
            o.SubscriptionStartDate, o.SubscriptionEndDate, remaining, state, o.Status, m.Billed, m.Verified, m.Pending,
            Math.Max(0, m.Billed - m.Verified), o.Plan?.IsTrial == true, o.IsInternal, o.RegistrationSource, o.CreatedDate);
    }

    private static bool Matches(OrganizationRowDto r, string? card) => card switch
    {
        null or "" or "all" => true,
        "builders" => r.OrganizationType is OrganizationTypes.Builder or OrganizationTypes.Developer,
        "brokers" => r.OrganizationType == OrganizationTypes.Broker,
        "pending" => r.Status == OrganizationStatuses.PendingApproval,
        "trial" => r.State == AccessStates.Active && r.IsTrial,
        "paid" => r.State == AccessStates.Active && !r.IsTrial,
        "expiring15" => r.State == AccessStates.Active && r.RemainingDays is >= 0 and <= 15,
        "expiring7" => r.State == AccessStates.Active && r.RemainingDays is >= 0 and <= 7,
        "expiringToday" => r.State == AccessStates.Active && r.RemainingDays == 0,
        "expired" => r.State == AccessStates.Expired,
        "suspended" => r.Status == OrganizationStatuses.Suspended,
        "outstanding" => r.OutstandingAmount > 0,
        _ => true
    };

    public async Task<PlatformSummaryDto> SummaryAsync(CancellationToken ct)
    {
        var rows = await RowsAsync(ct);
        var today = clock.Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var verified = db.SubscriptionPayments.AsNoTracking().Where(p => p.Status == PaymentStatuses.Verified);
        var total = await verified.SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        var month = await verified.Where(p => p.PaidOn >= monthStart && p.PaidOn <= today).SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
        return new PlatformSummaryDto(
            rows.Count, rows.Count(r => Matches(r, "builders")), rows.Count(r => Matches(r, "brokers")), rows.Count(r => Matches(r, "pending")),
            rows.Count(r => Matches(r, "trial")), rows.Count(r => Matches(r, "paid")), rows.Count(r => Matches(r, "expiring15")),
            rows.Count(r => Matches(r, "expiring7")), rows.Count(r => Matches(r, "expiringToday")), rows.Count(r => Matches(r, "expired")),
            rows.Count(r => Matches(r, "suspended")), total, month, rows.Sum(r => r.OutstandingAmount), today,
            rows.Where(r => Matches(r, "expiring15")).OrderBy(r => r.RemainingDays).Take(10).ToList(),
            rows.Where(r => Matches(r, "pending")).OrderBy(r => r.CreatedDate).Take(10).ToList());
    }

    public async Task<PagedResult<OrganizationRowDto>> ListAsync(OrganizationQuery q, CancellationToken ct)
    {
        IEnumerable<OrganizationRowDto> rows = (await RowsAsync(ct)).Where(r => Matches(r, q.Card));
        if (!string.IsNullOrWhiteSpace(q.Q))
        {
            var t = q.Q.Trim();
            rows = rows.Where(r => r.Name.Contains(t, StringComparison.OrdinalIgnoreCase) || r.AdminName.Contains(t, StringComparison.OrdinalIgnoreCase)
                                   || r.Email.Contains(t, StringComparison.OrdinalIgnoreCase) || r.Mobile.Contains(t) || (r.City ?? "").Contains(t, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(q.Type)) rows = rows.Where(r => r.OrganizationType == q.Type);
        if (!string.IsNullOrWhiteSpace(q.Status)) rows = rows.Where(r => r.State == q.Status || r.Status == q.Status);
        if (q.PlanId.HasValue) rows = rows.Where(r => r.PlanId == q.PlanId);
        if (q.ExpiryFrom.HasValue) rows = rows.Where(r => r.EndDate >= q.ExpiryFrom);
        if (q.ExpiryTo.HasValue) rows = rows.Where(r => r.EndDate <= q.ExpiryTo);
        rows = q.Sort switch
        {
            "name" => rows.OrderBy(r => r.Name),
            "expiry" => rows.OrderBy(r => r.EndDate ?? DateOnly.MaxValue),
            "-expiry" => rows.OrderByDescending(r => r.EndDate ?? DateOnly.MinValue),
            "outstanding" => rows.OrderByDescending(r => r.OutstandingAmount),
            _ => rows.OrderByDescending(r => r.CreatedDate)
        };
        var list = rows.ToList();
        return PagedResult<OrganizationRowDto>.Create(list.Skip(q.Skip).Take(q.PageSize).ToList(), list.Count, q.Page, q.PageSize);
    }

    public async Task<OrganizationDetailDto> GetAsync(int id, CancellationToken ct)
    {
        var o = await db.Organizations.AsNoTracking().Include(x => x.Plan).FirstOrDefaultAsync(x => x.Id == id && !x.IsInternal, ct)
                ?? throw new NotFoundException("Organization", id);
        var today = clock.Today;
        var terms = await TermsAsync(id, ct);
        var payments = await PaymentsAsync(id, ct);
        var money = new Money(terms.Where(t => t.Status == "Active").Sum(t => t.FinalAmount),
            payments.Where(p => p.Status == PaymentStatuses.Verified).Sum(p => p.Amount), payments.Where(p => p.Status == PaymentStatuses.Pending).Sum(p => p.Amount));
        var users = await db.Users.IgnoreTenant().AsNoTracking().Where(u => u.OrganizationId == id).ToListAsync(ct);
        var admin = users.Where(u => u.NormalizedEmail == o.Email.ToUpperInvariant()).Select(u => (int?)u.Id).FirstOrDefault();
        var plan = o.Plan;
        var history = await db.SubscriptionAudits.AsNoTracking().Where(a => a.OrganizationId == id).OrderByDescending(a => a.UpdatedAt).ThenByDescending(a => a.Id).Take(200)
            .Select(a => new SubscriptionAuditDto(a.Id, a.Action, a.PreviousPlan, a.NewPlan, a.PreviousExpiry, a.NewExpiry, a.PreviousStatus, a.NewStatus,
                a.SubscriptionAmount, a.DiscountAmount, a.PaymentAmount, a.PaymentReference, a.PaymentStatus, a.UpdatedByName, a.UpdatedAt, a.Remarks)).ToListAsync(ct);
        return new OrganizationDetailDto(Row(o, today, money), o.Address, o.GstNumber, o.ReraNumber, o.StatusReason, o.Remarks,
            PlanFeatures.Parse(o.FeatureOverrides ?? plan?.Features).OrderBy(f => Array.IndexOf(PlanFeatures.All, f)).ToList(), o.FeatureOverrides != null,
            new PlanLimitsDto(o.MaxPropertiesOverride ?? plan?.MaxProperties, o.MaxProjectsOverride ?? plan?.MaxProjects, o.MaxUsersOverride ?? plan?.MaxUsers, o.MaxAgentsOverride ?? plan?.MaxAgents),
            new PlanLimitsDto(o.MaxPropertiesOverride, o.MaxProjectsOverride, o.MaxUsersOverride, o.MaxAgentsOverride),
            o.PublicListingsAfterExpiry, o.ListingsVisible, o.TrialUsed, o.ExtraTrialAllowed, await UsageAsync(db, o, ct), terms, payments, history, admin, o.LeadId);
    }

    /// <summary>Records counted against plan limits (archived records excluded).</summary>
    public static async Task<UsageDto> UsageAsync(IAppDbContext db, Organization o, CancellationToken ct)
    {
        var props = await db.Properties.IgnoreTenant().CountAsync(p => p.OrganizationId == o.Id, ct);
        var users = await db.Users.IgnoreTenant().CountAsync(u => u.OrganizationId == o.Id && u.IsActive, ct);
        var agents = await db.Agents.IgnoreTenant().CountAsync(a => a.OrganizationId == o.Id && a.IsActive, ct);
        var plan = o.Plan;
        return new UsageDto(props, o.MaxPropertiesOverride ?? plan?.MaxProperties, users, o.MaxUsersOverride ?? plan?.MaxUsers,
            agents, o.MaxAgentsOverride ?? plan?.MaxAgents, o.MaxProjectsOverride ?? plan?.MaxProjects);
    }

    public async Task<List<SubscriptionTermDto>> TermsAsync(int orgId, CancellationToken ct)
    {
        var terms = await db.OrganizationSubscriptions.AsNoTracking().Where(s => s.OrganizationId == orgId).Include(s => s.Payments)
            .OrderByDescending(s => s.StartDate).ThenByDescending(s => s.Id).ToListAsync(ct);
        return terms.Select(s =>
        {
            var v = s.Payments.Where(p => p.Status == PaymentStatuses.Verified).Sum(p => p.Amount);
            var pe = s.Payments.Where(p => p.Status == PaymentStatuses.Pending).Sum(p => p.Amount);
            return new SubscriptionTermDto(s.Id, s.PlanId, s.PlanName, s.Action, s.StartDate, s.EndDate, s.Amount, s.DiscountAmount, s.FinalAmount,
                v, pe, Math.Max(0, s.FinalAmount - v), s.IsTrial, s.InvoiceNumber, s.Status, s.CreatedDate, s.Remarks);
        }).ToList();
    }

    public async Task<List<PaymentDto>> PaymentsAsync(int orgId, CancellationToken ct)
    {
        var rows = await db.SubscriptionPayments.AsNoTracking().Where(p => p.OrganizationId == orgId).Include(p => p.Subscription)
            .OrderByDescending(p => p.PaidOn).ThenByDescending(p => p.Id).ToListAsync(ct);
        var ids = rows.SelectMany(p => new[] { p.RecordedByUserId, p.VerifiedByUserId }).Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        var names = await db.Users.IgnoreTenant().AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return rows.Select(p => new PaymentDto(p.Id, p.SubscriptionId, p.Subscription?.InvoiceNumber ?? "", p.Amount, p.Method, p.Reference, p.PaidOn, p.Status,
            p.ReceiptNumber, p.RecordedByUserId is { } r ? names.GetValueOrDefault(r) : null, p.VerifiedByUserId is { } v ? names.GetValueOrDefault(v) : null,
            p.VerifiedAt, p.Remarks, p.CreatedDate)).ToList();
    }

    // ───────────────────────── Create, approve, suspend ─────────────────────────

    public Task<OrganizationDetailDto> CreateAsync(CreateOrganizationDto dto, CancellationToken ct) =>
        exclusive.RunAsync(CreateLock, async () =>
        {
            var type = ValidType(dto.OrganizationType);
            Guard.Against(dto.Status is not (OrganizationStatuses.Active or OrganizationStatuses.Suspended), "status", "Account status must be Active or Suspended.");
            PasswordPolicy.Validate(dto.TemporaryPassword, "temporaryPassword");
            var email = dto.Email.Trim().ToLowerInvariant();
            await EnsureUniqueAsync(dto.Name, dto.City, dto.Mobile, dto.GstNumber, email, ct);
            var org = new Organization
            {
                Name = dto.Name.Trim(), NormalizedName = SubscriptionRules.NormalizeName(dto.Name), OrganizationType = type, Status = dto.Status,
                AdminName = dto.AdminName.Trim(), Email = email, Mobile = dto.Mobile.Trim(), NormalizedMobile = SubscriptionRules.NormalizeMobile(dto.Mobile),
                Address = Clean(dto.Address), City = dto.City.Trim(), GstNumber = Clean(dto.GstNumber)?.ToUpperInvariant(), ReraNumber = Clean(dto.ReraNumber),
                RegistrationSource = "Admin", ApprovedAt = clock.UtcNow, ApprovedByUserId = currentUser.UserId, Remarks = Clean(dto.Remarks)
            };
            db.Organizations.Add(org);
            await db.SaveChangesAsync(ct);
            var adminRole = await db.Roles.FirstAsync(r => r.Name == RoleNames.Admin, ct);
            var user = new User
            {
                FullName = org.AdminName, Email = email, NormalizedEmail = email.ToUpperInvariant(), Phone = org.Mobile, RoleId = adminRole.Id,
                OrganizationId = org.Id, IsActive = true, MustChangePassword = true
            };
            user.PasswordHash = passwords.Hash(user, dto.TemporaryPassword);
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            await LogAsync(org, SubscriptionActions.Created, newStatus: org.Status, remarks: $"Organization created with administrator {email} (temporary password, change required at first sign-in).", ct: ct);
            if (dto.Subscription is { } sub)
            {
                sub.Action = "Assign";
                await ChangeCoreAsync(org, sub, ct);
            }
            await access.InvalidateAsync(org.Id, ct);
            await audit.LogAsync("OrganizationCreated", nameof(Organization), org.Id, $"{org.Name} ({org.OrganizationType}) created by Super Admin.", ct);
            return await GetAsync(org.Id, ct);
        }, ct);

    public Task<OrganizationDetailDto> ApproveAsync(int id, ApproveOrganizationDto dto, CancellationToken ct) =>
        exclusive.RunAsync(OrgLock(id), async () =>
        {
            var org = await LoadAsync(id, ct);
            Guard.Against(org.Status != OrganizationStatuses.PendingApproval, "status", "Only registrations waiting for approval can be approved.");
            var previous = org.Status;
            org.Status = OrganizationStatuses.Active;
            org.ApprovedAt = clock.UtcNow;
            org.ApprovedByUserId = currentUser.UserId;
            org.StatusReason = null;
            await db.SaveChangesAsync(ct);
            await LogAsync(org, SubscriptionActions.Approved, previousStatus: previous, newStatus: org.Status, remarks: Clean(dto.Remarks), ct: ct);
            if (dto.Subscription is { } sub)
            {
                sub.Action = "Assign";
                await ChangeCoreAsync(org, sub, ct);
            }
            await access.InvalidateAsync(id, ct);
            return await GetAsync(id, ct);
        }, ct);

    public Task<OrganizationDetailDto> RejectAsync(int id, string? reason, CancellationToken ct) =>
        SetStatusAsync(id, OrganizationStatuses.Rejected, [OrganizationStatuses.PendingApproval], SubscriptionActions.Rejected, reason, ct);

    public Task<OrganizationDetailDto> SuspendAsync(int id, string? reason, CancellationToken ct) =>
        SetStatusAsync(id, OrganizationStatuses.Suspended, [OrganizationStatuses.Active], SubscriptionActions.Suspended, reason, ct);

    public Task<OrganizationDetailDto> ReactivateAsync(int id, string? reason, CancellationToken ct) =>
        SetStatusAsync(id, OrganizationStatuses.Active, [OrganizationStatuses.Suspended, OrganizationStatuses.Rejected], SubscriptionActions.Reactivated, reason, ct);

    private Task<OrganizationDetailDto> SetStatusAsync(int id, string status, string[] allowedFrom, string action, string? reason, CancellationToken ct) =>
        exclusive.RunAsync(OrgLock(id), async () =>
        {
            var org = await LoadAsync(id, ct);
            Guard.Against(!allowedFrom.Contains(org.Status), "status", $"This organization is {Label(org.Status)}, so it cannot be {Label(status).ToLowerInvariant()} now.");
            if (status is OrganizationStatuses.Suspended or OrganizationStatuses.Rejected)
                Guard.Against(string.IsNullOrWhiteSpace(reason), "reason", "Enter a reason.");
            var previous = org.Status;
            org.Status = status;
            org.StatusReason = Clean(reason);
            await db.SaveChangesAsync(ct);
            // Suspension or rejection ends every open session of the organization at once.
            if (status != OrganizationStatuses.Active)
                foreach (var userId in await db.Users.IgnoreTenant().Where(u => u.OrganizationId == id).Select(u => u.Id).ToListAsync(ct))
                    await sessions.RevokeAllAsync(userId, ct);
            await LogAsync(org, action, previousStatus: previous, newStatus: status, remarks: Clean(reason), ct: ct);
            await access.InvalidateAsync(id, ct);
            await audit.LogAsync(action, nameof(Organization), id, $"{org.Name}: {Label(previous)} → {Label(status)}.", ct);
            return await GetAsync(id, ct);
        }, ct);

    public Task<OrganizationDetailDto> UpdateFeaturesAsync(int id, OrganizationFeaturesDto dto, CancellationToken ct) =>
        exclusive.RunAsync(OrgLock(id), async () =>
        {
            var org = await LoadAsync(id, ct);
            if (dto.Features is { } f)
            {
                var unknown = f.Where(x => !PlanFeatures.All.Contains(x)).ToList();
                Guard.Against(unknown.Count > 0, "features", $"Unknown module: {string.Join(", ", unknown)}.");
            }
            var before = $"modules: {org.FeatureOverrides ?? "plan"}; limits P{org.MaxPropertiesOverride}/U{org.MaxUsersOverride}/A{org.MaxAgentsOverride}/Pr{org.MaxProjectsOverride}; public after expiry: {org.PublicListingsAfterExpiry?.ToString() ?? "default"}";
            org.FeatureOverrides = dto.Features is null ? null : PlanFeatures.Join(dto.Features);
            org.MaxPropertiesOverride = dto.MaxProperties;
            org.MaxProjectsOverride = dto.MaxProjects;
            org.MaxUsersOverride = dto.MaxUsers;
            org.MaxAgentsOverride = dto.MaxAgents;
            org.PublicListingsAfterExpiry = dto.PublicListingsAfterExpiry;
            await db.SaveChangesAsync(ct);
            var after = $"modules: {org.FeatureOverrides ?? "plan"}; limits P{org.MaxPropertiesOverride}/U{org.MaxUsersOverride}/A{org.MaxAgentsOverride}/Pr{org.MaxProjectsOverride}; public after expiry: {org.PublicListingsAfterExpiry?.ToString() ?? "default"}";
            await LogAsync(org, SubscriptionActions.FeaturesChanged, remarks: $"Before — {before}. After — {after}.", ct: ct);
            await access.InvalidateAsync(id, ct);
            return await GetAsync(id, ct);
        }, ct);

    // ───────────────────────── Subscription periods ─────────────────────────

    public Task<OrganizationDetailDto> ChangeSubscriptionAsync(int id, AssignSubscriptionDto dto, CancellationToken ct) =>
        exclusive.RunAsync(OrgLock(id), async () =>
        {
            var org = await LoadAsync(id, ct);
            Guard.Against(org.Status is OrganizationStatuses.PendingApproval or OrganizationStatuses.Rejected, "status",
                "Approve the registration before assigning a subscription.");
            await ChangeCoreAsync(org, dto, ct);
            await access.InvalidateAsync(id, ct);
            return await GetAsync(id, ct);
        }, ct);

    private async Task ChangeCoreAsync(Organization org, AssignSubscriptionDto dto, CancellationToken ct)
    {
        Guard.Against(dto.RequestId == Guid.Empty, "requestId", "Missing request id. Refresh the page and try again.");
        if (await db.OrganizationSubscriptions.AnyAsync(s => s.RequestId == dto.RequestId, ct)) return; // same form submitted twice
        var action = dto.Action switch
        {
            "Assign" => SubscriptionActions.Assigned, "Renew" => SubscriptionActions.Renewed,
            "Upgrade" => SubscriptionActions.Upgraded, "Extend" => SubscriptionActions.Extended,
            _ => throw new ValidationException("action", "Action must be Assign, Renew, Upgrade or Extend.")
        };
        var today = clock.Today;
        if (org.Plan is null && org.PlanId is { } currentPlanId) org.Plan = await db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == currentPlanId, ct);
        SubscriptionPlan plan;
        if (action == SubscriptionActions.Extended)
        {
            plan = org.Plan ?? throw new ValidationException("action", "There is no current subscription to extend. Assign a plan instead.");
            Guard.Against(dto.DurationValue is null || string.IsNullOrWhiteSpace(dto.DurationUnit), "durationValue", "Enter how long to extend the validity.");
        }
        else
        {
            Guard.Against(dto.PlanId is null, "planId", "Choose a subscription plan.");
            plan = await db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == dto.PlanId, ct) ?? throw new ValidationException("planId", "Choose a valid plan.");
            Guard.Against(!plan.IsActive && plan.Id != org.PlanId, "planId", "This plan is inactive.");
        }

        var custom = dto.DurationValue.HasValue && !string.IsNullOrWhiteSpace(dto.DurationUnit);
        Guard.Against(plan.IsCustom && !custom && action != SubscriptionActions.Extended, "durationValue", "Enter the duration for a custom plan.");
        var unit = custom ? dto.DurationUnit! : plan.DurationUnit;
        var value = custom ? dto.DurationValue!.Value : plan.DurationValue;
        Guard.Against(unit is not (DurationUnits.Days or DurationUnits.Months), "durationUnit", "Duration unit must be Days or Months.");
        Guard.Against(unit == DurationUnits.Months ? value > 120 : value > 3650, "durationValue", "That duration is too long.");

        var usingExtraTrial = false;
        if (plan.IsTrial && action != SubscriptionActions.Extended)
        {
            if (org.TrialUsed && !org.ExtraTrialAllowed && !dto.AllowExtraTrial)
                throw new ConflictException("This organization has already used its free trial. Tick \"Allow another free trial\" to approve one more.");
            usingExtraTrial = org.TrialUsed;
        }

        var start = action switch
        {
            SubscriptionActions.Renewed => dto.StartDate ?? SubscriptionRules.RenewalStart(org.SubscriptionEndDate, today),
            SubscriptionActions.Extended => SubscriptionRules.RenewalStart(org.SubscriptionEndDate, today),
            _ => dto.StartDate ?? today
        };
        Guard.Against(start < today.AddDays(-365) || start > today.AddDays(365), "startDate", "The start date must be within one year of today.");
        var end = SubscriptionRules.EndDate(start, unit, value);

        var amount = dto.Amount ?? (action == SubscriptionActions.Extended ? 0 : plan.Price);
        var discount = dto.DiscountAmount ?? (dto.Amount.HasValue || action == SubscriptionActions.Extended ? 0 : plan.DiscountAmount);
        var final = SubscriptionRules.FinalAmount(amount, discount);

        var previousPlan = org.Plan?.Name;
        var previousEnd = org.SubscriptionEndDate;
        var term = new OrganizationSubscription
        {
            OrganizationId = org.Id, PlanId = plan.Id, PlanName = plan.Name, Action = action, StartDate = start, EndDate = end,
            Amount = amount, DiscountAmount = discount, FinalAmount = final, IsTrial = plan.IsTrial && action != SubscriptionActions.Extended,
            InvoiceNumber = $"TMP-{Guid.NewGuid():N}"[..30], CreatedByUserId = currentUser.UserId, Remarks = Clean(dto.Remarks), RequestId = dto.RequestId
        };
        db.OrganizationSubscriptions.Add(term);

        // Renewals and extensions continue the running period; a new assignment or upgrade starts a new one.
        if (action is SubscriptionActions.Assigned or SubscriptionActions.Upgraded || org.SubscriptionStartDate is null || previousEnd is null || previousEnd < today)
            org.SubscriptionStartDate = start;
        org.SubscriptionEndDate = end;
        org.PlanId = plan.Id;
        if (plan.IsTrial && action != SubscriptionActions.Extended)
        {
            org.TrialUsed = true;
            if (usingExtraTrial) org.ExtraTrialAllowed = false;
        }
        await db.SaveChangesAsync(ct);
        term.InvoiceNumber = $"PPS-INV-{term.Id:000000}";
        await db.SaveChangesAsync(ct);

        await LogAsync(org, action, plan.Id, previousPlan, plan.Name, previousEnd, end, amount: amount, discount: discount,
            remarks: $"{Label(action)}: {start:dd MMM yyyy} – {end:dd MMM yyyy} ({value} {unit.ToLowerInvariant()}), invoice {term.InvoiceNumber}."
                     + (usingExtraTrial || dto.AllowExtraTrial && plan.IsTrial ? " Additional free trial approved by Super Admin." : "")
                     + (string.IsNullOrWhiteSpace(dto.Remarks) ? "" : $" {dto.Remarks!.Trim()}"), ct: ct);
        await audit.LogAsync(action, nameof(Organization), org.Id, $"{org.Name}: {plan.Name} until {end:dd MMM yyyy}.", ct);

        if (dto.Payment is { } payment)
        {
            payment.SubscriptionId = term.Id;
            if (payment.RequestId == Guid.Empty) payment.RequestId = Guid.NewGuid();
            await RecordPaymentCoreAsync(org, payment, ct);
        }
    }

    // ───────────────────────── Payments ─────────────────────────

    public Task<OrganizationDetailDto> RecordPaymentAsync(int id, RecordPaymentDto dto, CancellationToken ct) =>
        exclusive.RunAsync(OrgLock(id), async () =>
        {
            var org = await LoadAsync(id, ct);
            await RecordPaymentCoreAsync(org, dto, ct);
            return await GetAsync(id, ct);
        }, ct);

    private async Task RecordPaymentCoreAsync(Organization org, RecordPaymentDto dto, CancellationToken ct)
    {
        Guard.Against(dto.RequestId == Guid.Empty, "requestId", "Missing request id. Refresh the page and try again.");
        if (await db.SubscriptionPayments.AnyAsync(p => p.RequestId == dto.RequestId, ct)) return; // same form submitted twice
        Guard.Against(!PaymentMethods.All.Contains(dto.Method), "method", "Choose a payment method.");
        var reference = Clean(dto.Reference);
        Guard.Against(dto.Method is not (PaymentMethods.Cash or PaymentMethods.Other) && reference is null, "reference",
            "Enter the transaction / cheque reference for this payment method.");
        var paidOn = dto.PaidOn ?? clock.Today;
        Guard.Against(paidOn > clock.Today, "paidOn", "The payment date cannot be in the future.");
        Guard.Against(dto.Amount <= 0, "amount", "Enter an amount greater than zero.");

        var terms = await db.OrganizationSubscriptions.Include(s => s.Payments).Where(s => s.OrganizationId == org.Id && s.Status == "Active").ToListAsync(ct);
        static decimal Open(OrganizationSubscription s) => s.FinalAmount - s.Payments.Where(p => p.Status != PaymentStatuses.Rejected).Sum(p => p.Amount);
        var term = dto.SubscriptionId is { } sid
            ? terms.FirstOrDefault(s => s.Id == sid) ?? throw new ValidationException("subscriptionId", "Choose a subscription period of this organization.")
            : terms.Where(s => Open(s) > 0).OrderBy(s => s.StartDate).FirstOrDefault() ?? throw new ValidationException("amount", "Nothing is outstanding for this organization.");
        var open = Open(term);
        if (dto.Amount > open)
            throw new ValidationException("amount", open <= 0
                ? $"Invoice {term.InvoiceNumber} is already fully paid (including payments waiting for verification)."
                : $"The amount is more than the {PriceFormatter.Format(open)} outstanding on invoice {term.InvoiceNumber}.");
        if (reference is not null && await db.SubscriptionPayments.AnyAsync(p => p.OrganizationId == org.Id && p.Method == dto.Method
                && p.Reference == reference && p.Status != PaymentStatuses.Rejected, ct))
            throw new ConflictException($"A {dto.Method} payment with reference {reference} is already recorded for this organization.");

        var payment = new SubscriptionPayment
        {
            OrganizationId = org.Id, SubscriptionId = term.Id, Amount = decimal.Round(dto.Amount, 2), Method = dto.Method, Reference = reference, PaidOn = paidOn,
            Status = dto.MarkVerified ? PaymentStatuses.Verified : PaymentStatuses.Pending, ReceiptNumber = $"TMP-{Guid.NewGuid():N}"[..30],
            RequestId = dto.RequestId, RecordedByUserId = currentUser.UserId, Remarks = Clean(dto.Remarks),
            VerifiedByUserId = dto.MarkVerified ? currentUser.UserId : null, VerifiedAt = dto.MarkVerified ? clock.UtcNow : null
        };
        db.SubscriptionPayments.Add(payment);
        await db.SaveChangesAsync(ct);
        payment.ReceiptNumber = $"PPS-RCT-{payment.Id:000000}";
        await db.SaveChangesAsync(ct);
        await LogAsync(org, SubscriptionActions.PaymentRecorded, term.PlanId, newPlan: term.PlanName, paymentAmount: payment.Amount, paymentReference: reference ?? dto.Method,
            paymentStatus: payment.Status, remarks: $"{PriceFormatter.Format(payment.Amount)} by {dto.Method} for {term.InvoiceNumber}, receipt {payment.ReceiptNumber}." +
                                                   (string.IsNullOrWhiteSpace(dto.Remarks) ? "" : $" {dto.Remarks!.Trim()}"), ct: ct);
    }

    public Task<OrganizationDetailDto> VerifyPaymentAsync(int id, int paymentId, bool verify, string? remarks, CancellationToken ct) =>
        exclusive.RunAsync(OrgLock(id), async () =>
        {
            var org = await LoadAsync(id, ct);
            var p = await db.SubscriptionPayments.FirstOrDefaultAsync(x => x.Id == paymentId && x.OrganizationId == id, ct) ?? throw new NotFoundException("Payment", paymentId);
            Guard.Against(p.Status != PaymentStatuses.Pending, "status", $"This payment is already {p.Status.ToLowerInvariant()}.");
            if (!verify) Guard.Against(string.IsNullOrWhiteSpace(remarks), "reason", "Enter why the payment is rejected.");
            p.Status = verify ? PaymentStatuses.Verified : PaymentStatuses.Rejected;
            p.VerifiedByUserId = currentUser.UserId;
            p.VerifiedAt = clock.UtcNow;
            if (!string.IsNullOrWhiteSpace(remarks)) p.Remarks = string.IsNullOrWhiteSpace(p.Remarks) ? remarks.Trim() : $"{p.Remarks} | {remarks.Trim()}";
            await db.SaveChangesAsync(ct);
            await LogAsync(org, verify ? SubscriptionActions.PaymentVerified : SubscriptionActions.PaymentRejected, paymentAmount: p.Amount,
                paymentReference: p.Reference ?? p.Method, paymentStatus: p.Status, remarks: $"Receipt {p.ReceiptNumber}." + (string.IsNullOrWhiteSpace(remarks) ? "" : $" {remarks.Trim()}"), ct: ct);
            return await GetAsync(id, ct);
        }, ct);

    // ───────────────────────── Documents ─────────────────────────

    public async Task<SubscriptionDocumentDto> InvoiceAsync(int termId, int? restrictToOrg, CancellationToken ct)
    {
        var term = await db.OrganizationSubscriptions.AsNoTracking().Include(s => s.Payments).Include(s => s.Organization)
                       .FirstOrDefaultAsync(s => s.Id == termId && (restrictToOrg == null || s.OrganizationId == restrictToOrg), ct)
                   ?? throw new NotFoundException("Invoice", termId);
        var o = term.Organization!;
        var paid = term.Payments.Where(p => p.Status == PaymentStatuses.Verified).Sum(p => p.Amount);
        var lines = new List<DocumentLineDto> { new($"{term.PlanName} subscription · {term.StartDate:dd MMM yyyy} – {term.EndDate:dd MMM yyyy}", term.Amount) };
        if (term.DiscountAmount > 0) lines.Add(new DocumentLineDto("Discount", -term.DiscountAmount));
        return new SubscriptionDocumentDto("Invoice", term.InvoiceNumber, DateOnly.FromDateTime(BusinessTime.ToLocal(term.CreatedDate)), o.Name, o.OrganizationType,
            o.Address, o.City, o.GstNumber, o.AdminName, o.Mobile, o.Email, term.PlanName, term.StartDate, term.EndDate, lines, term.FinalAmount, paid,
            Math.Max(0, term.FinalAmount - paid), null, null, null, term.InvoiceNumber, await PlatformSettingsStore.GetAsync(db, ct));
    }

    public async Task<SubscriptionDocumentDto> ReceiptAsync(int paymentId, int? restrictToOrg, CancellationToken ct)
    {
        var p = await db.SubscriptionPayments.AsNoTracking().Include(x => x.Subscription!).ThenInclude(s => s.Organization)
                    .FirstOrDefaultAsync(x => x.Id == paymentId && (restrictToOrg == null || x.OrganizationId == restrictToOrg), ct)
                ?? throw new NotFoundException("Receipt", paymentId);
        Guard.Against(p.Status == PaymentStatuses.Rejected, "status", "A rejected payment has no receipt.");
        var term = p.Subscription!;
        var o = term.Organization!;
        var paidSoFar = await db.SubscriptionPayments.AsNoTracking().Where(x => x.SubscriptionId == term.Id && x.Status == PaymentStatuses.Verified).SumAsync(x => x.Amount, ct);
        return new SubscriptionDocumentDto("Receipt", p.ReceiptNumber, p.PaidOn, o.Name, o.OrganizationType, o.Address, o.City, o.GstNumber, o.AdminName, o.Mobile, o.Email,
            term.PlanName, term.StartDate, term.EndDate, [new DocumentLineDto($"Payment for invoice {term.InvoiceNumber}", p.Amount)], p.Amount, paidSoFar,
            Math.Max(0, term.FinalAmount - paidSoFar), p.Method, p.Reference, p.Status, term.InvoiceNumber, await PlatformSettingsStore.GetAsync(db, ct));
    }

    // ───────────────────────── Plans ─────────────────────────

    public async Task<IReadOnlyList<PlanDto>> PlansAsync(bool activeOnly, CancellationToken ct)
    {
        var counts = await db.Organizations.AsNoTracking().Where(o => o.PlanId != null).GroupBy(o => o.PlanId!.Value).Select(g => new { g.Key, C = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.C, ct);
        var plans = await db.SubscriptionPlans.AsNoTracking().Where(p => !activeOnly || p.IsActive).OrderBy(p => p.SortOrder).ThenBy(p => p.Id).ToListAsync(ct);
        return plans.Select(p => ToDto(p, counts.GetValueOrDefault(p.Id))).ToList();
    }

    public static PlanDto ToDto(SubscriptionPlan p, int orgs = 0) =>
        new(p.Id, p.Code, p.Name, p.Description, p.DurationUnit, p.DurationValue, p.Price, p.DiscountAmount, Math.Max(0, p.Price - p.DiscountAmount),
            p.MaxProperties, p.MaxProjects, p.MaxUsers, p.MaxAgents, PlanFeatures.Parse(p.Features).OrderBy(f => Array.IndexOf(PlanFeatures.All, f)).ToList(),
            p.IsTrial, p.IsCustom, p.IsActive, p.SortOrder, orgs);

    public async Task<PlanDto> SavePlanAsync(int? id, PlanUpsertDto dto, CancellationToken ct)
    {
        Guard.Against(dto.DurationUnit is not (DurationUnits.Days or DurationUnits.Months), "durationUnit", "Duration unit must be Days or Months.");
        Guard.Against(dto.DurationUnit == DurationUnits.Months && dto.DurationValue > 120, "durationValue", "Up to 120 months.");
        Guard.Against(dto.DiscountAmount > dto.Price, "discountAmount", "Discount cannot be more than the price.");
        var unknown = dto.Features.Where(f => !PlanFeatures.All.Contains(f)).ToList();
        Guard.Against(unknown.Count > 0, "features", $"Unknown module: {string.Join(", ", unknown)}.");
        var code = dto.Code.Trim().ToUpperInvariant();
        if (await db.SubscriptionPlans.AnyAsync(p => p.Code == code && p.Id != id, ct)) throw new ConflictException("Another plan already uses this code.");
        var plan = id is { } pid ? await db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == pid, ct) ?? throw new NotFoundException("Plan", pid) : new SubscriptionPlan();
        var before = id.HasValue ? $"{plan.Name}: {plan.Price:0.##} − {plan.DiscountAmount:0.##}, {plan.DurationValue} {plan.DurationUnit}, active {plan.IsActive}" : null;
        plan.Code = code;
        plan.Name = dto.Name.Trim();
        plan.Description = Clean(dto.Description);
        plan.DurationUnit = dto.DurationUnit;
        plan.DurationValue = dto.DurationValue;
        plan.Price = decimal.Round(dto.Price, 2);
        plan.DiscountAmount = decimal.Round(dto.DiscountAmount, 2);
        plan.MaxProperties = dto.MaxProperties;
        plan.MaxProjects = dto.MaxProjects;
        plan.MaxUsers = dto.MaxUsers;
        plan.MaxAgents = dto.MaxAgents;
        plan.Features = PlanFeatures.Join(dto.Features);
        plan.IsTrial = dto.IsTrial;
        plan.IsCustom = dto.IsCustom;
        plan.IsActive = dto.IsActive;
        plan.SortOrder = dto.SortOrder;
        if (id is null) db.SubscriptionPlans.Add(plan);
        await db.SaveChangesAsync(ct);
        db.SubscriptionAudits.Add(new SubscriptionAudit
        {
            OrganizationId = await access.InternalOrganizationIdAsync(ct), SubscriptionPlanId = plan.Id, Action = id is null ? SubscriptionActions.PlanCreated : SubscriptionActions.PlanUpdated,
            NewPlan = plan.Name, SubscriptionAmount = plan.Price, DiscountAmount = plan.DiscountAmount, UpdatedByUserId = currentUser.UserId, UpdatedByName = currentUser.UserName,
            UpdatedAt = clock.UtcNow, Remarks = (before is null ? "" : $"Before — {before}. ") + $"After — {plan.Name}: {plan.Price:0.##} − {plan.DiscountAmount:0.##}, {plan.DurationValue} {plan.DurationUnit}, active {plan.IsActive}, modules {plan.Features}."
        });
        await db.SaveChangesAsync(ct);
        // Organizations on this plan pick up module and limit changes at once.
        foreach (var orgId in await db.Organizations.Where(o => o.PlanId == plan.Id).Select(o => o.Id).ToListAsync(ct)) await access.InvalidateAsync(orgId, ct);
        return ToDto(plan);
    }

    // ───────────────────────── Settings and test clock ─────────────────────────

    public Task<PlatformContactDto> ContactAsync(CancellationToken ct) => PlatformSettingsStore.GetAsync(db, ct);

    public async Task<PlatformContactDto> SaveContactAsync(PlatformContactDto dto, CancellationToken ct)
    {
        await PlatformSettingsStore.SaveAsync(db, dto, currentUser.UserId, ct);
        await access.RefreshListingVisibilityAsync(ct);
        await audit.LogAsync("Updated", "PlatformSettings", null, $"Super Admin contact {dto.Name} {dto.Mobile}; listings after expiry: {(dto.PublicListingsAfterExpiry ? "shown" : "hidden")}.", ct);
        return await ContactAsync(ct);
    }

    public TestClockDto Clock() => new(clock.CanAdjust, (int)Math.Round(clock.Offset.TotalDays), clock.Today);

    public async Task<TestClockDto> SetClockAsync(int offsetDays, CancellationToken ct)
    {
        Guard.Against(Math.Abs(offsetDays) > 3650, "offsetDays", "Up to ±3650 days.");
        clock.SetOffset(TimeSpan.FromDays(offsetDays));
        await access.RefreshListingVisibilityAsync(ct);
        await audit.LogAsync("TestClock", "Platform", null, $"Test clock offset set to {offsetDays} days (today = {clock.Today:yyyy-MM-dd}).", ct);
        return Clock();
    }

    // ───────────────────────── Helpers ─────────────────────────

    private async Task<Organization> LoadAsync(int id, CancellationToken ct) =>
        await db.Organizations.FirstOrDefaultAsync(o => o.Id == id && !o.IsInternal, ct) ?? throw new NotFoundException("Organization", id);

    public static string ValidType(string type) =>
        OrganizationTypes.Customer.FirstOrDefault(t => string.Equals(t, type?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new ValidationException("organizationType", "Organization type must be Builder, Developer or Broker.");

    /// <summary>Stops duplicate organizations: same login email, mobile, GST number, or the same name in the same city.</summary>
    public static async Task EnsureUniqueAsync(IAppDbContext db, string name, string? city, string mobile, string? gst, string email, CancellationToken ct)
    {
        var normalizedEmail = email.Trim().ToUpperInvariant();
        if (await db.Users.IgnoreTenant().AnyAsync(u => u.NormalizedEmail == normalizedEmail, ct))
            throw new ValidationException("email", "An account with this email already exists.");
        var mobileKey = SubscriptionRules.NormalizeMobile(mobile);
        Guard.Against(mobileKey.Length != 10, "mobile", "Enter a valid 10-digit mobile number.");
        var live = db.Organizations.Where(o => o.Status != OrganizationStatuses.Rejected);
        if (await live.AnyAsync(o => o.NormalizedMobile == mobileKey, ct))
            throw new ValidationException("mobile", "An organization with this mobile number is already registered.");
        var nameKey = SubscriptionRules.NormalizeName(name);
        var cityKey = (city ?? "").Trim();
        if (await live.AnyAsync(o => o.NormalizedName == nameKey && o.City == cityKey, ct))
            throw new ValidationException("name", "An organization with this name is already registered in this city.");
        var gstKey = string.IsNullOrWhiteSpace(gst) ? null : gst.Trim().ToUpperInvariant();
        if (gstKey is not null && await live.AnyAsync(o => o.GstNumber == gstKey, ct))
            throw new ValidationException("gstNumber", "An organization with this GST number is already registered.");
    }

    private Task EnsureUniqueAsync(string name, string? city, string mobile, string? gst, string email, CancellationToken ct) =>
        EnsureUniqueAsync(db, name, city, mobile, gst, email, ct);

    private async Task LogAsync(Organization org, string action, int? planId = null, string? previousPlan = null, string? newPlan = null,
        DateOnly? previousExpiry = null, DateOnly? newExpiry = null, string? previousStatus = null, string? newStatus = null, decimal? amount = null,
        decimal? discount = null, decimal? paymentAmount = null, string? paymentReference = null, string? paymentStatus = null, string? remarks = null,
        CancellationToken ct = default)
    {
        db.SubscriptionAudits.Add(new SubscriptionAudit
        {
            OrganizationId = org.Id, SubscriptionPlanId = planId ?? org.PlanId, Action = action, PreviousPlan = previousPlan, NewPlan = newPlan,
            PreviousExpiry = previousExpiry, NewExpiry = newExpiry, PreviousStatus = previousStatus, NewStatus = newStatus, SubscriptionAmount = amount,
            DiscountAmount = discount, PaymentAmount = paymentAmount, PaymentReference = paymentReference, PaymentStatus = paymentStatus,
            UpdatedByUserId = currentUser.UserId, UpdatedByName = currentUser.UserName ?? "System", UpdatedAt = clock.UtcNow,
            Remarks = remarks is { Length: > 1000 } ? remarks[..1000] : remarks
        });
        await db.SaveChangesAsync(ct);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static string Label(string value) => value switch
    {
        OrganizationStatuses.PendingApproval => "Pending approval",
        AccessStates.NoPlan => "No plan",
        _ => System.Text.RegularExpressions.Regex.Replace(value, "(?<=[a-z])(?=[A-Z])", " ")
    };
}
