using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PropertyPro.Application.Common;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Infrastructure.Persistence.Configurations;

// Tables: Database/Inventory/01-install.sql. Key columns are mapped in AppDbContext.KeyColumns.

public class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> b)
    {
        b.ToTable("Projects");
        b.HasQueryFilter(QueryFilters.SoftDelete, p => !p.IsDeleted);
        b.Property(p => p.Name).HasMaxLength(150).IsRequired();
        b.Property(p => p.Code).HasMaxLength(30).IsUnicode(false);
        b.Property(p => p.ReraNumber).HasMaxLength(60);
        b.Property(p => p.Address).HasMaxLength(300);
        b.Property(p => p.City).HasMaxLength(80).IsRequired();
        b.Property(p => p.Description).HasMaxLength(2000);
        b.HasIndex(p => new { p.OrganizationId, p.Name }).IsUnique().HasFilter("\"IsDeleted\" = false");
        b.HasOne(p => p.Locality).WithMany().HasForeignKey(p => p.LocalityId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class BuildingConfiguration : IEntityTypeConfiguration<Building>
{
    public void Configure(EntityTypeBuilder<Building> b)
    {
        b.ToTable("Buildings");
        b.HasQueryFilter(QueryFilters.SoftDelete, x => !x.IsDeleted);
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Wings).HasMaxLength(200);
        b.HasIndex(x => new { x.ProjectId, x.Name }).IsUnique().HasFilter("\"IsDeleted\" = false");
        b.HasOne(x => x.Project).WithMany(p => p.Buildings).HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PropertyInventoryConfiguration : IEntityTypeConfiguration<Property>
{
    public void Configure(EntityTypeBuilder<Property> b)
    {
        b.Property(p => p.Wing).HasMaxLength(20);
        b.Property(p => p.UnitNumber).HasMaxLength(20);
        b.Property(p => p.AdditionalCharges).HasPrecision(18, 2);
        b.Property(p => p.DiscountAmount).HasPrecision(18, 2);
        b.Property(p => p.BlockReason).HasMaxLength(300);
        b.Property(p => p.InventoryRemarks).HasMaxLength(1000);
        b.HasOne(p => p.Project).WithMany().HasForeignKey(p => p.ProjectId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(p => p.Building).WithMany().HasForeignKey(p => p.BuildingId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> b)
    {
        b.ToTable("Bookings");
        b.Property(x => x.BookingNumber).HasMaxLength(30).IsUnicode(false).IsRequired();
        b.Property(x => x.Status).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(x => x.BasePrice).HasPrecision(18, 2);
        b.Property(x => x.AdditionalCharges).HasPrecision(18, 2);
        b.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        b.Property(x => x.FinalPrice).HasPrecision(18, 2);
        b.Property(x => x.BookingAmount).HasPrecision(18, 2);
        b.Property(x => x.Remarks).HasMaxLength(1000);
        b.Property(x => x.CancelReason).HasMaxLength(500);
        b.Property(x => x.RowVersion).IsRowVersion();
        b.HasIndex(x => new { x.OrganizationId, x.BookingNumber }).IsUnique();
        // One reservation / booking / sale per flat at a time — the database refuses a second one even under a race.
        b.HasIndex(x => x.PropertyId).IsUnique().HasFilter("\"Status\" IN ('Reserved','Booked','Completed')").HasDatabaseName("UX_Bookings_ActiveUnit");
        b.HasIndex(x => x.CustomerId);
        b.HasOne(x => x.Property).WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Lead).WithMany().HasForeignKey(x => x.LeadId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.Agent).WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class BookingInstallmentConfiguration : IEntityTypeConfiguration<BookingInstallment>
{
    public void Configure(EntityTypeBuilder<BookingInstallment> b)
    {
        b.ToTable("BookingInstallments");
        b.Property(x => x.Title).HasMaxLength(100).IsRequired();
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => new { x.BookingId, x.SequenceNo }).IsUnique();
        b.HasOne(x => x.Booking).WithMany(x => x.Installments).HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class CustomerPaymentConfiguration : IEntityTypeConfiguration<CustomerPayment>
{
    public void Configure(EntityTypeBuilder<CustomerPayment> b)
    {
        b.ToTable("CustomerPayments");
        b.Property(x => x.ReceiptNumber).HasMaxLength(30).IsUnicode(false).IsRequired();
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Method).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(x => x.Reference).HasMaxLength(100);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.Status).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(x => x.IdempotencyKey).HasMaxLength(64).IsUnicode(false);
        b.HasIndex(x => new { x.OrganizationId, x.ReceiptNumber }).IsUnique();
        b.HasIndex(x => new { x.OrganizationId, x.IdempotencyKey }).IsUnique().HasFilter("\"IdempotencyKey\" IS NOT NULL");
        b.HasIndex(x => x.BookingId);
        b.HasIndex(x => x.CustomerId);
        b.HasOne(x => x.Booking).WithMany(x => x.Payments).HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.Installment).WithMany().HasForeignKey(x => x.InstallmentId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class CustomerDocumentConfiguration : IEntityTypeConfiguration<CustomerDocument>
{
    public void Configure(EntityTypeBuilder<CustomerDocument> b)
    {
        b.ToTable("CustomerDocuments");
        b.HasQueryFilter(QueryFilters.SoftDelete, x => !x.IsDeleted);
        b.Property(x => x.DocumentType).HasMaxLength(30).IsUnicode(false).IsRequired();
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.Property(x => x.MaskedNumber).HasMaxLength(30);
        b.Property(x => x.FileName).HasMaxLength(255).IsRequired();
        b.Property(x => x.StoredFileName).HasMaxLength(255).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
        b.HasIndex(x => x.CustomerId);
        b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Booking).WithMany().HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.UploadedBy).WithMany().HasForeignKey(x => x.UploadedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class UnitStatusChangeConfiguration : IEntityTypeConfiguration<UnitStatusChange>
{
    public void Configure(EntityTypeBuilder<UnitStatusChange> b)
    {
        b.ToTable("UnitStatusHistory");
        b.Property(x => x.Action).HasMaxLength(40).IsUnicode(false).IsRequired();
        b.Property(x => x.FromStatus).HasMaxLength(20).IsUnicode(false);
        b.Property(x => x.ToStatus).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(500);
        b.HasIndex(x => x.PropertyId);
        b.HasOne(x => x.Property).WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.ChangedBy).WithMany().HasForeignKey(x => x.ChangedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}
