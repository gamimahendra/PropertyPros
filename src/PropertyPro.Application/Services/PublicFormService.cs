using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Dtos;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>
/// Turns website submissions (enquiry, schedule visit, list your property, contact) into CRM records:
/// a de-duplicated customer + a lead (+ a tentative site visit and a follow-up) assigned to the listing agent.
/// </summary>
public class PublicFormService(IAppDbContext db, IAuditService audit, ITenantContext tenant, ISubscriptionAccess access)
{
    /// <summary>
    /// Website forms land in the CRM of the organization that owns the listing (only listings that are publicly visible
    /// can be found), or in the PropertyPro internal office's CRM when no listing is involved.
    /// </summary>
    private async Task<IDisposable> ScopeAsync(int? organizationId, CancellationToken ct)
    {
        var internalId = await access.InternalOrganizationIdAsync(ct);
        var id = organizationId ?? internalId;
        return tenant.Use(id, id == internalId);
    }

    public async Task<PublicSubmitResult> EnquiryAsync(EnquiryRequest r, CancellationToken ct)
    {
        RejectBots(r.Website);
        if (r.BudgetMin.HasValue && r.BudgetMax.HasValue && r.BudgetMin > r.BudgetMax) (r.BudgetMin, r.BudgetMax) = (r.BudgetMax, r.BudgetMin);
        if (r.BudgetMin < 0 || r.BudgetMax < 0) throw new ValidationException("budgetMin", "Budget cannot be negative.");
        Property? property = null;
        if (r.PropertyId.HasValue)
            property = await db.Properties.Include(p => p.Locality).FirstOrDefaultAsync(p => p.Id == r.PropertyId && (p.Status == PropertyStatus.Available || p.Status == PropertyStatus.UnderOffer), ct)
                       ?? throw new ValidationException("propertyId", "This property is no longer available.");
        using var scope = await ScopeAsync(property?.OrganizationId, ct);
        var customer = await UpsertCustomerAsync(r.Name, r.Phone, r.Email, r.Purpose == PropertyPurpose.Rent || property?.Purpose == PropertyPurpose.Rent ? CustomerType.Tenant : CustomerType.Buyer, r.Source, property?.AgentId, ct);
        if (string.IsNullOrWhiteSpace(customer.Requirement) && property is null && !string.IsNullOrWhiteSpace(r.Message))
            customer.Requirement = r.Message.Trim();
        if (r.BudgetMin.HasValue || r.BudgetMax.HasValue) { customer.BudgetMin = r.BudgetMin; customer.BudgetMax = r.BudgetMax; }
        if (!string.IsNullOrWhiteSpace(r.PreferredLocation)) customer.PreferredLocation = r.PreferredLocation;

        var lead = await CreateLeadAsync(customer, property, r.Source,
            property != null ? $"Enquiry for {property.Title}" : r.Message?.Trim() ?? "General enquiry",
            r.Message, r.Purpose ?? property?.Purpose, r.PropertyType ?? property?.PropertyType, r.Bhk ?? property?.Bhk,
            r.BudgetMin, r.BudgetMax ?? (r.BudgetMin is null || property?.Price >= r.BudgetMin ? property?.Price : null), r.PreferredLocation ?? property?.Locality?.Name, LeadPriority.High, ct);
        return new PublicSubmitResult(lead.LeadCode, "Thank you! Our property expert will call you shortly.");
    }

    public async Task<PublicSubmitResult> VisitRequestAsync(VisitRequest r, CancellationToken ct)
    {
        RejectBots(r.Website);
        Guard.Against(r.PreferredDate < DateTime.UtcNow.AddHours(1), "preferredDate", "Choose a date and time at least an hour from now.");
        Guard.Against(r.PreferredDate > DateTime.UtcNow.AddDays(60), "preferredDate", "Visits can be scheduled up to 60 days ahead.");
        var property = await db.Properties.Include(p => p.Locality).FirstOrDefaultAsync(p => p.Id == r.PropertyId && (p.Status == PropertyStatus.Available || p.Status == PropertyStatus.UnderOffer), ct)
                       ?? throw new ValidationException("propertyId", "This property is no longer available.");
        using var scope = await ScopeAsync(property.OrganizationId, ct);
        var customer = await UpsertCustomerAsync(r.Name, r.Phone, r.Email, property.Purpose == PropertyPurpose.Rent ? CustomerType.Tenant : CustomerType.Buyer, LeadSource.Website, property.AgentId, ct);
        var lead = await CreateLeadAsync(customer, property, LeadSource.Website, $"Site visit request · {property.Title}", r.Message,
            property.Purpose, property.PropertyType, property.Bhk, null, property.Price, property.Locality?.Name, LeadPriority.Hot, ct);
        lead.Status = LeadStatus.SiteVisit;
        var visit = new SiteVisit
        {
            CustomerId = customer.Id, PropertyId = property.Id, LeadId = lead.Id, AgentId = property.AgentId,
            VisitDate = r.PreferredDate, Status = SiteVisitStatus.Scheduled, DurationMinutes = 60,
            Notes = "Requested from website — confirm with customer." + (string.IsNullOrWhiteSpace(r.Message) ? "" : $" Message: {r.Message.Trim()}")
        };
        db.SiteVisits.Add(visit);
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Scheduled", nameof(SiteVisit), visit.Id, $"Site visit requested on the website by {customer.FullName} for {property.Title} ({CrmSync.Fmt(visit.VisitDate)}).", ct, userName: "Website");
        return new PublicSubmitResult(lead.LeadCode, "Your visit request is received. The agent will call to confirm the slot.");
    }

