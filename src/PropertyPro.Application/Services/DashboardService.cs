using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>Dashboard, activity feed and in-app notifications — all calculated with SQL queries over the live data.</summary>
public class DashboardService(IAppDbContext db, ICurrentUser currentUser)
{
    public static readonly LeadStatus[] PipelineOrder =
        [LeadStatus.New, LeadStatus.Contacted, LeadStatus.Interested, LeadStatus.SiteVisit, LeadStatus.Negotiation, LeadStatus.Converted, LeadStatus.Lost];

    private static readonly PropertyStatus[] StatusOrder =
        [PropertyStatus.Available, PropertyStatus.UnderOffer, PropertyStatus.Sold, PropertyStatus.Rented, PropertyStatus.Draft, PropertyStatus.Inactive];

    private int? AgentScope => currentUser.IsAgent ? currentUser.AgentId : null;

    private IQueryable<Property> Props() { var q = db.Properties.AsNoTracking(); return AgentScope is { } a ? q.Where(p => p.AgentId == a) : q; }
    private IQueryable<Lead> Leads() { var q = db.Leads.AsNoTracking(); return AgentScope is { } a ? q.Where(l => l.AssignedAgentId == a) : q; }
    private IQueryable<SiteVisit> Visits() { var q = db.SiteVisits.AsNoTracking(); return AgentScope is { } a ? q.Where(v => v.AgentId == a) : q; }
    private IQueryable<FollowUp> FollowUps()
    {
        var q = db.FollowUps.AsNoTracking().Where(f => f.Customer != null && (f.LeadId == null || f.Lead != null));
        return AgentScope is { } a ? q.Where(f => f.Lead != null ? f.Lead.AssignedAgentId == a : f.AssignedAgentId == a || f.Customer!.AssignedAgentId == a) : q;
    }

    public static (DateTime Start, DateTime End, DateTime PrevStart, string Label) PeriodRange(string? period)
    {
        var today = BusinessTime.TodayStartUtc();
        var end = today.AddDays(1);
        return (period ?? "month").ToLowerInvariant() switch
        {
            "today" => (today, end, today.AddDays(-1), "today"),
            "week" => (end.AddDays(-7), end, end.AddDays(-14), "7 days"),
            "quarter" => (end.AddDays(-90), end, end.AddDays(-180), "90 days"),
            "year" => (end.AddDays(-365), end, end.AddDays(-730), "12 months"),
            _ => (end.AddDays(-30), end, end.AddDays(-60), "30 days")
        };
    }

    private static double? Change(int cur, int prev) => prev == 0 ? (cur > 0 ? 100 : null) : Math.Round((cur - prev) * 100.0 / prev);

