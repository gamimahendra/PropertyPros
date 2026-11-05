using System.Linq.Expressions;
using PropertyPro.Application.Dtos;
using PropertyPro.Domain.Entities;
using PropertyPro.Domain.Enums;

namespace PropertyPro.Application.Services;

/// <summary>
/// EF Core–translatable projections. Navigation access is null-guarded so the same expressions
/// work for SQL translation and in-memory evaluation.
/// </summary>
public static class Projections
{
    public static readonly Expression<Func<Property, PropertyCardDto>> PropertyCard = p => new PropertyCardDto
    {
        Id = p.Id,
        Slug = p.Slug,
        PropertyCode = p.PropertyCode,
        Title = p.Title,
        PropertyType = p.PropertyType,
        Purpose = p.Purpose,
        Price = p.Price,
        AreaSqFt = p.AreaSqFt,
        Bhk = p.Bhk,
        Bathrooms = p.Bathrooms,
        Parking = p.Parking,
        Furnishing = p.Furnishing,
        Possession = p.Possession,
        Locality = p.Locality != null ? p.Locality.Name : "",
        City = p.City,
        Latitude = p.Latitude,
        Longitude = p.Longitude,
        CoverImageUrl = p.Media
            .Where(m => m.MediaType == MediaType.Image)
            .OrderByDescending(m => m.IsCover).ThenBy(m => m.SortOrder)
            .Select(m => m.Url).FirstOrDefault(),
        ImageCount = p.Media.Count(m => m.MediaType == MediaType.Image),
        Status = p.Status,
        IsVerified = p.IsVerified,
        IsFeatured = p.IsFeatured,
        IsProject = p.IsProject,
        AgentId = p.AgentId,
        AgentName = p.Agent != null ? p.Agent.FullName : null,
        AgentPhone = p.Agent != null ? p.Agent.Phone : null,
        AgentWhatsApp = p.Agent != null ? p.Agent.WhatsApp : null,
        CreatedDate = p.CreatedDate
    };

    public static readonly Expression<Func<Lead, LeadListItemDto>> LeadItem = l => new LeadListItemDto
    {
        Id = l.Id,
        LeadCode = l.LeadCode,
        CustomerId = l.CustomerId,
        CustomerName = l.Customer != null ? l.Customer.FullName : "",
        CustomerPhone = l.Customer != null ? l.Customer.Phone : "",
        CustomerEmail = l.Customer != null ? l.Customer.Email : null,
        PropertyId = l.PropertyId,
        PropertyTitle = l.Property != null ? l.Property.Title : null,
        PropertySlug = l.Property != null ? l.Property.Slug : null,
        Requirement = l.Requirement,
        Purpose = l.Purpose,
        BudgetMin = l.BudgetMin,
        BudgetMax = l.BudgetMax,
        PreferredLocation = l.PreferredLocation,
        PropertyType = l.PropertyType,
        Bhk = l.Bhk,
        Source = l.Source,
        AssignedAgentId = l.AssignedAgentId,
        AssignedAgentName = l.AssignedAgent != null ? l.AssignedAgent.FullName : null,
        Status = l.Status,
        Priority = l.Priority,
        NextFollowUpDate = l.NextFollowUpDate,
        LastContactDate = l.LastContactDate,
        Notes = l.Notes,
        CreatedDate = l.CreatedDate,
        ModifiedDate = l.ModifiedDate
    };

    public static readonly Expression<Func<SiteVisit, SiteVisitDto>> SiteVisit = v => new SiteVisitDto
    {
        Id = v.Id,
        CustomerId = v.CustomerId,
        CustomerName = v.Customer != null ? v.Customer.FullName : "",
        CustomerPhone = v.Customer != null ? v.Customer.Phone : "",
        PropertyId = v.PropertyId,
        PropertyTitle = v.Property != null ? v.Property.Title : "",
        PropertyLocality = v.Property != null && v.Property.Locality != null ? v.Property.Locality.Name : null,
        PropertySlug = v.Property != null ? v.Property.Slug : null,
        LeadId = v.LeadId,
        AgentId = v.AgentId,
        AgentName = v.Agent != null ? v.Agent.FullName : null,
        VisitDate = v.VisitDate,
        DurationMinutes = v.DurationMinutes,
        Status = v.Status,
        Notes = v.Notes,
        Feedback = v.Feedback,
        Rating = v.Rating,
        CreatedDate = v.CreatedDate
    };

