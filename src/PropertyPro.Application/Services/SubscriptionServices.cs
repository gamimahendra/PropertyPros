using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>
/// The signed-in organization's own subscription: read-only status, renewal reminder, usage and history.
/// Nothing here can change dates, prices, payments or modules: those are Super Admin operations.
/// </summary>
public class MySubscriptionService(IAppDbContext db, ICurrentUser currentUser, ISubscriptionAccess access, IClock clock, PlatformService platform)
{
    private static string ReminderKey(int userId) => $"Sub.ReminderSeen:{userId}";

    private int OrgId => currentUser.OrganizationId ?? throw new ForbiddenException("Your account is not linked to an organization.");

    public async Task<SubscriptionStatusDto> StatusAsync(CancellationToken ct)
    {
        var a = await access.GetAsync(OrgId, ct) ?? throw new NotFoundException("Organization", OrgId);
        var contact = await PlatformSettingsStore.GetAsync(db, ct);
        var level = a.IsInternal ? "none" : a.State == AccessStates.Active ? SubscriptionRules.ReminderLevel(a.RemainingDays) : a.State == AccessStates.Expired ? "expired" : "none";
        var show = false;
        if (currentUser.IsAdmin && !a.IsInternal && a.State == AccessStates.Active && a.RemainingDays is >= 0 and <= SubscriptionRules.ReminderDays)
        {
            var key = ReminderKey(currentUser.UserId!.Value);
            var seen = await db.AppSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.Value).FirstOrDefaultAsync(ct);
            show = seen != clock.Today.ToString("yyyy-MM-dd");
        }
        decimal? renewal = null;
        if (a.PlanId is { } pid)
        {
            var plan = await db.SubscriptionPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == pid, ct);
            if (plan is { IsTrial: false, IsCustom: false }) renewal = Math.Max(0, plan.Price - plan.DiscountAmount);
        }
        return new SubscriptionStatusDto(a.OrganizationId, a.Name, a.OrganizationType, a.IsInternal, a.State, a.PlanName, a.StartDate, a.EndDate,
            a.RemainingDays, level, show, renewal, a.Features.OrderBy(f => Array.IndexOf(PlanFeatures.All, f)).ToList(), contact, clock.Today);
    }

    /// <summary>The reminder was shown (or "Remind me tomorrow" pressed): it stays hidden until the next India calendar day.</summary>
    public async Task AcknowledgeReminderAsync(CancellationToken ct)
    {
        var key = ReminderKey(currentUser.UserId ?? throw new ForbiddenException());
        var row = await db.AppSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (row is null) { row = new AppSetting { Key = key }; db.AppSettings.Add(row); }
        row.Value = clock.Today.ToString("yyyy-MM-dd");
        row.ModifiedDate = DateTime.UtcNow;
        row.ModifiedByUserId = currentUser.UserId;
        await db.SaveChangesAsync(ct);
    }

    public async Task<MySubscriptionDto> GetAsync(CancellationToken ct)
    {
        var status = await StatusAsync(ct);
        var org = await db.Organizations.AsNoTracking().Include(o => o.Plan).FirstAsync(o => o.Id == OrgId, ct);
        var terms = await platform.TermsAsync(org.Id, ct);
        var payments = (await platform.PaymentsAsync(org.Id, ct)).Select(p => p with { RecordedBy = null, VerifiedBy = null }).ToList();
        var billed = terms.Where(t => t.Status == "Active").Sum(t => t.FinalAmount);
        var paid = payments.Where(p => p.Status == PaymentStatuses.Verified).Sum(p => p.Amount);
        var plans = (await platform.PlansAsync(true, ct)).Where(p => !p.IsTrial).Select(p => p with { OrganizationCount = 0 }).ToList();
        return new MySubscriptionDto(status, billed, paid, Math.Max(0, billed - paid), await PlatformService.UsageAsync(db, org, ct), terms, payments, plans);
    }

    public Task<SubscriptionDocumentDto> InvoiceAsync(int termId, CancellationToken ct) => platform.InvoiceAsync(termId, OrgId, ct);
    public Task<SubscriptionDocumentDto> ReceiptAsync(int paymentId, CancellationToken ct) => platform.ReceiptAsync(paymentId, OrgId, ct);
}

/// <summary>Plan limits (properties, users, agents). Existing records are never removed when a plan is downgraded; only new ones are blocked.</summary>
public class SubscriptionLimits(IAppDbContext db, ITenantContext tenant, ISubscriptionAccess access)
{
    public const string Properties = "properties";
    public const string Users = "active users";
    public const string Agents = "active agents";
    public const string Projects = "projects";