    public async Task<DashboardSummaryDto> SummaryAsync(string? period, CancellationToken ct)
    {
        var (start, end, prevStart, label) = PeriodRange(period);
        var props = await StockCountsAsync(ct);
        int P(PropertyStatus s) => props.GetValueOrDefault(s);
        // The properties list filters on the listing's own status, so with tower flats the figure is explained by the flat grid.
        var hasFlats = await Props().AnyAsync(p => p.BuildingId != null, ct);
        var leads = Leads();
        var newLeads = await leads.CountAsync(l => l.CreatedDate >= start && l.CreatedDate < end, ct);
        var prevLeads = await leads.CountAsync(l => l.CreatedDate >= prevStart && l.CreatedDate < start, ct);
        var converted = await leads.CountAsync(l => l.Status == LeadStatus.Converted && l.ConvertedDate >= start && l.ConvertedDate < end, ct);
        var prevConverted = await leads.CountAsync(l => l.Status == LeadStatus.Converted && l.ConvertedDate >= prevStart && l.ConvertedDate < start, ct);
        var today = BusinessTime.TodayStartUtc();
        var scheduled = await Visits().CountAsync(v => (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed) && v.VisitDate >= today, ct);
        var kpis = new List<DashKpiDto>
        {
            new("total", "Total Properties", props.Values.Sum(), null, "number", "building", "blue", "/admin/properties"),
            new("available", "Available", P(PropertyStatus.Available), null, "number", "check-circle", "green", hasFlats ? "/admin/inventory" : "/admin/properties", new() { ["status"] = "Available" }),
            new("sold", "Sold", P(PropertyStatus.Sold), null, "number", "award", "purple", "/admin/properties", new() { ["status"] = "Sold" }),
            new("rented", "Rented", P(PropertyStatus.Rented), null, "number", "key", "teal", "/admin/properties", new() { ["status"] = "Rented" }),
            new("leads", "Total Leads", await leads.CountAsync(ct), null, "number", "users", "navy", "/admin/leads"),
            new("new", $"New Leads ({label})", newLeads, Change(newLeads, prevLeads), "number", "user-plus", "orange", "/admin/leads", new() { ["status"] = "New" }),
            new("visits", "Scheduled Site Visits", scheduled, null, "number", "calendar", "blue", "/admin/site-visits"),
            new("converted", $"Converted ({label})", converted, Change(converted, prevConverted), "number", "trending-up", "green", "/admin/leads", new() { ["status"] = "Converted" })
        };
        if (InventoryAccess.CanSeeFinancials(currentUser))
        {
            var money = await db.Bookings.AsNoTracking().Where(b => b.Status == BookingStatuses.Booked || b.Status == BookingStatuses.Completed)
                .Select(b => new { b.FinalPrice, Paid = b.Payments.Where(x => x.Status == CustomerPaymentStatuses.Received).Sum(x => (decimal?)x.Amount) ?? 0 }).ToListAsync(ct);
            if (money.Count > 0)
            {
                kpis.Add(new("booked", "Flats Booked", money.Count, null, "number", "grid", "navy", "/admin/reports", new() { ["r"] = "bookings" }));
                kpis.Add(new("booking-value", "Booking Value", money.Sum(m => m.FinalPrice), null, "currency", "rupee", "purple", "/admin/reports", new() { ["r"] = "bookings" }));
                kpis.Add(new("collected", "Collected", money.Sum(m => m.Paid), null, "currency", "check-circle", "green", "/admin/reports", new() { ["r"] = "collections" }));
                kpis.Add(new("outstanding", "Outstanding", money.Sum(m => Math.Max(0, m.FinalPrice - m.Paid)), null, "currency", "clock", "orange", "/admin/reports", new() { ["r"] = "outstanding" }));
            }
        }
        return new DashboardSummaryDto(label, kpis, await ConversionAsync(ct));
    }

    public async Task<ConversionSummaryDto> ConversionAsync(CancellationToken ct)
    {
        var leads = Leads();
        var total = await leads.CountAsync(ct);
        var lost = await leads.CountAsync(l => l.Status == LeadStatus.Lost, ct);
        var conv = await leads.Where(l => l.Status == LeadStatus.Converted).Select(l => new { l.Id, l.CreatedDate, l.ConvertedDate }).ToListAsync(ct);
        var days = conv.Where(c => c.ConvertedDate.HasValue).Select(c => (c.ConvertedDate!.Value - c.CreatedDate).TotalDays).Where(d => d >= 0).ToList();
        var ids = conv.Select(c => c.Id).ToList();
        var value = await db.Deals.AsNoTracking().Where(d => ids.Contains(d.LeadId)).SumAsync(d => (decimal?)d.DealValue, ct) ?? 0;
        return new ConversionSummaryDto(total, total - conv.Count - lost, conv.Count, lost,
            total == 0 ? 0 : Math.Round(conv.Count * 100.0 / total, 1),
            conv.Count + lost == 0 ? 0 : Math.Round(conv.Count * 100.0 / (conv.Count + lost), 1),
            days.Count == 0 ? null : (int)Math.Round(days.Average()), value);
    }