    public async Task<PublicSubmitResult> ListPropertyAsync(ListPropertyRequest r, CancellationToken ct)
    {
        RejectBots(r.Website);
        using var scope = await ScopeAsync(null, ct);
        var customer = await UpsertCustomerAsync(r.Name, r.Phone, r.Email, r.Purpose == PropertyPurpose.Rent ? CustomerType.Landlord : CustomerType.Seller, LeadSource.Website, null, ct);
        var requirement = $"Wants to {(r.Purpose == PropertyPurpose.Rent ? "rent out" : "sell")} {(r.Bhk.HasValue ? r.Bhk + " BHK " : "")}{r.PropertyType} in {r.Location}" +
                          (r.AreaSqFt.HasValue ? $", {r.AreaSqFt} sq.ft" : "") + (r.ExpectedPrice.HasValue ? $", expecting {PriceFormatter.Format(r.ExpectedPrice.Value)}" : "");
        customer.Requirement = requirement;
        var lead = await CreateLeadAsync(customer, null, LeadSource.Website, requirement, r.Details, r.Purpose, r.PropertyType, r.Bhk,
            null, r.ExpectedPrice, r.Location, LeadPriority.High, ct);
        return new PublicSubmitResult(lead.LeadCode, "Thanks for listing with us! A listing manager will contact you within 24 hours.");
    }

    public async Task<PublicSubmitResult> ContactAsync(ContactRequest r, CancellationToken ct)
    {
        RejectBots(r.Website);
        using var scope = await ScopeAsync(null, ct);
        var customer = await UpsertCustomerAsync(r.Name, r.Phone, r.Email, CustomerType.Buyer, LeadSource.Website, null, ct);
        var lead = await CreateLeadAsync(customer, null, LeadSource.Website, r.Subject.Trim(), r.Message, null, null, null, null, null, null, LeadPriority.Medium, ct);
        return new PublicSubmitResult(lead.LeadCode, "Thanks for reaching out. We'll get back to you within one business day.");
    }

    private static void RejectBots(string? honeypot)
    {
        if (!string.IsNullOrEmpty(honeypot)) throw new ValidationException("form", "Submission rejected.");
    }

    private async Task<Customer> UpsertCustomerAsync(string name, string phone, string? email, CustomerType type, LeadSource source, int? agentId, CancellationToken ct)
    {
        var normalizedPhone = phone.Trim();
        var customer = await CustomerService.FindByPhoneAsync(db, normalizedPhone, ct);
        var isNew = customer is null;
        if (customer is null)
        {
            customer = new Customer
            {
                FullName = name.Trim(), Phone = normalizedPhone, Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim(), CustomerType = type, Source = source,
                City = "Ahmedabad", AssignedAgentId = agentId
            };
            db.Customers.Add(customer);
        }
        else if (string.IsNullOrWhiteSpace(customer.Email) && !string.IsNullOrWhiteSpace(email))
        {
            customer.Email = email.Trim();
        }
        customer.LastActivityDate = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (isNew) await audit.LogAsync("Created", nameof(Customer), customer.Id, $"Customer {customer.FullName} added from the website.", ct, userName: "Website");
        return customer;
    }

    private async Task<Lead> CreateLeadAsync(Customer customer, Property? property, LeadSource source, string requirement, string? message,
        PropertyPurpose? purpose, PropertyType? type, int? bhk, decimal? budgetMin, decimal? budgetMax, string? location, LeadPriority priority, CancellationToken ct)
    {
        var lead = new Lead
        {
            CustomerId = customer.Id, PropertyId = property?.Id, Requirement = requirement.Length > 500 ? requirement[..500] : requirement,
            Notes = message?.Trim(), Purpose = purpose, PropertyType = type, Bhk = bhk, BudgetMin = budgetMin, BudgetMax = budgetMax,
            PreferredLocation = location, Source = source, Priority = priority, Status = LeadStatus.New,
            AssignedAgentId = property?.AgentId ?? customer.AssignedAgentId, NextFollowUpDate = DateTime.UtcNow.AddHours(2),
            StatusChangedDate = DateTime.UtcNow, LeadCode = $"TMP-{Guid.NewGuid():N}"[..20]
        };
        if (property != null && string.IsNullOrWhiteSpace(customer.PreferredPropertyTypes)) customer.PreferredPropertyTypes = property.PropertyType.ToString();
        db.Leads.Add(lead);
        await db.SaveChangesAsync(ct);
        lead.LeadCode = $"LD-{lead.Id:00000}";
        db.LeadActivities.Add(new LeadActivity { LeadId = lead.Id, ActivityType = LeadActivityType.Created, Description = $"Lead created from the website: {requirement}" });
        db.FollowUps.Add(new FollowUp
        {
            LeadId = lead.Id, CustomerId = customer.Id, AssignedAgentId = lead.AssignedAgentId, FollowUpType = FollowUpType.Call,
            Title = $"Call back {customer.FullName}", Priority = priority,
            DueDate = lead.NextFollowUpDate!.Value, Status = FollowUpStatus.Pending, Notes = "New website enquiry — call back within 2 hours."
        });
        await db.SaveChangesAsync(ct);
        await audit.LogAsync("Created", nameof(Lead), lead.Id, $"{lead.LeadCode} ({customer.FullName}): Lead created from the website.", ct, userName: "Website");
        return lead;
    }
}