    public static Expression<Func<FollowUp, FollowUpDto>> FollowUp(DateTime now) => f => new FollowUpDto
    {
        Id = f.Id,
        Title = f.Title,
        Priority = f.Priority,
        LinkedTo = f.LeadId != null ? "lead" : "customer",
        LeadId = f.LeadId,
        LeadCode = f.Lead != null ? f.Lead.LeadCode : null,
        LeadStatus = f.Lead != null ? f.Lead.Status : null,
        CustomerId = f.CustomerId,
        CustomerName = f.Customer != null ? f.Customer.FullName : "",
        CustomerPhone = f.Customer != null ? f.Customer.Phone : "",
        CustomerEmail = f.Customer != null ? f.Customer.Email : null,
        PropertyTitle = f.Lead != null && f.Lead.Property != null ? f.Lead.Property.Title : null,
        AssignedAgentId = f.AssignedAgentId,
        AssignedAgentName = f.AssignedAgent != null ? f.AssignedAgent.FullName : null,
        FollowUpType = f.FollowUpType,
        DueDate = f.DueDate,
        Status = f.Status,
        Notes = f.Notes,
        Outcome = f.Outcome,
        CompletedDate = f.CompletedDate,
        IsOverdue = f.Status == FollowUpStatus.Pending && f.DueDate < now
    };

    public static readonly Expression<Func<Customer, CustomerListItemDto>> CustomerItem = c => new CustomerListItemDto
    {
        Id = c.Id,
        FullName = c.FullName,
        Phone = c.Phone,
        Email = c.Email,
        CustomerType = c.CustomerType,
        City = c.City,
        Requirement = c.Requirement,
        BudgetMin = c.BudgetMin,
        BudgetMax = c.BudgetMax,
        PreferredLocation = c.PreferredLocation,
        PreferredTypesRaw = c.PreferredPropertyTypes,
        Source = c.Source,
        AssignedAgentId = c.AssignedAgentId,
        AssignedAgentName = c.AssignedAgent != null ? c.AssignedAgent.FullName : null,
        EnquiryCount = c.Leads.Count(l => !l.IsDeleted),
        LastActivityDate = c.LastActivityDate,
        CreatedDate = c.CreatedDate
    };

    public static readonly Expression<Func<Agent, AgentCardDto>> AgentCard = a => new AgentCardDto
    {
        Id = a.Id,
        FullName = a.FullName,
        Designation = a.Designation,
        Phone = a.Phone,
        WhatsApp = a.WhatsApp,
        Email = a.Email,
        PhotoUrl = a.PhotoUrl,
        ExperienceYears = a.ExperienceYears,
        Languages = a.Languages,
        Specialization = a.Specialization,
        ActiveListings = a.Properties.Count(p => !p.IsDeleted && (p.Status == PropertyStatus.Available || p.Status == PropertyStatus.UnderOffer)),
        DealsClosed = a.Deals.Count()
    };

    public static readonly Expression<Func<Agent, AgentListItemDto>> AgentItem = a => new AgentListItemDto
    {
        Id = a.Id,
        FullName = a.FullName,
        Designation = a.Designation,
        Phone = a.Phone,
        WhatsApp = a.WhatsApp,
        Email = a.Email,
        PhotoUrl = a.PhotoUrl,
        IsActive = a.IsActive,
        ExperienceYears = a.ExperienceYears,
        Specialization = a.Specialization,
        AssignedProperties = a.Properties.Count(p => !p.IsDeleted),
        AssignedLeads = a.Leads.Count(l => !l.IsDeleted),
        SiteVisits = a.SiteVisits.Count(v => !v.IsDeleted),
        Conversions = a.Deals.Count(),
        SalesValue = a.Deals.Sum(d => (decimal?)d.DealValue) ?? 0,
        HasLogin = a.User != null && a.User.IsActive
    };

    public static DealDto ToDto(Deal d) => new(
        d.Id, d.LeadId, d.PropertyId, d.Property?.Title ?? "", d.CustomerId, d.Customer?.FullName ?? "",
        d.AgentId, d.Agent?.FullName, d.DealType, d.DealValue, d.Commission, d.ClosedDate);
}