    public async Task<IReadOnlyList<ChartPointDto>> PropertyStatusAsync(CancellationToken ct)
    {
        var counts = await StockCountsAsync(ct);
        return StatusOrder.Select(s => new ChartPointDto(s.Label(), counts.GetValueOrDefault(s))).Where(x => x.Value > 0).ToList();
    }

    private async Task<Dictionary<PropertyStatus, int>> StockCountsAsync(CancellationToken ct)
    {
        var rows = await Props().Select(p => new
        {
            p.Status, InTower = p.BuildingId != null, p.IsBlocked,
            Booking = db.Bookings.Where(b => b.PropertyId == p.Id && BookingStatuses.Active.Contains(b.Status)).Select(b => b.Status).FirstOrDefault()
        }).GroupBy(x => x).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        return rows.GroupBy(r => InventoryRules.StockStatus(r.Key.Status, r.Key.InTower, r.Key.IsBlocked, r.Key.Booking)).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
    }

    /// <summary>New leads and conversions per month for the last <paramref name="months"/> months (agency time zone).</summary>
    public async Task<IReadOnlyList<TrendPointDto>> MonthlyEnquiriesAsync(int months, CancellationToken ct)
    {
        months = Math.Clamp(months, 1, 24);
        var local = BusinessTime.ToLocal(DateTime.UtcNow);
        var first = new DateTime(local.Year, local.Month, 1).AddMonths(-(months - 1));
        var since = first.AddDays(-1);
        var created = await Leads().Where(l => l.CreatedDate >= since).Select(l => l.CreatedDate).ToListAsync(ct);
        var convertedDates = await Leads().Where(l => l.Status == LeadStatus.Converted && l.ConvertedDate >= since).Select(l => l.ConvertedDate!.Value).ToListAsync(ct);
        return Enumerable.Range(0, months).Select(i => first.AddMonths(i)).Select(m => new TrendPointDto(
            m.ToString("MMM"),
            created.Count(d => SameMonth(BusinessTime.ToLocal(d), m)),
            convertedDates.Count(d => SameMonth(BusinessTime.ToLocal(d), m)))).ToList();
        static bool SameMonth(DateTime d, DateTime m) => d.Year == m.Year && d.Month == m.Month;
    }

    public async Task<IReadOnlyList<SiteVisitDto>> UpcomingVisitsAsync(int take, CancellationToken ct)
    {
        var today = BusinessTime.TodayStartUtc();
        return await Visits().Where(v => (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed) && v.VisitDate >= today)
            .OrderBy(v => v.VisitDate).Take(Math.Clamp(take, 1, 50)).Select(Projections.SiteVisit).ToListAsync(ct);
    }

