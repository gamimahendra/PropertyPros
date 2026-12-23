using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PropertyPro.Application.Common;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Infrastructure.Persistence.Configurations;

internal static class Money
{
    public const int Precision = 18;
    public const int Scale = 2;
}

public class PropertyConfiguration : IEntityTypeConfiguration<Property>
{
    public void Configure(EntityTypeBuilder<Property> b)
    {
        b.ToTable("Properties");
        b.HasQueryFilter(QueryFilters.SoftDelete, p => !p.IsDeleted);
        b.HasOne(p => p.Organization).WithMany().HasForeignKey(p => p.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        b.Property(p => p.PropertyCode).HasMaxLength(20).IsRequired();
        b.Property(p => p.Title).HasMaxLength(150).IsRequired();
        b.Property(p => p.Slug).HasMaxLength(160).IsRequired();
        b.Property(p => p.Purpose).HasColumnName("ListingPurpose");
        b.Property(p => p.Price).HasPrecision(Money.Precision, Money.Scale);
        b.Property(p => p.AreaValue).HasPrecision(12, 2);
        b.Property(p => p.Bhk).HasColumnName("Bedrooms");
        b.Property(p => p.State).HasMaxLength(80).IsRequired();
        b.Property(p => p.PublishedDate).HasColumnName("PublishedAt");
        b.Property(p => p.MaintenanceCharges).HasPrecision(Money.Precision, Money.Scale);
        b.Property(p => p.Facing).HasMaxLength(30);
        b.Property(p => p.ProjectName).HasMaxLength(150);
        b.Property(p => p.DeveloperName).HasMaxLength(150);
        b.Property(p => p.ReraNumber).HasMaxLength(60);
        b.Property(p => p.Address).HasColumnName("AddressLine").HasMaxLength(300).IsRequired();
        b.Property(p => p.City).HasMaxLength(80).IsRequired();
        b.Property(p => p.Pincode).HasColumnName("PostalCode").HasMaxLength(6);
        b.Property(p => p.Description).HasMaxLength(5000).IsRequired();
        b.Property(p => p.VideoUrl).HasMaxLength(500);
        b.Property(p => p.MetaTitle).HasMaxLength(70);
        b.Property(p => p.MetaDescription).HasMaxLength(170);
        b.Property(p => p.MetaKeywords).HasMaxLength(250);

        b.HasIndex(p => p.Slug).IsUnique();
        b.HasIndex(p => p.PropertyCode).IsUnique();
        b.HasIndex(p => new { p.Status, p.Purpose, p.PropertyType });
        b.HasIndex(p => new { p.LocalityId, p.Status });
        b.HasIndex(p => p.Price);
        b.HasIndex(p => p.AgentId);
        b.HasIndex(p => new { p.Latitude, p.Longitude });
        b.HasIndex(p => new { p.IsFeatured, p.Status });
        b.HasIndex(p => p.CreatedDate);

        b.HasOne(p => p.Locality).WithMany(l => l.Properties).HasForeignKey(p => p.LocalityId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(p => p.Agent).WithMany(a => a.Properties).HasForeignKey(p => p.AgentId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class PropertyMediaConfiguration : IEntityTypeConfiguration<PropertyMedia>
{
    public void Configure(EntityTypeBuilder<PropertyMedia> b)
    {
        b.ToTable("PropertyImages");
        b.Property(m => m.Url).HasMaxLength(600).IsRequired();
        b.Property(m => m.StoredFileName).HasMaxLength(120);
        b.Property(m => m.Caption).HasMaxLength(150);
        b.HasIndex(m => new { m.PropertyId, m.MediaType, m.SortOrder });
        b.HasIndex(m => m.StoredFileName);
        b.HasOne(m => m.Property).WithMany(p => p.Media).HasForeignKey(m => m.PropertyId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class PropertyDocumentConfiguration : IEntityTypeConfiguration<PropertyDocument>
{
    public void Configure(EntityTypeBuilder<PropertyDocument> b)
    {
        b.ToTable("PropertyDocuments");
        b.Property(d => d.Title).HasMaxLength(150).IsRequired();
        b.Property(d => d.FileName).HasMaxLength(255).IsRequired();
        b.Property(d => d.StoredFileName).HasMaxLength(120).IsRequired();
        b.Property(d => d.ContentType).HasMaxLength(120).IsRequired();
        b.HasIndex(d => d.PropertyId);
        b.HasOne(d => d.Property).WithMany(p => p.Documents).HasForeignKey(d => d.PropertyId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(d => d.UploadedBy).WithMany().HasForeignKey(d => d.UploadedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class AmenityConfiguration : IEntityTypeConfiguration<Amenity>
{
    public void Configure(EntityTypeBuilder<Amenity> b)
    {
        b.ToTable("Amenities");
        b.Property(a => a.Name).HasMaxLength(80).IsRequired();
        b.Property(a => a.Icon).HasMaxLength(40).IsRequired();
        b.Property(a => a.Category).HasMaxLength(60).IsRequired();
        b.HasIndex(a => a.Name).IsUnique();
    }
}

public class PropertyAmenityConfiguration : IEntityTypeConfiguration<PropertyAmenity>
{
    public void Configure(EntityTypeBuilder<PropertyAmenity> b)
    {
        b.ToTable("PropertyAmenities");
        b.HasKey(pa => new { pa.PropertyId, pa.AmenityId });
        b.HasIndex(pa => pa.AmenityId);
        b.HasOne(pa => pa.Property).WithMany(p => p.Amenities).HasForeignKey(pa => pa.PropertyId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(pa => pa.Amenity).WithMany(a => a.Properties).HasForeignKey(pa => pa.AmenityId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class LocalityConfiguration : IEntityTypeConfiguration<Locality>
{
    public void Configure(EntityTypeBuilder<Locality> b)
    {
        b.ToTable("Localities");
        b.Property(l => l.Name).HasMaxLength(100).IsRequired();
        b.Property(l => l.City).HasMaxLength(80).IsRequired();
        b.HasIndex(l => new { l.City, l.Name }).IsUnique();
    }
}

public class NearbyPlaceConfiguration : IEntityTypeConfiguration<NearbyPlace>
{
    public void Configure(EntityTypeBuilder<NearbyPlace> b)
    {
        b.ToTable("NearbyPlaces");
        b.Property(n => n.Name).HasMaxLength(150).IsRequired();
        b.Property(n => n.City).HasMaxLength(80).IsRequired();
        b.HasIndex(n => new { n.Category, n.Latitude, n.Longitude });
    }
}

public class AgentConfiguration : IEntityTypeConfiguration<Agent>
{
    public void Configure(EntityTypeBuilder<Agent> b)
    {
        b.ToTable("Agents");
        b.HasQueryFilter(QueryFilters.SoftDelete, a => !a.IsDeleted);
        b.Property(a => a.FullName).HasMaxLength(120).IsRequired();
        b.Property(a => a.Designation).HasMaxLength(80).IsRequired();
        b.Property(a => a.Phone).HasMaxLength(20).IsRequired();
        b.Property(a => a.WhatsApp).HasMaxLength(20);
        b.Property(a => a.Email).HasMaxLength(150).IsRequired();
        b.Property(a => a.PhotoUrl).HasMaxLength(500);
        b.Property(a => a.Bio).HasMaxLength(1500);
        b.Property(a => a.Languages).HasMaxLength(150);
        b.Property(a => a.Specialization).HasMaxLength(200);
        b.Property(a => a.ReraNumber).HasMaxLength(60);
        b.Property(a => a.MonthlyTarget).HasPrecision(Money.Precision, Money.Scale);
        b.HasIndex(a => new { a.OrganizationId, a.Email }).IsUnique().HasFilter("\"IsDeleted\" = false");
        b.HasOne(a => a.Organization).WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("Customers");
        b.HasQueryFilter(QueryFilters.SoftDelete, c => !c.IsDeleted);
        b.Property(c => c.FullName).HasMaxLength(120).IsRequired();
        b.Property(c => c.Phone).HasMaxLength(20).IsRequired();
        b.Property(c => c.AlternatePhone).HasMaxLength(20);
        b.Property(c => c.Email).HasMaxLength(150);
        b.Property(c => c.City).HasMaxLength(80);
        b.Property(c => c.Requirement).HasMaxLength(500);
        b.Property(c => c.PreferredLocation).HasColumnName("PreferredLocations").HasMaxLength(300);
        b.Property(c => c.PreferredPropertyTypes).HasMaxLength(200);
        b.Property(c => c.Notes).HasMaxLength(2000);
        b.Property(c => c.BudgetMin).HasColumnName("MinBudget").HasPrecision(Money.Precision, Money.Scale);
        b.Property(c => c.BudgetMax).HasColumnName("MaxBudget").HasPrecision(Money.Precision, Money.Scale);
        b.Property(c => c.LastActivityDate).HasColumnName("LastActivityAt");
        b.HasIndex(c => new { c.OrganizationId, c.Phone }).IsUnique().HasFilter("\"IsDeleted\" = false");
        b.HasIndex(c => c.FullName);
        b.HasIndex(c => c.Email);
        b.HasIndex(c => c.AssignedAgentId);
        b.HasOne(c => c.AssignedAgent).WithMany().HasForeignKey(c => c.AssignedAgentId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class LeadConfiguration : IEntityTypeConfiguration<Lead>
{
    public void Configure(EntityTypeBuilder<Lead> b)
    {
        b.ToTable("Leads");
        b.HasQueryFilter(QueryFilters.SoftDelete, l => !l.IsDeleted);
        b.Property(l => l.LeadCode).HasMaxLength(20).IsRequired();
        b.Property(l => l.Requirement).HasColumnName("Message").HasMaxLength(500);
        b.Property(l => l.Source).HasColumnName("LeadSource");
        b.Property(l => l.NextFollowUpDate).HasColumnName("NextFollowUpAt");
        b.Property(l => l.LastContactDate).HasColumnName("LastContactAt");
        b.Property(l => l.ConvertedDate).HasColumnName("ConvertedAt");
        b.Property(l => l.StatusChangedDate).HasColumnName("StatusChangedAt");
        b.Property(l => l.Bhk).HasColumnName("Bedrooms");
        b.Property(l => l.PreferredLocation).HasMaxLength(150);
        b.Property(l => l.Notes).HasMaxLength(2000);
        b.Property(l => l.LostReason).HasMaxLength(500);
        b.Property(l => l.BudgetMin).HasColumnName("MinBudget").HasPrecision(Money.Precision, Money.Scale);
        b.Property(l => l.BudgetMax).HasColumnName("MaxBudget").HasPrecision(Money.Precision, Money.Scale);
        b.HasIndex(l => l.LeadCode).IsUnique();
        b.HasIndex(l => l.CustomerId);
        b.HasIndex(l => l.PropertyId);
        b.HasIndex(l => new { l.Status, l.AssignedAgentId });
        b.HasIndex(l => l.CreatedDate);
        b.HasIndex(l => l.NextFollowUpDate);
        b.HasOne(l => l.Customer).WithMany(c => c.Leads).HasForeignKey(l => l.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(l => l.Property).WithMany(p => p.Leads).HasForeignKey(l => l.PropertyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(l => l.AssignedAgent).WithMany(a => a.Leads).HasForeignKey(l => l.AssignedAgentId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class LeadActivityConfiguration : IEntityTypeConfiguration<LeadActivity>
{
    public void Configure(EntityTypeBuilder<LeadActivity> b)
    {
        b.ToTable("LeadActivities");
        b.Property(a => a.Description).HasMaxLength(2000).IsRequired();
        b.HasIndex(a => new { a.LeadId, a.CreatedDate });
        b.HasOne(a => a.Lead).WithMany(l => l.Activities).HasForeignKey(a => a.LeadId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(a => a.CreatedBy).WithMany().HasForeignKey(a => a.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class SiteVisitConfiguration : IEntityTypeConfiguration<SiteVisit>
{
    public void Configure(EntityTypeBuilder<SiteVisit> b)
    {
        b.ToTable("SiteVisits");
        b.HasQueryFilter(QueryFilters.SoftDelete, v => !v.IsDeleted);
        b.Property(v => v.VisitDate).HasColumnName("VisitAt");
        b.Property(v => v.Notes).HasMaxLength(1000);
        b.Property(v => v.Feedback).HasMaxLength(1000);
        b.HasIndex(v => new { v.VisitDate, v.Status });
        b.HasIndex(v => v.PropertyId);
        b.HasIndex(v => v.CustomerId);
        b.HasIndex(v => v.LeadId);
        b.HasIndex(v => new { v.AgentId, v.VisitDate });
        b.HasOne(v => v.Customer).WithMany(c => c.SiteVisits).HasForeignKey(v => v.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(v => v.Property).WithMany(p => p.SiteVisits).HasForeignKey(v => v.PropertyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(v => v.Lead).WithMany(l => l.SiteVisits).HasForeignKey(v => v.LeadId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(v => v.Agent).WithMany(a => a.SiteVisits).HasForeignKey(v => v.AgentId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class FollowUpConfiguration : IEntityTypeConfiguration<FollowUp>
{
    public void Configure(EntityTypeBuilder<FollowUp> b)
    {
        b.ToTable("FollowUps");
        b.HasQueryFilter(QueryFilters.SoftDelete, f => !f.IsDeleted);
        b.Property(f => f.Title).HasMaxLength(150).IsRequired();
        b.Property(f => f.DueDate).HasColumnName("DueAt");
        b.Property(f => f.CompletedDate).HasColumnName("CompletedAt");
        b.Property(f => f.Notes).HasMaxLength(1000);
        b.Property(f => f.Outcome).HasMaxLength(1000);
        b.HasIndex(f => new { f.Status, f.DueDate });
        b.HasIndex(f => f.LeadId);
        b.HasIndex(f => f.CustomerId);
        b.HasIndex(f => new { f.AssignedAgentId, f.Status, f.DueDate });
        b.HasOne(f => f.Lead).WithMany(l => l.FollowUps).HasForeignKey(f => f.LeadId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(f => f.Customer).WithMany(c => c.FollowUps).HasForeignKey(f => f.CustomerId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(f => f.AssignedAgent).WithMany().HasForeignKey(f => f.AssignedAgentId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class DealConfiguration : IEntityTypeConfiguration<Deal>
{
    public void Configure(EntityTypeBuilder<Deal> b)
    {
        b.ToTable("Deals");
        b.Property(d => d.DealValue).HasPrecision(Money.Precision, Money.Scale);
        b.Property(d => d.Commission).HasPrecision(Money.Precision, Money.Scale);
        b.Property(d => d.Notes).HasMaxLength(1000);
        b.Property(d => d.ClosedDate).HasColumnName("ClosedAt");
        b.HasIndex(d => d.ClosedDate);
        b.HasIndex(d => d.LeadId).IsUnique();
        b.HasOne(d => d.Lead).WithMany().HasForeignKey(d => d.LeadId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(d => d.Property).WithMany().HasForeignKey(d => d.PropertyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(d => d.Customer).WithMany().HasForeignKey(d => d.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(d => d.Agent).WithMany(a => a.Deals).HasForeignKey(d => d.AgentId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> b)
    {
        b.ToTable("Roles");
        b.Property(r => r.Name).HasMaxLength(40).IsRequired();
        b.Property(r => r.Description).HasMaxLength(200);
        b.HasIndex(r => r.Name).IsUnique();
    }
}

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("AppUsers");
        b.Property(u => u.LastLoginDate).HasColumnName("LastLoginAt");
        b.Property(u => u.FullName).HasMaxLength(120).IsRequired();
        b.Property(u => u.Email).HasMaxLength(150).IsRequired();
        b.Property(u => u.NormalizedEmail).HasMaxLength(150).IsRequired();
        b.Property(u => u.Phone).HasMaxLength(20);
        b.Property(u => u.PasswordHash).HasMaxLength(500).IsRequired();
        b.HasIndex(u => u.NormalizedEmail).IsUnique();
        b.HasIndex(u => u.AgentId).IsUnique().HasFilter("\"AgentId\" IS NOT NULL");
        b.HasOne(u => u.Role).WithMany(r => r.Users).HasForeignKey(u => u.RoleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(u => u.Agent).WithOne(a => a.User).HasForeignKey<User>(u => u.AgentId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(u => u.Organization).WithMany().HasForeignKey(u => u.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(u => u.OrganizationId);
    }
}

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("ActivityLogs");
        b.Property(a => a.Id).HasColumnName("ActivityLogId");
        b.Property(a => a.Timestamp).HasColumnName("OccurredAt");
        b.Property(a => a.UserName).HasMaxLength(120);
        b.Property(a => a.Action).HasMaxLength(60).IsRequired();
        b.Property(a => a.EntityType).HasMaxLength(60).IsRequired();
        b.Property(a => a.EntityId).HasMaxLength(60);
        b.Property(a => a.Details).HasMaxLength(1000);
        b.Property(a => a.IpAddress).HasMaxLength(64);
        b.HasIndex(a => a.Timestamp);
        b.HasIndex(a => new { a.EntityType, a.EntityId });
        b.HasIndex(a => a.UserId);
    }
}

public class PropertyFavoriteConfiguration : IEntityTypeConfiguration<PropertyFavorite>
{
    public void Configure(EntityTypeBuilder<PropertyFavorite> b)
    {
        b.ToTable("PropertyFavorites");
        b.HasKey(f => new { f.UserId, f.PropertyId });
        b.Property(f => f.CreatedDate).HasColumnName("CreatedAt");
        b.HasIndex(f => f.PropertyId);
        b.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(f => f.Property).WithMany(p => p.Favorites).HasForeignKey(f => f.PropertyId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AppSettingConfiguration : IEntityTypeConfiguration<AppSetting>
{
    public void Configure(EntityTypeBuilder<AppSetting> b)
    {
        b.ToTable("AppSettings");
        b.HasKey(s => s.Key);
        b.Property(s => s.Key).HasColumnName("SettingKey").HasMaxLength(100);
        b.Property(s => s.Value).HasColumnName("SettingValue").IsRequired();
        b.Property(s => s.ModifiedDate).HasColumnName("UpdatedAt");
        b.Property(s => s.ModifiedByUserId).HasColumnName("UpdatedByUserId");
    }
}
