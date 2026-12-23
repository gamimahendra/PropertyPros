using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>
/// Reports calculated on the server from database data. Each report loads only the (scoped, date-filtered) rows it needs
/// and aggregates them here, returning the column / row / summary shape the Angular Reports screen renders and exports.
/// </summary>
public class ReportService(IAppDbContext db, ICurrentUser currentUser, IAuditService audit, BookingService bookings, IClock clock)
{
    public static readonly IReadOnlyList<ReportDefinitionDto> Definitions =
    [
        new("inventory-status", "Inventory by Status", "Available, under offer, sold, rented, draft and inactive listings", "pie", false),
        new("inventory-type", "Properties by Type", "Listings per property type, split by sale and rent", "building", false),
        new("sale-vs-rent", "Sale vs Rental", "Supply, closed deals and values for sale and rental listings", "compare", true),
        new("property-inventory", "Property Inventory", "All listings with price, status, views and enquiries", "list", false),
        new("lead-pipeline", "Leads by Status", "Leads by stage and stage-to-stage share", "funnel", true),
        new("conversion-summary", "Lead Conversion Summary", "Open, converted and lost leads with conversion and win rates", "trending-up", true),
        new("lead-sources", "Lead Sources", "Where leads come from and how well they convert", "target", true),
        new("monthly-enquiries", "Monthly Enquiry Trends", "New enquiries and conversions per month", "chart", true),
        new("visit-status", "Site Visits by Status", "Scheduled, confirmed, completed, cancelled and no-show visits", "calendar", true),
        new("site-visits", "Site Visits", "Every visit with status, rating and feedback", "calendar-check", true),
        new("follow-ups", "Follow-ups", "Calls, WhatsApp, emails and meetings", "phone", true),
        new("agent-performance", "Agent Performance", "Leads, visits, conversions and sales by agent", "award", true),
        new("sales", "Sales & Rentals", "Closed deals with value and commission", "rupee", true),
        new("location-inventory", "Location Summary", "Supply and average prices by locality", "map-pin", false),
        new("flat-availability", "Flat Inventory by Tower", "Available, reserved, booked, sold and blocked flats per tower", "grid", false),
        new("bookings", "Flat Bookings", "Reservations and bookings with price, received and outstanding", "file-text", true),
        new("collections", "Collections", "Customer payments received, by receipt", "rupee", true),
        new("outstanding", "Outstanding Payments", "Balance, overdue amount and next due date per booking", "clock", false)
    ];

    private static readonly PropertyStatus[] Public = [PropertyStatus.Available, PropertyStatus.UnderOffer];
    private static readonly PropertyType[] Commercial = [PropertyType.Office, PropertyType.Shop, PropertyType.Warehouse];
    private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");

    private static ReportColumnDto Col(string field, string caption, string type = "string", string? format = null) => new(field, caption, type, format);
    private static double Pct(int a, int b) => b == 0 ? 0 : Math.Round(a * 1000.0 / b) / 10;
    private static ReportSummaryItemDto S(string label, object value) => new(label, Convert.ToString(value, India) ?? "");
    private static decimal? Avg(IEnumerable<decimal> xs) { var l = xs.ToList(); return l.Count == 0 ? null : Math.Round(l.Average()); }