    public async Task<DashboardDto> GetAsync(string? period, CancellationToken ct)
    {
        var (start, end, _, label) = PeriodRange(period);
        var summary = await SummaryAsync(period, ct);
        var leadsInPeriod = Leads().Where(l => l.CreatedDate >= start && l.CreatedDate < end);
        var sourceBase = period == "year" || !await leadsInPeriod.AnyAsync(ct) ? Leads() : leadsInPeriod;
        var sources = await sourceBase.GroupBy(l => l.Source).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var pipeRows = await Leads().GroupBy(l => l.Status).Select(g => new { g.Key, Count = g.Count(), Value = g.Sum(l => l.BudgetMax ?? l.BudgetMin ?? 0) }).ToListAsync(ct);
        var today = BusinessTime.TodayStartUtc();
        var tomorrow = today.AddDays(1);
        var now = DateTime.UtcNow;
        var pending = FollowUps().Where(f => f.Status == FollowUpStatus.Pending);
        return new DashboardDto
        {
            PeriodLabel = label,
            Kpis = summary.Kpis,
            Conversion = summary.Conversion,
            RecentActivity = await ActivityAsync(8, ct),
            LeadsTrend = await MonthlyEnquiriesAsync(6, ct),
            PropertyStatus = await PropertyStatusAsync(ct),
            LeadSources = sources.OrderByDescending(s => s.Count).Select(s => new ChartPointDto(s.Key.Label(), s.Count)).ToList(),
            Pipeline = PipelineOrder.Select(s => pipeRows.FirstOrDefault(r => r.Key == s) is { } r ? new PipelineStageDto(s, r.Count, r.Value) : new PipelineStageDto(s, 0, 0)).ToList(),
            RecentLeads = await Leads().OrderByDescending(l => l.CreatedDate).Take(6).Select(Projections.LeadItem).ToListAsync(ct),
            RecentProperties = await Props().OrderByDescending(p => p.CreatedDate).Take(5).Select(Projections.PropertyCard).ToListAsync(ct),
            UpcomingVisits = await UpcomingVisitsAsync(6, ct),
            TodaysFollowUps = await pending.Where(f => f.DueDate >= today && f.DueDate < tomorrow).OrderBy(f => f.DueDate).Select(Projections.FollowUp(now)).ToListAsync(ct),
            OverdueFollowUps = await pending.Where(f => f.DueDate < today).OrderBy(f => f.DueDate).Take(6).Select(Projections.FollowUp(now)).ToListAsync(ct)
        };
    }

    // ───────────── Activity log ─────────────

    private static readonly Dictionary<string, string> EntityKeys = new()
    {
        [nameof(Property)] = "property", [nameof(Lead)] = "lead", [nameof(Customer)] = "customer", [nameof(SiteVisit)] = "visit",
        [nameof(FollowUp)] = "followUp", [nameof(Agent)] = "agent", [nameof(AppSetting)] = "settings"
    };

    /// <summary>Recent business activity, newest first. Agents only see entries about their own records. Logins etc. are excluded.</summary>

