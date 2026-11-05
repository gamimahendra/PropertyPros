using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>
/// Keeps the denormalised lead columns (NextFollowUpAt, LastContactAt) in step with follow-ups and activities,
/// so list screens, dashboards and SQL reports can read them directly.
/// </summary>
public static class CrmSync
{
    /// <summary>Activities that count as contact with the customer.</summary>
    public static readonly LeadActivityType[] ContactTypes =
    [
        LeadActivityType.Call, LeadActivityType.WhatsApp, LeadActivityType.Email, LeadActivityType.Meeting,
        LeadActivityType.StatusChanged, LeadActivityType.SiteVisit, LeadActivityType.Converted
    ];

    /// <summary>Recomputes next follow-up / last contact for the given leads from saved data, then saves.</summary>
    public static async Task RefreshLeadsAsync(IAppDbContext db, IEnumerable<int?> leadIds, CancellationToken ct)
    {
        var ids = leadIds.Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        if (ids.Count == 0) return;
        var leads = await db.Leads.IgnoreQueryFilters().Where(l => ids.Contains(l.Id)).ToListAsync(ct);
        var next = await db.FollowUps.Where(f => f.LeadId != null && ids.Contains(f.LeadId.Value) && f.Status == FollowUpStatus.Pending)
            .GroupBy(f => f.LeadId).Select(g => new { Id = g.Key, Due = g.Min(f => f.DueDate) }).ToListAsync(ct);
        var contacted = await db.LeadActivities.Where(a => ids.Contains(a.LeadId) && ContactTypes.Contains(a.ActivityType))
            .GroupBy(a => a.LeadId).Select(g => new { Id = g.Key, At = g.Max(a => a.CreatedDate) }).ToListAsync(ct);
        foreach (var l in leads)
        {
            l.NextFollowUpDate = next.FirstOrDefault(n => n.Id == l.Id)?.Due;
            l.LastContactDate = contacted.FirstOrDefault(c => c.Id == l.Id)?.At;
        }
        await db.SaveChangesAsync(ct);
    }

    public static string Label(this LeadStatus s) => s switch { LeadStatus.SiteVisit => "Site Visit", _ => s.ToString() };
    public static string Label(this PropertyStatus s) => s switch { PropertyStatus.UnderOffer => "Under Offer", _ => s.ToString() };

    public static string Fmt(DateTime utc) => BusinessTime.ToLocal(utc).ToString("dd MMM, h:mm tt");
}
