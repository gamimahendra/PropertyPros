using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Infrastructure.Persistence.Configurations;

// Tables are created by Database/Subscriptions/01-install.sql; these mappings must match it.

public class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> b)
    {
        b.ToTable("Organizations");
        b.Property(o => o.Name).HasMaxLength(200).IsRequired();
        b.Property(o => o.NormalizedName).HasMaxLength(200).IsRequired();
        b.Property(o => o.OrganizationType).HasMaxLength(20).IsRequired();
        b.Property(o => o.Status).HasMaxLength(20).IsRequired();
        b.Property(o => o.AdminName).HasMaxLength(120).IsRequired();
        b.Property(o => o.Email).HasMaxLength(150).IsRequired();
        b.Property(o => o.Mobile).HasMaxLength(20).IsRequired();
        b.Property(o => o.NormalizedMobile).HasMaxLength(10).IsRequired();
        b.Property(o => o.Address).HasMaxLength(500);
        b.Property(o => o.City).HasMaxLength(80);
        b.Property(o => o.GstNumber).HasMaxLength(20);
        b.Property(o => o.ReraNumber).HasMaxLength(60);
        b.Property(o => o.FeatureOverrides).HasMaxLength(1000);
        b.Property(o => o.RegistrationSource).HasMaxLength(20).IsRequired();
        b.Property(o => o.StatusReason).HasMaxLength(500);
        b.Property(o => o.Remarks).HasMaxLength(1000);
        b.Property(o => o.RowVersion).IsRowVersion();
        b.HasOne(o => o.Plan).WithMany().HasForeignKey(o => o.PlanId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SubscriptionPlanConfiguration : IEntityTypeConfiguration<SubscriptionPlan>
{
    public void Configure(EntityTypeBuilder<SubscriptionPlan> b)
    {
        b.ToTable("SubscriptionPlans");
        b.Property(p => p.Code).HasMaxLength(40).IsRequired();
        b.Property(p => p.Name).HasMaxLength(100).IsRequired();
        b.Property(p => p.Description).HasMaxLength(500);
        b.Property(p => p.DurationUnit).HasMaxLength(10).IsRequired();
        b.Property(p => p.Price).HasPrecision(18, 2);
        b.Property(p => p.DiscountAmount).HasPrecision(18, 2);
        b.Property(p => p.Features).HasMaxLength(1000).IsRequired();
        b.HasIndex(p => p.Code).IsUnique();
    }
}

public class OrganizationSubscriptionConfiguration : IEntityTypeConfiguration<OrganizationSubscription>
{
    public void Configure(EntityTypeBuilder<OrganizationSubscription> b)
    {
        b.ToTable("OrganizationSubscriptions");
        b.Property(s => s.PlanName).HasMaxLength(100).IsRequired();
        b.Property(s => s.Action).HasMaxLength(20).IsRequired();
        b.Property(s => s.Amount).HasPrecision(18, 2);
        b.Property(s => s.DiscountAmount).HasPrecision(18, 2);
        b.Property(s => s.FinalAmount).HasPrecision(18, 2);
        b.Property(s => s.InvoiceNumber).HasMaxLength(30).IsRequired();
        b.Property(s => s.Status).HasMaxLength(20).IsRequired();
        b.Property(s => s.Remarks).HasMaxLength(1000);
        b.HasIndex(s => s.InvoiceNumber).IsUnique();
        b.HasIndex(s => s.RequestId).IsUnique();
        b.HasOne(s => s.Organization).WithMany().HasForeignKey(s => s.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SubscriptionPaymentConfiguration : IEntityTypeConfiguration<SubscriptionPayment>
{
    public void Configure(EntityTypeBuilder<SubscriptionPayment> b)
    {
        b.ToTable("SubscriptionPayments");
        b.Property(p => p.Amount).HasPrecision(18, 2);
        b.Property(p => p.Method).HasMaxLength(20).IsRequired();
        b.Property(p => p.Reference).HasMaxLength(100);
        b.Property(p => p.Status).HasMaxLength(20).IsRequired();
        b.Property(p => p.ReceiptNumber).HasMaxLength(30).IsRequired();
        b.Property(p => p.Remarks).HasMaxLength(1000);
        b.HasIndex(p => p.ReceiptNumber).IsUnique();
        b.HasIndex(p => p.RequestId).IsUnique();
        b.HasOne(p => p.Subscription).WithMany(s => s.Payments).HasForeignKey(p => p.SubscriptionId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class SubscriptionAuditConfiguration : IEntityTypeConfiguration<SubscriptionAudit>
{
    public void Configure(EntityTypeBuilder<SubscriptionAudit> b)
    {
        b.ToTable("SubscriptionAuditLog");
        b.Property(a => a.Id).HasColumnName("AuditId");
        b.Property(a => a.Action).HasMaxLength(40).IsRequired();
        b.Property(a => a.PreviousPlan).HasMaxLength(100);
        b.Property(a => a.NewPlan).HasMaxLength(100);
        b.Property(a => a.PreviousStatus).HasMaxLength(20);
        b.Property(a => a.NewStatus).HasMaxLength(20);
        b.Property(a => a.SubscriptionAmount).HasPrecision(18, 2);
        b.Property(a => a.DiscountAmount).HasPrecision(18, 2);
        b.Property(a => a.PaymentAmount).HasPrecision(18, 2);
        b.Property(a => a.PaymentReference).HasMaxLength(100);
        b.Property(a => a.PaymentStatus).HasMaxLength(20);
        b.Property(a => a.UpdatedByName).HasMaxLength(120);
        b.Property(a => a.Remarks).HasMaxLength(1000);
        b.HasIndex(a => new { a.OrganizationId, a.UpdatedAt });
    }
}