    public async Task EnsureCanAddAsync(string kind, CancellationToken ct, int adding = 1)
    {
        if (tenant.OrganizationId is not { } orgId) return;
        var a = await access.GetAsync(orgId, ct);
        if (a is null || a.IsInternal) return;
        var (limit, count) = kind switch
        {
            Properties => (a.Limits.MaxProperties, await db.Properties.CountAsync(ct)),
            Agents => (a.Limits.MaxAgents, await db.Agents.CountAsync(x => x.IsActive, ct)),
            Users => (a.Limits.MaxUsers, await db.Users.CountAsync(u => u.IsActive && u.OrganizationId == orgId, ct)),
            Projects => (a.Limits.MaxProjects, await db.Projects.CountAsync(ct)),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        if (limit is { } max && count + adding > max)
            throw new SubscriptionRestrictedException("plan-limit",
                $"Your {a.PlanName ?? "current"} plan allows up to {max} {kind}. Please upgrade your subscription to add more.");
    }
}

/// <summary>
/// Website registration for builders, developers and brokers. Creates the organization as Pending Approval, its
/// administrator login (blocked until approval), and a lead with a 24-hour call-back in the internal office's CRM.
/// No free trial is granted automatically: the Super Admin assigns one when approving.
/// </summary>
public class BusinessRegistrationService(IAppDbContext db, ITenantContext tenant, ISubscriptionAccess access, IPasswordService passwords,
    IExclusiveLock exclusive, IAuditService audit, IClock clock)
{
    public Task<(Organization Org, BusinessRegistrationResult Result)> RegisterAsync(BusinessRegistrationDto dto, CancellationToken ct) =>
        exclusive.RunAsync("organization-create", async () =>
        {
            if (!string.IsNullOrEmpty(dto.Website)) throw new ValidationException("form", "Submission rejected.");
            var type = PlatformService.ValidType(dto.OrganizationType);
            PasswordPolicy.Validate(dto.Password, "password");
            var email = dto.Email.Trim().ToLowerInvariant();
            await PlatformService.EnsureUniqueAsync(db, dto.OrganizationName, dto.City, dto.Mobile, dto.GstNumber, email, ct);

            var org = new Organization
            {
                Name = dto.OrganizationName.Trim(), NormalizedName = SubscriptionRules.NormalizeName(dto.OrganizationName), OrganizationType = type,
                Status = OrganizationStatuses.PendingApproval, AdminName = dto.AdminName.Trim(), Email = email, Mobile = dto.Mobile.Trim(),
                NormalizedMobile = SubscriptionRules.NormalizeMobile(dto.Mobile), Address = Clean(dto.Address), City = dto.City.Trim(),
                GstNumber = Clean(dto.GstNumber)?.ToUpperInvariant(), ReraNumber = Clean(dto.ReraNumber), RegistrationSource = "Public", Remarks = Clean(dto.Message)
            };
            db.Organizations.Add(org);
            await db.SaveChangesAsync(ct);
            var role = await db.Roles.FirstAsync(r => r.Name == RoleNames.Admin, ct);
            var user = new User
            {
                FullName = org.AdminName, Email = email, NormalizedEmail = email.ToUpperInvariant(), Phone = org.Mobile, RoleId = role.Id,
                OrganizationId = org.Id, IsActive = true
            };
            user.PasswordHash = passwords.Hash(user, dto.Password);
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);

            // Builder lead in the internal office's CRM, reusing Lead Management and its follow-ups (24-hour call-back).
            var internalId = await access.InternalOrganizationIdAsync(ct);
            using (tenant.Use(internalId, isInternal: true))
            {
                var customer = await CustomerService.FindByPhoneAsync(db, org.Mobile, ct);
                if (customer is null)
                {
                    customer = new Customer
                    {
                        FullName = org.AdminName, Phone = org.Mobile, Email = email, CustomerType = CustomerType.Seller, Source = LeadSource.Website,
                        City = org.City, Requirement = $"{type} registration: {org.Name}"
                    };
                    db.Customers.Add(customer);
                }
                customer.LastActivityDate = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                var due = clock.UtcNow.AddHours(24);
                var lead = new Lead
                {
                    CustomerId = customer.Id, Requirement = $"PropertyPro subscription · {type} registration: {org.Name}, {org.City}",
                    Notes = $"Self-registered on the website. Admin {org.AdminName}, {org.Mobile}, {email}." + (org.GstNumber is null ? "" : $" GST {org.GstNumber}.")
                            + (org.ReraNumber is null ? "" : $" RERA {org.ReraNumber}.") + (string.IsNullOrWhiteSpace(dto.Message) ? "" : $" Message: {dto.Message!.Trim()}"),
                    PreferredLocation = org.City, Source = LeadSource.Website, Priority = LeadPriority.High, Status = LeadStatus.New,
                    NextFollowUpDate = due, StatusChangedDate = DateTime.UtcNow, LeadCode = $"TMP-{Guid.NewGuid():N}"[..20]
                };
                db.Leads.Add(lead);
                await db.SaveChangesAsync(ct);
                lead.LeadCode = $"LD-{lead.Id:00000}";
                db.LeadActivities.Add(new LeadActivity { LeadId = lead.Id, ActivityType = LeadActivityType.Created, Description = $"Business registration received from the website: {org.Name} ({type})." });
                db.FollowUps.Add(new FollowUp
                {
                    LeadId = lead.Id, CustomerId = customer.Id, FollowUpType = FollowUpType.Call, Title = $"Call {org.AdminName} about the {org.Name} registration",
                    Priority = LeadPriority.High, DueDate = due, Status = FollowUpStatus.Pending,
                    Notes = "New builder/broker registration — call within 24 hours, then approve or reject it in Super Admin › Organizations."
                });
                org.LeadId = lead.Id;
                await db.SaveChangesAsync(ct);
            }

            db.SubscriptionAudits.Add(new SubscriptionAudit
            {
                OrganizationId = org.Id, Action = SubscriptionActions.Registered, NewStatus = org.Status, UpdatedByName = "Website", UpdatedAt = clock.UtcNow,
                Remarks = $"Self-registered as {type}; administrator {email}. Lead LD-{org.LeadId:00000} created with a 24-hour follow-up."
            });
            await db.SaveChangesAsync(ct);
            await access.InvalidateAsync(org.Id, ct);
            await audit.LogAsync("Registered", nameof(Organization), org.Id, $"{org.Name} ({type}) registered on the website and is waiting for approval.", ct, userName: "Website");
            return (org, new BusinessRegistrationResult($"REG-{org.Id:00000}",
                "Thank you! Your registration is received. Our team will call you within 24 hours to verify your details and activate your account."));
        }, ct);

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
