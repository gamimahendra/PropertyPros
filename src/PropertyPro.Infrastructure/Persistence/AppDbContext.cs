using Microsoft.EntityFrameworkCore;
using PropertyPro.Application.Common;
using PropertyPro.Application.Interfaces;
using PropertyPro.Domain.Common;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : DbContext(options), IAppDbContext
{
    // Read by the tenant query filters on every query (EF Core turns them into SQL parameters).
    private bool TenantUnrestricted => tenant.Unrestricted;
    private int TenantOrgId => tenant.OrganizationId ?? -1;
    private bool TenantInternal => tenant.IsInternalOrganization;

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<OrganizationSubscription> OrganizationSubscriptions => Set<OrganizationSubscription>();
    public DbSet<SubscriptionPayment> SubscriptionPayments => Set<SubscriptionPayment>();
    public DbSet<SubscriptionAudit> SubscriptionAudits => Set<SubscriptionAudit>();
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
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<BookingInstallment> BookingInstallments => Set<BookingInstallment>();
    public DbSet<CustomerPayment> CustomerPayments => Set<CustomerPayment>();
    public DbSet<CustomerDocument> CustomerDocuments => Set<CustomerDocument>();
    public DbSet<UnitStatusChange> UnitStatusHistory => Set<UnitStatusChange>();

    /// <summary>Primary-key column names (Database/PostgreSQL/01-install.sql, same names as the original SQL Server scripts).</summary>
    private static readonly Dictionary<Type, string> KeyColumns = new()
    {
        [typeof(Property)] = "PropertyId", [typeof(PropertyMedia)] = "PropertyImageId", [typeof(PropertyDocument)] = "PropertyDocumentId",
        [typeof(Amenity)] = "AmenityId", [typeof(Locality)] = "LocalityId", [typeof(NearbyPlace)] = "NearbyPlaceId",
        [typeof(Agent)] = "AgentId", [typeof(Customer)] = "CustomerId", [typeof(Lead)] = "LeadId", [typeof(LeadActivity)] = "LeadActivityId",
        [typeof(SiteVisit)] = "SiteVisitId", [typeof(FollowUp)] = "FollowUpId", [typeof(Deal)] = "DealId",
        [typeof(User)] = "UserId", [typeof(Role)] = "RoleId",
        [typeof(PropertyVisitorQrCode)] = "QrCodeId", [typeof(PropertyVisitor)] = "VisitorId", [typeof(VisitorVisit)] = "VisitId",
        [typeof(VisitorStatusChange)] = "StatusHistoryId", [typeof(VisitorFollowUp)] = "VisitorFollowUpId",
        [typeof(Organization)] = "OrganizationId", [typeof(SubscriptionPlan)] = "PlanId", [typeof(OrganizationSubscription)] = "SubscriptionId",
        [typeof(SubscriptionPayment)] = "PaymentId",
        [typeof(Project)] = "ProjectId", [typeof(Building)] = "BuildingId", [typeof(Booking)] = "BookingId",
        [typeof(BookingInstallment)] = "InstallmentId", [typeof(CustomerPayment)] = "CustomerPaymentId",
        [typeof(CustomerDocument)] = "CustomerDocumentId", [typeof(UnitStatusChange)] = "UnitStatusHistoryId"
    };

    /// <summary>Enums are stored as readable text (e.g. 'Available', 'SiteVisit') and validated by CHECK constraints in SQL.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // PostgreSQL: text is case-insensitive (citext), matching the SQL Server CI collation the app was built on:
        // searches, e-mail/phone/code uniqueness and equality ignore case. Lengths are enforced by CHECK constraints.
        b.Properties<string>().HaveColumnType("citext");
        // Same meaning as SQL Server datetime2: values are stored exactly as given (the app writes UTC), never shifted.
        b.Properties<DateTime>().HaveColumnType("timestamp without time zone").HaveConversion<UnspecifiedKindConverter>();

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
        modelBuilder.HasPostgresExtension("citext");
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

        ConfigureTenantFilters(modelBuilder);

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

    /// <summary>
    /// Organization (tenant) isolation. Staff requests only see their organization's rows. Unrestricted requests (public
    /// website, background jobs) see every organization's CRM rows, but public listings and agents only for organizations
    /// whose listings are currently visible (active subscription with the Public Listing module, or the after-expiry policy).
    /// </summary>
    private void ConfigureTenantFilters(ModelBuilder mb)
    {
        mb.Entity<Property>().HasQueryFilter(QueryFilters.Tenant, p => (TenantUnrestricted && p.Organization!.ListingsVisible) || (!TenantUnrestricted && p.OrganizationId == TenantOrgId));
        mb.Entity<Agent>().HasQueryFilter(QueryFilters.Tenant, a => (TenantUnrestricted && a.Organization!.ListingsVisible) || (!TenantUnrestricted && a.OrganizationId == TenantOrgId));
        mb.Entity<Customer>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<Lead>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<SiteVisit>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<FollowUp>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<Deal>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<PropertyVisitor>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<VisitorVisit>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<Project>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<Building>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<Booking>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<CustomerPayment>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<CustomerDocument>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<UnitStatusChange>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.OrganizationId == TenantOrgId);
        mb.Entity<BookingInstallment>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.Booking!.OrganizationId == TenantOrgId);
        // Children are scoped through their parent row.
        mb.Entity<PropertyMedia>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.Property!.OrganizationId == TenantOrgId);
        mb.Entity<PropertyDocument>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.Property!.OrganizationId == TenantOrgId);
        mb.Entity<PropertyVisitorQrCode>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.Property!.OrganizationId == TenantOrgId);
        mb.Entity<LeadActivity>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.Lead!.OrganizationId == TenantOrgId);
        mb.Entity<VisitorStatusChange>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.Visit!.OrganizationId == TenantOrgId);
        mb.Entity<VisitorFollowUp>().HasQueryFilter(QueryFilters.Tenant, x => TenantUnrestricted || x.Visit!.OrganizationId == TenantOrgId);
        // Staff accounts and the activity log; rows with no organization (website accounts, anonymous actions) belong to the internal office.
        mb.Entity<User>().HasQueryFilter(QueryFilters.Tenant, u => TenantUnrestricted || u.OrganizationId == TenantOrgId || (u.OrganizationId == null && TenantInternal));
        mb.Entity<AuditLog>().HasQueryFilter(QueryFilters.Tenant, a => TenantUnrestricted || a.OrganizationId == TenantOrgId || (a.OrganizationId == null && TenantInternal));
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<ITenantOwned>())
        {
            if (entry.State == EntityState.Added && entry.Entity.OrganizationId == 0)
                entry.Entity.OrganizationId = tenant.OrganizationId is > 0 and var org
                    ? org
                    : throw new InvalidOperationException($"{entry.Entity.GetType().Name} was saved without an organization.");
            if (entry.State == EntityState.Modified && entry.Property(e => e.OrganizationId).IsModified)
                throw new InvalidOperationException("Records cannot be moved to another organization.");
            // Defence in depth: a restricted request can only write its own organization's rows.
            if (entry.State is EntityState.Added or EntityState.Modified && !tenant.Unrestricted && entry.Entity.OrganizationId != tenant.OrganizationId)
                throw new ForbiddenException();
        }
        foreach (var entry in ChangeTracker.Entries<AuditLog>())
            if (entry.State == EntityState.Added && entry.Entity.OrganizationId is null && tenant.OrganizationId is > 0)
                entry.Entity.OrganizationId = tenant.OrganizationId;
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

/// <summary>
/// Npgsql refuses to write a DateTime of Kind=Utc into "timestamp without time zone". The app already stores UTC
/// (like SQL Server datetime2), so the kind is simply dropped on the way in; values come back as Unspecified, as before.
/// </summary>
public sealed class UnspecifiedKindConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Unspecified ? v : DateTime.SpecifyKind(v, DateTimeKind.Unspecified),
    v => v);