    public async Task<ReportResultDto> RunAsync(string key, ReportQuery q, CancellationToken ct)
    {
        var def = Definitions.FirstOrDefault(d => d.Key == key) ?? throw new NotFoundException("Report", key);
        var from = q.From ?? DateTime.MinValue;
        var to = q.To.HasValue ? DateRange.EndExclusive(q.To.Value) : DateTime.MaxValue;
        bool In(DateTime? d) => d.HasValue && d >= from && d < to;
        var scope = currentUser.IsAgent ? currentUser.AgentId : q.AgentId;

        var agents = await db.Agents.IgnoreSoftDelete().AsNoTracking().Select(a => new { a.Id, a.FullName, a.IsDeleted }).ToListAsync(ct);
        string AgentName(int? id) => agents.FirstOrDefault(a => a.Id == id)?.FullName ?? "Unassigned";
        var localities = await db.Localities.AsNoTracking().ToListAsync(ct);
        string LocalityName(int? id) => localities.FirstOrDefault(l => l.Id == id)?.Name ?? "";

        var propsQ = db.Properties.AsNoTracking();
        if (scope.HasValue) propsQ = propsQ.Where(p => p.AgentId == scope);
        var leadsQ = db.Leads.AsNoTracking();
        if (scope.HasValue) leadsQ = leadsQ.Where(l => l.AssignedAgentId == scope);

        var range = q.From.HasValue || q.To.HasValue
            ? $"{(q.From.HasValue ? BusinessTime.ToLocal(q.From.Value).ToString("dd MMM yyyy") : "Start")} – {(q.To.HasValue ? BusinessTime.ToLocal(q.To.Value).ToString("dd MMM yyyy") : "Today")}"
            : "All time";
        var subtitle = $"{(def.UsesDates ? range : "Current inventory")}{(scope.HasValue ? " · " + AgentName(scope) : "")} · generated {BusinessTime.ToLocal(DateTime.UtcNow):dd MMM yyyy, h:mm tt}";
        var result = new ReportResultDto { Key = def.Key, Title = def.Title, Subtitle = subtitle };

        switch (def.Key)
        {
            case "inventory-status":
            {
                var props = await propsQ.Select(p => new { p.Status, p.Purpose, p.Price }).ToListAsync(ct);
                var order = new[] { PropertyStatus.Draft, PropertyStatus.Available, PropertyStatus.UnderOffer, PropertyStatus.Sold, PropertyStatus.Rented, PropertyStatus.Inactive };
                var rows = order.Select(st =>
                {
                    var ps = props.Where(p => p.Status == st).ToList();
                    return Row(("status", st.Label()), ("listings", ps.Count), ("sale", ps.Count(p => p.Purpose == PropertyPurpose.Sale)),
                        ("rent", ps.Count(p => p.Purpose == PropertyPurpose.Rent)), ("share", Pct(ps.Count, props.Count)),
                        ("value", ps.Where(p => p.Purpose == PropertyPurpose.Sale).Sum(p => p.Price)));
                }).ToList();
                return result with
                {
                    Rows = rows,
                    Columns = [Col("status", "Status"), Col("listings", "Listings", "number"), Col("sale", "For sale", "number"), Col("rent", "For rent", "number"),
                        Col("share", "Share", "number", "percent"), Col("value", "Sale value", "number", "currency")],
                    Summary = [S("Listings", props.Count), S("On the website", props.Count(p => Public.Contains(p.Status))),
                        S("Under offer", props.Count(p => p.Status == PropertyStatus.UnderOffer)), S("Sold / Rented", props.Count(p => p.Status is PropertyStatus.Sold or PropertyStatus.Rented))]
                };
            }
            case "inventory-type":
            {
                var props = await propsQ.Select(p => new { p.PropertyType, p.Purpose, p.Status, p.Price }).ToListAsync(ct);
                var rows = Enum.GetValues<PropertyType>().Select(t =>
                {
                    var ps = props.Where(p => p.PropertyType == t).ToList();
                    return (t, ps);
                }).Where(x => x.ps.Count > 0).OrderByDescending(x => x.ps.Count).Select(x => Row(
                    ("type", TypeLabel(x.t)), ("listings", x.ps.Count), ("sale", x.ps.Count(p => p.Purpose == PropertyPurpose.Sale)), ("rent", x.ps.Count(p => p.Purpose == PropertyPurpose.Rent)),
                    ("available", x.ps.Count(p => Public.Contains(p.Status))), ("avgSale", Avg(x.ps.Where(p => p.Purpose == PropertyPurpose.Sale).Select(p => p.Price))),
                    ("avgRent", Avg(x.ps.Where(p => p.Purpose == PropertyPurpose.Rent).Select(p => p.Price))))).ToList();
                return result with
                {
                    Rows = rows,
                    Columns = [Col("type", "Type"), Col("listings", "Listings", "number"), Col("sale", "For sale", "number"), Col("rent", "For rent", "number"),
                        Col("available", "Available / under offer", "number"), Col("avgSale", "Avg sale price", "number", "currency"), Col("avgRent", "Avg rent / month", "number", "currency")],
                    Summary = [S("Types listed", rows.Count), S("Most listed", rows.FirstOrDefault()?["type"] ?? "—"), S("Commercial listings", props.Count(p => Commercial.Contains(p.PropertyType)))]
                };
            }
            case "sale-vs-rent":
            {
                var props = await propsQ.Select(p => new { p.Purpose, p.Status, p.Price }).ToListAsync(ct);
                var dealsQ = db.Deals.AsNoTracking().Where(d => d.ClosedDate >= from && d.ClosedDate < to);
                if (scope.HasValue) dealsQ = dealsQ.Where(d => d.AgentId == scope);
                var deals = await dealsQ.Select(d => new { d.DealType, d.DealValue }).ToListAsync(ct);
                var leads = await leadsQ.Where(l => l.CreatedDate >= from && l.CreatedDate < to).Select(l => l.Purpose).ToListAsync(ct);
                var rows = new[] { PropertyPurpose.Sale, PropertyPurpose.Rent }.Select(purpose =>
                {
                    var ps = props.Where(p => p.Purpose == purpose).ToList();
                    var ds = deals.Where(d => d.DealType == purpose).ToList();
                    return Row(("purpose", purpose == PropertyPurpose.Sale ? "Sale" : "Rental"), ("listings", ps.Count), ("available", ps.Count(p => Public.Contains(p.Status))),
                        ("closed", ps.Count(p => p.Status == (purpose == PropertyPurpose.Sale ? PropertyStatus.Sold : PropertyStatus.Rented))),
                        ("avgPrice", Avg(ps.Where(p => Public.Contains(p.Status)).Select(p => p.Price))), ("enquiries", leads.Count(l => l == purpose)),
                        ("deals", ds.Count), ("dealValue", ds.Sum(d => d.DealValue)));
                }).ToList();
                return result with
                {
                    Rows = rows,
                    Columns = [Col("purpose", "Purpose"), Col("listings", "Listings", "number"), Col("available", "Available", "number"), Col("closed", "Sold / Rented", "number"),
                        Col("avgPrice", "Avg asking price", "number", "currency"), Col("enquiries", "Enquiries (period)", "number"), Col("deals", "Deals (period)", "number"), Col("dealValue", "Deal value", "number", "currency")],
                    Summary = [S("Sale listings", rows[0]["listings"]!), S("Rental listings", rows[1]["listings"]!), S("Sale deals", rows[0]["deals"]!), S("Rental deals", rows[1]["deals"]!)]
                };
            }
            case "property-inventory":
            {
                var props = await propsQ.OrderByDescending(p => p.CreatedDate)
                    .Select(p => new { p.Id, p.PropertyCode, p.Title, p.PropertyType, p.Purpose, p.LocalityId, p.Price, p.AreaSqFt, p.Status, p.AgentId, p.ViewCount }).ToListAsync(ct);
                var ids = props.Select(p => p.Id).ToList();
                var enquiries = await db.Leads.AsNoTracking().Where(l => l.PropertyId != null && ids.Contains(l.PropertyId.Value))
                    .GroupBy(l => l.PropertyId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
                var rows = props.Select(p => Row(("code", p.PropertyCode), ("title", p.Title), ("type", TypeLabel(p.PropertyType)), ("purpose", p.Purpose == PropertyPurpose.Rent ? "Rent" : "Sale"),
                    ("locality", LocalityName(p.LocalityId)), ("price", p.Price), ("area", p.AreaSqFt), ("status", p.Status.Label()), ("agent", AgentName(p.AgentId)),
                    ("views", p.ViewCount), ("enquiries", enquiries.FirstOrDefault(e => e.Key == p.Id)?.Count ?? 0))).ToList();
                var available = props.Where(p => p.Status == PropertyStatus.Available).ToList();
                return result with
                {
                    Rows = rows,
                    Columns = [Col("code", "Code"), Col("title", "Title"), Col("type", "Type"), Col("purpose", "Purpose"), Col("locality", "Locality"), Col("price", "Price", "number", "currency"),
                        Col("area", "Area (sq.ft)", "number"), Col("status", "Status"), Col("agent", "Agent"), Col("views", "Views", "number"), Col("enquiries", "Enquiries", "number")],
                    Summary = [S("Listings", props.Count), S("Available", available.Count), S("Sold / Rented", props.Count(p => p.Status is PropertyStatus.Sold or PropertyStatus.Rented)),
                        S("Available sale value", PriceFormatter.Format(available.Where(p => p.Purpose == PropertyPurpose.Sale).Sum(p => p.Price)))]
                };
            }
            case "lead-pipeline":
            {
                var ls = await leadsQ.Where(l => l.CreatedDate >= from && l.CreatedDate < to).Select(l => new { l.Status, l.BudgetMin, l.BudgetMax }).ToListAsync(ct);
                var rows = DashboardService.PipelineOrder.Select(st =>
                {
                    var x = ls.Where(l => l.Status == st).ToList();
                    return Row(("stage", st.Label()), ("leads", x.Count), ("share", Pct(x.Count, ls.Count)), ("value", x.Sum(l => l.BudgetMax ?? l.BudgetMin ?? 0)));
                }).ToList();
                int conv = ls.Count(l => l.Status == LeadStatus.Converted), lost = ls.Count(l => l.Status == LeadStatus.Lost);
                return result with
                {
                    Rows = rows,
                    Columns = [Col("stage", "Stage"), Col("leads", "Leads", "number"), Col("share", "Share of leads", "number", "percent"), Col("value", "Budget value", "number", "currency")],
                    Summary = [S("Leads created", ls.Count), S("Open", ls.Count - conv - lost), S("Converted", conv), S("Win rate (closed)", Pct(conv, conv + lost) + "%")]
                };
            }
            case "conversion-summary":
            {
                var ls = await leadsQ.Where(l => l.CreatedDate >= from && l.CreatedDate < to).Select(l => new { l.Status, l.Purpose, l.Priority, l.CreatedDate, l.ConvertedDate }).ToListAsync(ct);
                Dictionary<string, object?> Group(string label, IEnumerable<dynamic> src)
                {
                    var xs = src.ToList();
                    var conv = xs.Where(l => (LeadStatus)l.Status == LeadStatus.Converted).ToList();
                    var lostN = xs.Count(l => (LeadStatus)l.Status == LeadStatus.Lost);
                    var days = conv.Where(l => l.ConvertedDate != null).Select(l => ((DateTime)l.ConvertedDate - (DateTime)l.CreatedDate).TotalDays).ToList();
                    return Row(("group", label), ("leads", xs.Count), ("open", xs.Count - conv.Count - lostN), ("converted", conv.Count), ("lost", lostN),
                        ("rate", Pct(conv.Count, xs.Count)), ("win", Pct(conv.Count, conv.Count + lostN)), ("days", days.Count == 0 ? null : (object)(int)Math.Round(days.Average())));
                }
                var rows = new List<Dictionary<string, object?>>
                {
                    Group("All leads", ls), Group("Buy enquiries", ls.Where(l => l.Purpose == PropertyPurpose.Sale)),
                    Group("Rent enquiries", ls.Where(l => l.Purpose == PropertyPurpose.Rent)), Group("Purpose not set", ls.Where(l => l.Purpose == null))
                };
                rows.AddRange(new[] { LeadPriority.Low, LeadPriority.Medium, LeadPriority.High, LeadPriority.Hot }.Select(p => Group($"{p} priority", ls.Where(l => l.Priority == p))));
                rows = rows.Where(r => (int)r["leads"]! > 0).ToList();
                var all = rows.FirstOrDefault();
                return result with
                {
                    Rows = rows,
                    Columns = [Col("group", "Group"), Col("leads", "Leads", "number"), Col("open", "Open", "number"), Col("converted", "Converted", "number"), Col("lost", "Lost", "number"),
                        Col("rate", "Conversion", "number", "percent"), Col("win", "Win rate (closed)", "number", "percent"), Col("days", "Avg days to convert", "number")],
                    Summary = [S("Leads", all?["leads"] ?? 0), S("Converted", all?["converted"] ?? 0), S("Conversion", (all?["rate"] ?? 0) + "%"), S("Win rate", (all?["win"] ?? 0) + "%")]
                };
            }
            case "lead-sources":
            {
                var ls = await leadsQ.Where(l => l.CreatedDate >= from && l.CreatedDate < to).Select(l => new { l.Source, l.Status }).ToListAsync(ct);
                var rows = Enum.GetValues<LeadSource>().Select(src =>
                {
                    var x = ls.Where(l => l.Source == src).ToList();
                    var c = x.Count(l => l.Status == LeadStatus.Converted);
                    return (count: x.Count, rate: Pct(c, x.Count), row: Row(("source", SourceLabel(src)), ("leads", x.Count), ("converted", c), ("lost", x.Count(l => l.Status == LeadStatus.Lost)), ("rate", Pct(c, x.Count))));
                }).Where(r => r.count > 0).OrderByDescending(r => r.count).ToList();
                return result with
                {
                    Rows = rows.Select(r => r.row).ToList(),
                    Columns = [Col("source", "Source"), Col("leads", "Leads", "number"), Col("converted", "Converted", "number"), Col("lost", "Lost", "number"), Col("rate", "Conversion", "number", "percent")],
                    Summary = [S("Leads", ls.Count), S("Top source", rows.FirstOrDefault().row?["source"] ?? "—"), S("Best converting", rows.OrderByDescending(r => r.rate).FirstOrDefault().row?["source"] ?? "—")]
                };
            }
            case "monthly-enquiries":
            {
                var startLocal = q.From.HasValue ? BusinessTime.ToLocal(q.From.Value) : BusinessTime.ToLocal(DateTime.UtcNow).AddMonths(-11);
                var endLocal = q.To.HasValue ? BusinessTime.ToLocal(q.To.Value) : BusinessTime.ToLocal(DateTime.UtcNow);
                var months = new List<DateTime>();
                for (var m = new DateTime(startLocal.Year, startLocal.Month, 1); m <= endLocal && months.Count < 36; m = m.AddMonths(1)) months.Add(m);
                var all = await leadsQ.Select(l => new { l.CreatedDate, l.Status, l.ConvertedDate, l.Source, l.PropertyId }).ToListAsync(ct);
                var ls = all.Where(l => In(l.CreatedDate)).ToList();
                bool Same(DateTime utc, DateTime m) { var d = BusinessTime.ToLocal(utc); return d.Year == m.Year && d.Month == m.Month; }
                var rows = months.Select(m =>
                {
                    var ms = ls.Where(l => Same(l.CreatedDate, m)).ToList();
                    return Row(("month", m.ToString("MMM yyyy")), ("enquiries", ms.Count), ("website", ms.Count(l => l.Source == LeadSource.Website)),
                        ("withProperty", ms.Count(l => l.PropertyId != null)), ("converted", all.Count(l => l.Status == LeadStatus.Converted && l.ConvertedDate.HasValue && Same(l.ConvertedDate.Value, m))),
                        ("rate", Pct(ms.Count(l => l.Status == LeadStatus.Converted), ms.Count)));
                }).ToList();
                var peak = rows.OrderByDescending(r => (int)r["enquiries"]!).FirstOrDefault();
                return result with
                {
                    Rows = rows,
                    Columns = [Col("month", "Month"), Col("enquiries", "New enquiries", "number"), Col("website", "From website", "number"), Col("withProperty", "About a listing", "number"),
                        Col("converted", "Converted in month", "number"), Col("rate", "Cohort conversion", "number", "percent")],
                    Summary = [S("Enquiries", ls.Count), S("Monthly average", rows.Count == 0 ? "0" : (ls.Count / (double)rows.Count).ToString("0.0", CultureInfo.InvariantCulture)),
                        S("Busiest month", peak is not null && (int)peak["enquiries"]! > 0 ? peak["month"]! : "—")]
                };
            }
            case "visit-status":
            {
                var vs = await VisitsQ(scope).Where(v => v.VisitDate >= from && v.VisitDate < to).Select(v => new { v.Status, v.VisitDate, v.Rating }).ToListAsync(ct);
                var now = DateTime.UtcNow;
                var rows = Enum.GetValues<SiteVisitStatus>().Select(st =>
                {
                    var x = vs.Where(v => v.Status == st).ToList();
                    var rated = x.Where(v => v.Rating.HasValue).ToList();
                    return Row(("status", st == SiteVisitStatus.NoShow ? "No Show" : st.ToString()), ("visits", x.Count), ("share", Pct(x.Count, vs.Count)),
                        ("upcoming", x.Count(v => v.VisitDate >= now)), ("rating", rated.Count == 0 ? null : (object)Math.Round(rated.Average(v => v.Rating!.Value), 1)));
                }).ToList();
                var done = vs.Count(v => v.Status == SiteVisitStatus.Completed);
                return result with
                {
                    Rows = rows,
                    Columns = [Col("status", "Status"), Col("visits", "Visits", "number"), Col("share", "Share", "number", "percent"), Col("upcoming", "Still upcoming", "number"), Col("rating", "Avg rating", "number")],
                    Summary = [S("Visits", vs.Count), S("Completed", done),
                        S("Completion rate", Pct(done, vs.Count(v => v.Status is SiteVisitStatus.Completed or SiteVisitStatus.NoShow or SiteVisitStatus.Cancelled)) + "%")]
                };
            }
            case "site-visits":
            {
                var vs = await VisitsQ(scope).Where(v => v.VisitDate >= from && v.VisitDate < to).OrderByDescending(v => v.VisitDate)
                    .Select(v => new { v.VisitDate, Customer = v.Customer!.FullName, Property = v.Property!.Title, v.Property.LocalityId, v.AgentId, v.Status, v.Rating, v.Feedback }).ToListAsync(ct);
                var rated = vs.Where(v => v.Rating.HasValue).ToList();
                return result with
                {
                    Rows = vs.Select(v => Row(("date", v.VisitDate), ("customer", v.Customer), ("property", v.Property), ("locality", LocalityName(v.LocalityId)), ("agent", AgentName(v.AgentId)),
                        ("status", v.Status == SiteVisitStatus.NoShow ? "No Show" : v.Status.ToString()), ("rating", v.Rating), ("feedback", v.Feedback))).ToList(),
                    Columns = [Col("date", "Date", "datetime"), Col("customer", "Customer"), Col("property", "Property"), Col("locality", "Locality"), Col("agent", "Agent"),
                        Col("status", "Status"), Col("rating", "Rating", "number"), Col("feedback", "Feedback")],
                    Summary = [S("Visits", vs.Count), S("Completed", vs.Count(v => v.Status == SiteVisitStatus.Completed)), S("No-shows", vs.Count(v => v.Status == SiteVisitStatus.NoShow)),
                        S("Avg rating", rated.Count == 0 ? "—" : $"{rated.Average(v => v.Rating!.Value):0.0} / 5")]
                };
            }
            case "follow-ups":
            {
                var fq = db.FollowUps.AsNoTracking().Where(f => f.DueDate >= from && f.DueDate < to && f.Customer != null && (f.LeadId == null || f.Lead != null));
                if (scope.HasValue) fq = fq.Where(f => f.Lead != null ? f.Lead.AssignedAgentId == scope : f.AssignedAgentId == scope);
                var fs = await fq.OrderByDescending(f => f.DueDate).Select(f => new
                {
                    f.DueDate, f.Title, f.FollowUpType, f.Priority, Customer = f.Customer!.FullName, Lead = f.Lead != null ? f.Lead.LeadCode : "Customer", f.AssignedAgentId, f.Status, f.Outcome
                }).ToListAsync(ct);
                var now = DateTime.UtcNow;
                var rows = fs.Select(f => Row(("due", f.DueDate), ("title", f.Title), ("type", f.FollowUpType.ToString()), ("priority", f.Priority.ToString()), ("customer", f.Customer), ("lead", f.Lead),
                    ("agent", AgentName(f.AssignedAgentId)), ("status", f.Status == FollowUpStatus.Pending && f.DueDate < now ? "Overdue" : f.Status.ToString()), ("outcome", f.Outcome))).ToList();
                return result with
                {
                    Rows = rows,
                    Columns = [Col("due", "Due", "datetime"), Col("title", "Title"), Col("type", "Type"), Col("priority", "Priority"), Col("customer", "Customer"), Col("lead", "Lead"),
                        Col("agent", "Agent"), Col("status", "Status"), Col("outcome", "Outcome")],
                    Summary = [S("Follow-ups", fs.Count), S("Completed", fs.Count(f => f.Status == FollowUpStatus.Completed)), S("Overdue", rows.Count(r => (string)r["status"]! == "Overdue"))]
                };
            }
            case "agent-performance":
            {
                var list = await db.Agents.AsNoTracking().Where(a => !scope.HasValue || a.Id == scope).Select(a => new { a.Id, a.FullName }).ToListAsync(ct);
                var ls = await leadsQ.Where(l => l.CreatedDate >= from && l.CreatedDate < to && l.AssignedAgentId != null).Select(l => new { l.AssignedAgentId, l.Status }).ToListAsync(ct);
                var deals = await db.Deals.AsNoTracking().Where(d => d.ClosedDate >= from && d.ClosedDate < to).Select(d => new { d.AgentId, d.DealValue, d.Commission }).ToListAsync(ct);
                var visits = await db.SiteVisits.AsNoTracking().Where(v => v.VisitDate >= from && v.VisitDate < to && v.Status == SiteVisitStatus.Completed).Select(v => v.AgentId).ToListAsync(ct);
                var listings = await db.Properties.AsNoTracking().Where(p => p.Status == PropertyStatus.Available || p.Status == PropertyStatus.UnderOffer).Select(p => p.AgentId).ToListAsync(ct);
                var rows = list.Select(a =>
                {
                    var al = ls.Where(l => l.AssignedAgentId == a.Id).ToList();
                    var ds = deals.Where(d => d.AgentId == a.Id).ToList();
                    var closed = al.Count(l => l.Status is LeadStatus.Converted or LeadStatus.Lost);
                    return Row(("agent", a.FullName), ("properties", listings.Count(x => x == a.Id)), ("leads", al.Count), ("visits", visits.Count(x => x == a.Id)), ("deals", ds.Count),
                        ("sales", ds.Sum(d => d.DealValue)), ("commission", ds.Sum(d => d.Commission ?? 0)), ("rate", Pct(al.Count(l => l.Status == LeadStatus.Converted), closed)));
                }).OrderByDescending(r => (decimal)r["sales"]!).ToList();
                var top = rows.FirstOrDefault();
                return result with
                {
                    Rows = rows,
                    Columns = [Col("agent", "Agent"), Col("properties", "Available listings", "number"), Col("leads", "Leads", "number"), Col("visits", "Visits done", "number"),
                        Col("deals", "Deals", "number"), Col("sales", "Sales value", "number", "currency"), Col("commission", "Commission", "number", "currency"), Col("rate", "Win rate", "number", "percent")],
                    Summary = [S("Agents", rows.Count), S("Deals", rows.Sum(r => (int)r["deals"]!)), S("Sales value", PriceFormatter.Format(rows.Sum(r => (decimal)r["sales"]!))),
                        S("Top performer", top is not null && (decimal)top["sales"]! > 0 ? top["agent"]! : "—")]
                };
            }
            case "sales":
            {
                var dq = db.Deals.AsNoTracking().Where(d => d.ClosedDate >= from && d.ClosedDate < to);
                if (scope.HasValue) dq = dq.Where(d => d.AgentId == scope);
                var ds = await dq.OrderByDescending(d => d.ClosedDate).Select(d => new
                {
                    d.ClosedDate, Code = d.Property!.PropertyCode, Property = d.Property.Title, d.Property.LocalityId, Customer = d.Customer!.FullName, d.AgentId, d.DealType, d.DealValue, d.Commission
                }).ToListAsync(ct);
                return result with
                {
                    Rows = ds.Select(d => Row(("date", d.ClosedDate), ("code", d.Code), ("property", d.Property), ("locality", LocalityName(d.LocalityId)), ("customer", d.Customer),
                        ("agent", AgentName(d.AgentId)), ("type", d.DealType == PropertyPurpose.Rent ? "Rental" : "Sale"), ("value", d.DealValue), ("commission", d.Commission))).ToList(),
                    Columns = [Col("date", "Closed", "date"), Col("code", "Code"), Col("property", "Property"), Col("locality", "Locality"), Col("customer", "Customer"), Col("agent", "Agent"),
                        Col("type", "Type"), Col("value", "Deal value", "number", "currency"), Col("commission", "Commission", "number", "currency")],
                    Summary = [S("Deals", ds.Count), S("Sales value", PriceFormatter.Format(ds.Where(d => d.DealType == PropertyPurpose.Sale).Sum(d => d.DealValue))),
                        S("Rentals", ds.Count(d => d.DealType == PropertyPurpose.Rent)), S("Commission", PriceFormatter.Format(ds.Sum(d => d.Commission ?? 0)))]
                };
            }
            case "flat-availability":
            {
                var units = await propsQ.Where(p => p.ProjectId != null).Select(p => new
                {
                    Project = p.Project!.Name, Tower = p.Building != null ? p.Building.Name : "—", p.Status, p.IsBlocked, p.Price,
                    Booking = db.Bookings.Where(b => b.PropertyId == p.Id && BookingStatuses.Active.Contains(b.Status)).Select(b => b.Status).FirstOrDefault()
                }).ToListAsync(ct);
                var rows = units.GroupBy(u => new { u.Project, u.Tower }).OrderBy(g => g.Key.Project).ThenBy(g => g.Key.Tower).Select(g =>
                {
                    var st = g.Select(u => InventoryRules.UnitStatus(u.Status, u.IsBlocked, u.Booking)).ToList();
                    int N(string s) => st.Count(x => x == s);
                    return Row(("project", g.Key.Project), ("tower", g.Key.Tower), ("flats", st.Count), ("available", N(UnitStatuses.Available)), ("reserved", N(UnitStatuses.Reserved)),
                        ("booked", N(UnitStatuses.BookingInProgress)), ("sold", N(UnitStatuses.Sold)), ("blocked", N(UnitStatuses.Blocked)), ("value", g.Sum(u => u.Price)));
                }).ToList();
                int T(string f) => rows.Sum(r => (int)r[f]!);
                return result with
                {
                    Rows = rows,
                    Columns = [Col("project", "Project"), Col("tower", "Tower"), Col("flats", "Flats", "number"), Col("available", "Available", "number"), Col("reserved", "Reserved", "number"),
                        Col("booked", "Booked", "number"), Col("sold", "Sold", "number"), Col("blocked", "Blocked", "number"), Col("value", "List value", "number", "currency")],
                    Summary = [S("Flats", T("flats")), S("Available", T("available")), S("Booked", T("booked")), S("Sold", T("sold"))]
                };
            }
            case "bookings" or "outstanding" or "collections":
            {
                if (!InventoryAccess.CanSeeFinancials(currentUser)) throw new ForbiddenException();
                DateOnly? fromDay = q.From.HasValue ? DateOnly.FromDateTime(BusinessTime.ToLocal(q.From.Value)) : null, toDay = q.To.HasValue ? DateOnly.FromDateTime(BusinessTime.ToLocal(q.To.Value)) : null;
                return def.Key == "collections" ? await CollectionsAsync(result, scope, fromDay, toDay, ct) : await BookingsAsync(result, def.Key == "outstanding", scope, fromDay, toDay, ct);
            }
            default: // location-inventory
            {
                var props = await propsQ.Select(p => new { p.LocalityId, p.Purpose, p.Status, p.Price, p.AreaSqFt }).ToListAsync(ct);
                var rows = localities.Select(l =>
                {
                    var ps = props.Where(p => p.LocalityId == l.Id).ToList();
                    var sale = ps.Where(p => p.Purpose == PropertyPurpose.Sale && Public.Contains(p.Status)).ToList();
                    var rent = ps.Where(p => p.Purpose == PropertyPurpose.Rent && Public.Contains(p.Status)).ToList();
                    return (count: ps.Count, row: Row(("locality", l.Name), ("city", l.City), ("listings", ps.Count), ("active", sale.Count + rent.Count),
                        ("closed", ps.Count(p => p.Status is PropertyStatus.Sold or PropertyStatus.Rented)), ("avgSale", Avg(sale.Select(p => p.Price))),
                        ("avgSqft", Avg(sale.Where(p => p.AreaSqFt > 0).Select(p => p.Price / p.AreaSqFt))), ("avgRent", Avg(rent.Select(p => p.Price)))));
                }).Where(r => r.count > 0).OrderByDescending(r => r.count).Select(r => r.row).ToList();
                return result with
                {
                    Rows = rows,
                    Columns = [Col("locality", "Locality"), Col("city", "City"), Col("listings", "Listings", "number"), Col("active", "Available", "number"), Col("closed", "Sold/Rented", "number"),
                        Col("avgSale", "Avg sale price", "number", "currency"), Col("avgSqft", "Avg ₹/sq.ft", "number", "currency"), Col("avgRent", "Avg rent", "number", "currency")],
                    Summary = [S("Localities", rows.Count), S("Most supply", rows.FirstOrDefault()?["locality"] ?? "—")]
                };
            }
        }
    }

    private static string BookingLabel(string s) => s switch { BookingStatuses.Booked => "Booking in progress", BookingStatuses.Completed => "Sold", _ => s };
    private static string FlatLabel(string? tower, string? wing, string? unit) => string.Join(" · ", new[] { tower, wing is null ? null : $"Wing {wing}", unit }.Where(x => !string.IsNullOrEmpty(x)));

    /// <summary>One row per booking. The outstanding report keeps open bookings with a balance and adds what is overdue on the payment schedule.</summary>
    private async Task<ReportResultDto> BookingsAsync(ReportResultDto result, bool outstandingOnly, int? agentId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        await bookings.ExpireReservationsAsync(ct);
        var bq = db.Bookings.AsNoTracking();
        if (agentId.HasValue) bq = bq.Where(b => b.AgentId == agentId);
        if (outstandingOnly) bq = bq.Where(b => b.Status == BookingStatuses.Booked || b.Status == BookingStatuses.Completed);
        else
        {
            if (from is { } f) bq = bq.Where(b => b.BookingDate >= f);
            if (to is { } t) bq = bq.Where(b => b.BookingDate <= t);
        }
        var list = await bookings.MapAsync(await bq.OrderByDescending(b => b.Id).Select(b => b.Id).ToListAsync(ct), includeLines: false, ct);
        if (!outstandingOnly)
        {
            var live = list.Where(b => b.Status is BookingStatuses.Booked or BookingStatuses.Completed).ToList();
            return result with
            {
                Rows = list.Select(b => Row(("date", b.BookingDate), ("number", b.BookingNumber), ("customer", b.CustomerName), ("project", b.ProjectName), ("flat", FlatLabel(b.BuildingName, b.Wing, b.UnitNumber)),
                    ("agent", b.AgentName ?? "Unassigned"), ("status", BookingLabel(b.Status)), ("price", b.FinalPrice), ("paid", b.Paid), ("due", b.Outstanding))).ToList(),
                Columns = [Col("date", "Booked on", "date"), Col("number", "Booking"), Col("customer", "Customer"), Col("project", "Project"), Col("flat", "Flat"), Col("agent", "Agent"), Col("status", "Status"),
                    Col("price", "Final price", "number", "currency"), Col("paid", "Received", "number", "currency"), Col("due", "Outstanding", "number", "currency")],
                Summary = [S("Bookings", live.Count), S("Booking value", PriceFormatter.Format(live.Sum(b => b.FinalPrice ?? 0))), S("Received", PriceFormatter.Format(live.Sum(b => b.Paid ?? 0))),
                    S("Outstanding", PriceFormatter.Format(live.Sum(b => b.Outstanding ?? 0)))]
            };
        }
        var open = list.Where(b => b.Outstanding > 0).ToList();
        var today = clock.Today;
        var dues = (await bookings.InstallmentsAsync(open.Select(b => b.Id).ToList(), ct)).Where(i => i.Dto.Pending > 0).ToLookup(i => i.BookingId, i => i.Dto);
        decimal Overdue(int id) => dues[id].Where(i => i.DueDate < today).Sum(i => i.Pending);
        return result with
        {
            Rows = open.OrderByDescending(b => Overdue(b.Id)).ThenByDescending(b => b.Outstanding).Select(b => Row(("number", b.BookingNumber), ("customer", b.CustomerName), ("phone", b.CustomerPhone),
                ("project", b.ProjectName), ("flat", FlatLabel(b.BuildingName, b.Wing, b.UnitNumber)), ("agent", b.AgentName ?? "Unassigned"), ("price", b.FinalPrice), ("paid", b.Paid), ("due", b.Outstanding),
                ("overdue", Overdue(b.Id)), ("next", dues[b.Id].Select(i => (DateOnly?)i.DueDate).Min()))).ToList(),
            Columns = [Col("number", "Booking"), Col("customer", "Customer"), Col("phone", "Phone"), Col("project", "Project"), Col("flat", "Flat"), Col("agent", "Agent"),
                Col("price", "Final price", "number", "currency"), Col("paid", "Received", "number", "currency"), Col("due", "Outstanding", "number", "currency"),
                Col("overdue", "Overdue", "number", "currency"), Col("next", "Next due", "date")],
            Summary = [S("Bookings with balance", open.Count), S("Outstanding", PriceFormatter.Format(open.Sum(b => b.Outstanding ?? 0))), S("Overdue", PriceFormatter.Format(open.Sum(b => Overdue(b.Id))))]
        };
    }

    /// <summary>One row per receipt. Reversed payments stay visible but are not counted; cash receipts are listed for administrators only.</summary>
    private async Task<ReportResultDto> CollectionsAsync(ReportResultDto result, int? agentId, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var pq = db.CustomerPayments.AsNoTracking();
        if (agentId.HasValue) pq = pq.Where(p => p.Booking!.AgentId == agentId);
        if (from is { } f) pq = pq.Where(p => p.PaymentDate >= f);
        if (to is { } t) pq = pq.Where(p => p.PaymentDate <= t);
        var showCash = InventoryAccess.CanSeeCash(currentUser);
        var hidden = !showCash && await pq.AnyAsync(p => p.Method == PaymentMethods.Cash, ct);
        if (!showCash) pq = pq.Where(p => p.Method != PaymentMethods.Cash);
        var ps = await pq.OrderByDescending(p => p.PaymentDate).ThenByDescending(p => p.Id).Select(p => new
        {
            p.PaymentDate, p.ReceiptNumber, Customer = p.Customer!.FullName, p.Booking!.BookingNumber, Tower = p.Booking.Property!.Building != null ? p.Booking.Property.Building.Name : null,
            p.Booking.Property.Wing, p.Booking.Property.UnitNumber, Installment = p.Installment != null ? p.Installment.Title : null, p.Method, p.Reference, p.Status, p.Amount
        }).ToListAsync(ct);
        var got = ps.Where(p => p.Status == CustomerPaymentStatuses.Received).ToList();
        return result with
        {
            Subtitle = result.Subtitle + (hidden ? " · cash receipts are visible to administrators only" : ""),
            Rows = ps.Select(p => Row(("date", p.PaymentDate), ("receipt", p.ReceiptNumber), ("customer", p.Customer), ("booking", p.BookingNumber), ("flat", FlatLabel(p.Tower, p.Wing, p.UnitNumber)),
                ("installment", p.Installment), ("method", p.Method), ("reference", p.Reference), ("status", p.Status), ("amount", p.Amount))).ToList(),
            Columns = [Col("date", "Paid on", "date"), Col("receipt", "Receipt"), Col("customer", "Customer"), Col("booking", "Booking"), Col("flat", "Flat"), Col("installment", "Installment"),
                Col("method", "Method"), Col("reference", "Reference"), Col("status", "Status"), Col("amount", "Amount", "number", "currency")],
            Summary = [S("Receipts", got.Count), S("Collected", PriceFormatter.Format(got.Sum(p => p.Amount))), S("Reversed", ps.Count - got.Count)]
        };
    }

    private IQueryable<SiteVisit> VisitsQ(int? scope)
    {
        var q = db.SiteVisits.AsNoTracking();
        return scope.HasValue ? q.Where(v => v.AgentId == scope) : q;
    }

    public async Task<(byte[] Content, string FileName)> ExportCsvAsync(string key, ReportQuery q, CancellationToken ct)
    {
        var report = await RunAsync(key, q, ct);
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", report.Columns.Select(c => Csv(c.Caption))));
        foreach (var row in report.Rows)
            sb.AppendLine(string.Join(",", report.Columns.Select(c => Csv(FormatCell(row.GetValueOrDefault(c.Field))))));
        await audit.LogAsync("ReportExported", "Report", key, $"CSV · {report.Rows.Count} rows", ct);
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return (bytes, $"{key}-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    public Task LogClientExportAsync(string key, string format, CancellationToken ct) =>
        audit.LogAsync("ReportExported", "Report", key, format.ToUpperInvariant(), ct);

    private static Dictionary<string, object?> Row(params (string Key, object? Value)[] cells) => cells.ToDictionary(c => c.Key, c => c.Value);

    private static string TypeLabel(PropertyType t) => t switch
    {
        PropertyType.IndependentHouse => "Independent House", PropertyType.Plot => "Plot / Land", PropertyType.Office => "Office Space",
        PropertyType.Shop => "Shop / Showroom", _ => t.ToString()
    };

    private static string SourceLabel(LeadSource s) => s switch
    {
        LeadSource.Direct => "Direct / Walk-in", LeadSource.PropertyPortal => "Property Portal", _ => s.ToString()
    };

    private static string FormatCell(object? v) => v switch
    {
        null => "",
        DateTime d => BusinessTime.ToLocal(d).ToString("dd-MMM-yyyy HH:mm", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("dd-MMM-yyyy", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.##", CultureInfo.InvariantCulture),
        double x => x.ToString("0.##", CultureInfo.InvariantCulture),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""
    };

    private static string Csv(string value)
    {
        // Prevent CSV/formula injection when opened in Excel.
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return value.Contains(',') || value.Contains('"') || value.Contains('\n') ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }
}