    public async Task<IReadOnlyList<ActivityLogEntryDto>> ActivityAsync(
        int take,
        CancellationToken ct)
    {
        take = Math.Clamp(take, 1, 200);

        var types = EntityKeys.Keys.ToList();

        var q = db.AuditLogs
            .AsNoTracking()
            .Where(a =>
                types.Contains(a.EntityType) &&
                a.Details != null &&
                a.Action != "MediaUploaded");

        // Agent-specific activity filtering
        if (AgentScope is { } agentId)
        {
            var scopedLeadIds = (await Leads()
                .Select(l => l.Id)
                .ToListAsync(ct))
                .Select(id => id.ToString())
                .ToList();

            var scopedPropertyIds = (await Props()
                .Select(p => p.Id)
                .ToListAsync(ct))
                .Select(id => id.ToString())
                .ToList();

            var scopedVisitIds = (await Visits()
                .Select(v => v.Id)
                .ToListAsync(ct))
                .Select(id => id.ToString())
                .ToList();

            var scopedFollowUpIds = (await FollowUps()
                .Select(f => f.Id)
                .ToListAsync(ct))
                .Select(id => id.ToString())
                .ToList();

            var currentAgentId = agentId.ToString();
            var currentUserId = currentUser.UserId;

            q = q.Where(a =>
                (a.EntityType == nameof(Lead) &&
                    scopedLeadIds.Contains(a.EntityId!)) ||

                (a.EntityType == nameof(Property) &&
                    scopedPropertyIds.Contains(a.EntityId!)) ||

                (a.EntityType == nameof(SiteVisit) &&
                    scopedVisitIds.Contains(a.EntityId!)) ||

                (a.EntityType == nameof(FollowUp) &&
                    scopedFollowUpIds.Contains(a.EntityId!)) ||

                (a.EntityType == nameof(Agent) &&
                    a.EntityId == currentAgentId) ||

                a.UserId == currentUserId);
        }

        // Fetch activity records
        var rows = await q
            .OrderByDescending(a => a.Timestamp)
            .ThenByDescending(a => a.Id)
            .Take(take)
            .ToListAsync(ct);

        // Parse EntityId safely
        int? Id(AuditLog a)
        {
            return int.TryParse(a.EntityId, out var value)
                ? value
                : null;
        }

        // Prepare entity IDs in memory
        var ids = rows
            .Select(r => new
            {
                r.EntityType,
                Id = Id(r)
            })
            .Where(x => x.Id.HasValue)
            .ToList();

        // Extract IDs separately before EF Core queries
        var propertyIds = ids
            .Where(x => x.EntityType == nameof(Property))
            .Select(x => x.Id!.Value)
            .Distinct()
            .ToList();

        var leadIds = ids
            .Where(x => x.EntityType == nameof(Lead))
            .Select(x => x.Id!.Value)
            .Distinct()
            .ToList();

        var customerIds = ids
            .Where(x => x.EntityType == nameof(Customer))
            .Select(x => x.Id!.Value)
            .Distinct()
            .ToList();

        var agentIds = ids
            .Where(x => x.EntityType == nameof(Agent))
            .Select(x => x.Id!.Value)
            .Distinct()
            .ToList();

        // Check which linked records still exist
        var liveProps = propertyIds.Count == 0
            ? new List<int>()
            : await db.Properties
                .Where(p => propertyIds.Contains(p.Id))
                .Select(p => p.Id)
                .ToListAsync(ct);

        var liveLeads = leadIds.Count == 0
            ? new List<int>()
            : await db.Leads
                .Where(l => leadIds.Contains(l.Id))
                .Select(l => l.Id)
                .ToListAsync(ct);

        var liveCustomers = customerIds.Count == 0
            ? new List<int>()
            : await db.Customers
                .Where(c => customerIds.Contains(c.Id))
                .Select(c => c.Id)
                .ToListAsync(ct);

        var liveAgents = agentIds.Count == 0
            ? new List<int>()
            : await db.Agents
                .Where(a => agentIds.Contains(a.Id))
                .Select(a => a.Id)
                .ToListAsync(ct);

        // Generate navigation links only for existing records
        string? Link(AuditLog a)
        {
            return (a.EntityType, Id(a)) switch
            {
                (nameof(Property), { } id)
                    when liveProps.Contains(id)
                    => $"/admin/properties/{id}",

                (nameof(Lead), { } id)
                    when liveLeads.Contains(id)
                    => $"/admin/leads/{id}",

                (nameof(Customer), { } id)
                    when liveCustomers.Contains(id)
                    => $"/admin/customers/{id}",

                (nameof(Agent), { } id)
                    when liveAgents.Contains(id)
                    => $"/admin/agents/{id}",

                (nameof(SiteVisit), _)
                    => "/admin/site-visits",

                (nameof(FollowUp), _)
                    => "/admin/follow-ups",

                (nameof(AppSetting), _)
                    => "/admin/settings",

                _ => null
            };
        }

        // Map database records to DTOs
        return rows
            .Select(a => new ActivityLogEntryDto(
                a.Id,
                a.Timestamp,
                EntityKeys[a.EntityType],
                Id(a),
                a.Action,
                a.Details ?? a.Action,
                a.UserName,
                Link(a)))
            .ToList();
    }


    // ───────────── Notifications ─────────────

