using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<Property> Properties => Set<Property>();
    public DbSet<PropertyMedia> PropertyMedia => Set<PropertyMedia>();
    public DbSet<PropertyDocument> PropertyDocuments => Set<PropertyDocument>();
    public DbSet<Amenity> Amenities => Set<Amenity>();
    public DbSet<PropertyAmenity> PropertyAmenities => Set<PropertyAmenity>();
    public DbSet<Locality> Localities => Set<Locality>();
    public DbSet<NearbyPlace> NearbyPlaces => Set<NearbyPlace>();
    public DbSet<Agent> Agents => Set<Agent>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<LeadActivity> LeadActivities => Set<LeadActivity>();
    public DbSet<SiteVisit> SiteVisits => Set<SiteVisit>();
    public DbSet<FollowUp> FollowUps => Set<FollowUp>();
    public DbSet<Deal> Deals => Set<Deal>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<PropertyFavorite> PropertyFavorites => Set<PropertyFavorite>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<PropertyVisitorQrCode> VisitorQrCodes => Set<PropertyVisitorQrCode>();
    public DbSet<PropertyVisitor> Visitors => Set<PropertyVisitor>();
    public DbSet<VisitorVisit> VisitorVisits => Set<VisitorVisit>();
    public DbSet<VisitorStatusChange> VisitorStatusHistory => Set<VisitorStatusChange>();
    public DbSet<VisitorFollowUp> VisitorFollowUps => Set<VisitorFollowUp>();

    /// <summary>Primary-key column names in SQL Server (Database/PropertyPro_CreateTables.sql).</summary>
    private static readonly Dictionary<Type, string> KeyColumns = new()
    {
        [typeof(Property)] = "PropertyId", [typeof(PropertyMedia)] = "PropertyImageId", [typeof(PropertyDocument)] = "PropertyDocumentId",
        [typeof(Amenity)] = "AmenityId", [typeof(Locality)] = "LocalityId", [typeof(NearbyPlace)] = "NearbyPlaceId",
        [typeof(Agent)] = "AgentId", [typeof(Customer)] = "CustomerId", [typeof(Lead)] = "LeadId", [typeof(LeadActivity)] = "LeadActivityId",
        [typeof(SiteVisit)] = "SiteVisitId", [typeof(FollowUp)] = "FollowUpId", [typeof(Deal)] = "DealId",
        [typeof(User)] = "UserId", [typeof(Role)] = "RoleId",
        [typeof(PropertyVisitorQrCode)] = "QrCodeId", [typeof(PropertyVisitor)] = "VisitorId", [typeof(VisitorVisit)] = "VisitId",
        [typeof(VisitorStatusChange)] = "StatusHistoryId", [typeof(VisitorFollowUp)] = "VisitorFollowUpId"
    };

    /// <summary>Enums are stored as readable text (e.g. 'Available', 'SiteVisit') and validated by CHECK constraints in SQL.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        b.Properties<Domain.Enums.PropertyType>().HaveConversion<string>().HaveMaxLength(30);
        b.Properties<Domain.Enums.PropertyPurpose>().HaveConversion<string>().HaveMaxLength(10);
        b.Properties<Domain.Enums.FurnishingType>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.PossessionStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.PropertyStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.AreaUnit>().HaveConversion<string>().HaveMaxLength(10);
        b.Properties<Domain.Enums.MediaType>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.DocumentType>().HaveConversion<string>().HaveMaxLength(30);
        b.Properties<Domain.Enums.CustomerType>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.LeadStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.LeadSource>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.LeadPriority>().HaveConversion<string>().HaveMaxLength(10);
        b.Properties<Domain.Enums.SiteVisitStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.FollowUpType>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.FollowUpStatus>().HaveConversion<string>().HaveMaxLength(20);
        b.Properties<Domain.Enums.LeadActivityType>().HaveConversion<string>().HaveMaxLength(30);
        b.Properties<Domain.Enums.NearbyCategory>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LeadEmail>().ToTable("LeadEmailOutbox");
        modelBuilder.Entity<PropertyEmail>().ToTable("PropertyEmailOutbox");
        modelBuilder.Entity<LegacyListingApproval>().HasNoKey().ToView("PropertyListingApproval");
        modelBuilder.Entity<LegacyMediaReviewer>().HasNoKey().ToView("PropertyMediaReviewer");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("AppUsers");

            entity.HasKey(u => u.Id);

            entity.Property(u => u.Id)
                .HasColumnName("UserId");

            entity.Property(u => u.LastLoginDate)
                .HasColumnName("LastLoginAt");
        });

        // Shared audit columns use the names from the SQL scripts: <Entity>Id, CreatedAt, UpdatedAt, DeletedAt.
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            if (KeyColumns.TryGetValue(entity.ClrType, out var key)) entity.FindProperty(nameof(BaseEntity.Id))!.SetColumnName(key);
            if (!typeof(BaseEntity).IsAssignableFrom(entity.ClrType)) continue;
            entity.FindProperty(nameof(BaseEntity.CreatedDate))!.SetColumnName("CreatedAt");
            entity.FindProperty(nameof(BaseEntity.ModifiedDate))!.SetColumnName("UpdatedAt");
            entity.FindProperty(nameof(SoftDeleteEntity.DeletedDate))?.SetColumnName("DeletedAt");
        }
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added && entry.Entity.CreatedDate == default) entry.Entity.CreatedDate = now;
            if (entry.State == EntityState.Modified) entry.Entity.ModifiedDate = now;
        }
        var publishing = ChangeTracker.Entries<Property>().Where(e=>e.State==EntityState.Modified && e.Entity.Status!=Domain.Enums.PropertyStatus.Draft && e.Entity.Status!=Domain.Enums.PropertyStatus.Inactive).Select(e=>e.Entity.Id).ToArray();
        if(publishing.Length>0 && await Set<LegacyListingApproval>().AnyAsync(x=>publishing.Contains(x.PropertyId)&&!x.Approved,cancellationToken))
            throw new PropertyPro.Application.Common.ForbiddenException("Super Admin approval required.");
        return await base.SaveChangesAsync(cancellationToken);
    }
}