    /// <summary>Overdue / due-today follow-ups, today's & tomorrow's visits and new leads (last 48 h). In-app only.</summary>
    public async Task<IReadOnlyList<AppNotificationDto>> NotificationsAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var today = BusinessTime.TodayStartUtc();
        var tomorrow = today.AddDays(1);
        var list = new List<AppNotificationDto>();
        var pending = FollowUps().Where(f => f.Status == FollowUpStatus.Pending);
        foreach (var f in await pending.Where(f => f.DueDate < now).OrderBy(f => f.DueDate).Take(8).Select(Projections.FollowUp(now)).ToListAsync(ct))
            list.Add(new($"fu-overdue-{f.Id}-{f.DueDate:yyyyMMddHHmm}", "red", "alert", "Follow-up overdue", $"{f.Title} · {f.CustomerName}", f.DueDate, "/admin/follow-ups",
                new() { ["bucket"] = f.DueDate < today ? "overdue" : "today" }));
        foreach (var f in await pending.Where(f => f.DueDate >= now && f.DueDate < tomorrow).OrderBy(f => f.DueDate).Take(6).Select(Projections.FollowUp(now)).ToListAsync(ct))
            list.Add(new($"fu-today-{f.Id}-{f.DueDate:yyyyMMddHHmm}", "orange", "clock", "Follow-up due today", $"{f.Title} · {f.CustomerName}", f.DueDate, "/admin/follow-ups",
                new() { ["bucket"] = "today" }));
        foreach (var v in await Visits().Where(v => (v.Status == SiteVisitStatus.Scheduled || v.Status == SiteVisitStatus.Confirmed) && v.VisitDate >= today && v.VisitDate < tomorrow.AddDays(1))
                     .OrderBy(v => v.VisitDate).Take(6).Select(Projections.SiteVisit).ToListAsync(ct))
            list.Add(new($"visit-{v.Id}-{v.VisitDate:yyyyMMddHHmm}", "blue", "calendar", v.VisitDate < tomorrow ? "Site visit today" : "Site visit tomorrow",
                $"{v.CustomerName} · {v.PropertyTitle}", v.VisitDate, "/admin/site-visits"));
        var since = now.AddDays(-2);
        foreach (var l in await Leads().Where(l => l.Status == LeadStatus.New && l.CreatedDate > since).OrderByDescending(l => l.CreatedDate).Take(6).Select(Projections.LeadItem).ToListAsync(ct))
            list.Add(new($"lead-{l.Id}", "green", "user-plus", l.AssignedAgentId.HasValue ? "New lead" : "New lead · unassigned",
                $"{l.CustomerName} · {l.PropertyTitle ?? l.Requirement ?? l.Source.Label()}", l.CreatedDate, $"/admin/leads/{l.Id}"));

        // QR visitor entry: new self-registrations still waiting for staff, and overdue visitor follow-ups.
        var visits = db.VisitorVisits.AsNoTracking().Where(v => v.Visitor != null && v.Property != null);
        if (AgentScope is { } me) visits = visits.Where(v => v.AssignedAgentId == me || v.Property!.AgentId == me);
        var recent = now.AddHours(-24);
        foreach (var v in await visits.Where(v => v.EntrySource == "QR" && v.Status == VisitorStatuses.Registered && v.VisitedAt > recent)
                     .OrderByDescending(v => v.VisitedAt).Take(8)
                     .Select(v => new { v.Id, v.VisitedAt, Name = v.Visitor!.FullName, Property = v.Property!.Title, Agent = v.AssignedAgentId }).ToListAsync(ct))
            list.Add(new($"visitor-{v.Id}", "teal", "user-plus", v.Agent.HasValue ? "New QR visitor" : "New QR visitor · unassigned",
                $"{v.Name} · {v.Property}", v.VisitedAt, "/admin/visitors", new() { ["visit"] = v.Id.ToString() }));
        foreach (var f in await visits.SelectMany(v => v.FollowUps).Where(f => f.Status == "Pending" && f.DueDate < now).OrderBy(f => f.DueDate).Take(6)
                     .Select(f => new { f.Id, f.VisitId, f.DueDate, Name = f.Visit!.Visitor!.FullName, f.FollowUpType }).ToListAsync(ct))
            list.Add(new($"visitor-fu-{f.Id}-{f.DueDate:yyyyMMddHHmm}", "red", "alert", "Visitor follow-up overdue", $"{f.FollowUpType} {f.Name}", f.DueDate,
                "/admin/visitors", new() { ["visit"] = f.VisitId.ToString() }));
        return list;
    }
}
