using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PropertyPro.Application.Common;
using PropertyPro.Domain.Entities;

namespace PropertyPro.Infrastructure.Persistence.Configurations;

// Tables: Database/VisitorEntry/01-install.sql. Key columns are mapped in AppDbContext.KeyColumns.

public class PropertyVisitorQrCodeConfiguration : IEntityTypeConfiguration<PropertyVisitorQrCode>
{
    public void Configure(EntityTypeBuilder<PropertyVisitorQrCode> b)
    {
        b.ToTable("PropertyVisitorQRCodes");
        b.Property(q => q.Token).HasMaxLength(64).IsUnicode(false).IsRequired();
        b.HasIndex(q => q.Token).IsUnique();
        b.HasIndex(q => q.PropertyId).IsUnique();
        b.HasOne(q => q.Property).WithMany().HasForeignKey(q => q.PropertyId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PropertyVisitorConfiguration : IEntityTypeConfiguration<PropertyVisitor>
{
    public void Configure(EntityTypeBuilder<PropertyVisitor> b)
    {
        b.ToTable("PropertyVisitors");
        b.HasQueryFilter(QueryFilters.SoftDelete, v => !v.IsDeleted);
        b.Property(v => v.VisitorCode).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(v => v.FullName).HasMaxLength(100).IsRequired();
        b.Property(v => v.Phone).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(v => v.NormalizedPhone).HasMaxLength(10).IsUnicode(false).IsRequired();
        b.Property(v => v.Email).HasMaxLength(150);
        b.Property(v => v.City).HasMaxLength(80);
        b.HasIndex(v => new { v.OrganizationId, v.NormalizedPhone }).IsUnique().HasFilter("\"IsDeleted\" = false");
        b.HasOne(v => v.Customer).WithMany().HasForeignKey(v => v.CustomerId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class VisitorVisitConfiguration : IEntityTypeConfiguration<VisitorVisit>
{
    public void Configure(EntityTypeBuilder<VisitorVisit> b)
    {
        b.ToTable("VisitorVisitHistory");
        b.HasQueryFilter(QueryFilters.SoftDelete, v => !v.IsDeleted);
        b.Property(v => v.EntrySource).HasMaxLength(10).IsUnicode(false).IsRequired();
        b.Property(v => v.InterestedType).HasMaxLength(20).IsUnicode(false);
        b.Property(v => v.Configuration).HasMaxLength(30);
        b.Property(v => v.BudgetRange).HasMaxLength(40);
        b.Property(v => v.Purpose).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(v => v.ReferenceSource).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(v => v.Remarks).HasMaxLength(1000);
        b.Property(v => v.Status).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.HasIndex(v => v.SubmissionId).IsUnique();
        b.HasIndex(v => new { v.VisitorId, v.VisitedAt });
        b.HasIndex(v => new { v.PropertyId, v.VisitedAt });
        b.HasOne(v => v.Visitor).WithMany(p => p.Visits).HasForeignKey(v => v.VisitorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(v => v.Property).WithMany().HasForeignKey(v => v.PropertyId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<PropertyVisitorQrCode>().WithMany().HasForeignKey(v => v.QrCodeId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(v => v.AssignedAgent).WithMany().HasForeignKey(v => v.AssignedAgentId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(v => v.Lead).WithMany().HasForeignKey(v => v.LeadId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(v => v.Deal).WithMany().HasForeignKey(v => v.DealId).OnDelete(DeleteBehavior.NoAction);
    }
}

public class VisitorStatusChangeConfiguration : IEntityTypeConfiguration<VisitorStatusChange>
{
    public void Configure(EntityTypeBuilder<VisitorStatusChange> b)
    {
        b.ToTable("VisitorStatusHistory");
        b.Property(h => h.FromStatus).HasMaxLength(20).IsUnicode(false);
        b.Property(h => h.ToStatus).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(h => h.Note).HasMaxLength(500);
        b.Property(h => h.ChangedByName).HasMaxLength(100).IsRequired();
        b.HasIndex(h => new { h.VisitId, h.CreatedDate });
        b.HasOne(h => h.Visit).WithMany(v => v.StatusHistory).HasForeignKey(h => h.VisitId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class VisitorFollowUpConfiguration : IEntityTypeConfiguration<VisitorFollowUp>
{
    public void Configure(EntityTypeBuilder<VisitorFollowUp> b)
    {
        b.ToTable("VisitorFollowUps");
        b.Property(f => f.DueDate).HasColumnName("DueAt");
        b.Property(f => f.CompletedDate).HasColumnName("CompletedAt");
        b.Property(f => f.FollowUpType).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(f => f.Status).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.Property(f => f.Notes).HasMaxLength(1000);
        b.Property(f => f.Outcome).HasMaxLength(1000);
        b.HasIndex(f => new { f.Status, f.DueDate });
        b.HasOne(f => f.Visit).WithMany(v => v.FollowUps).HasForeignKey(f => f.VisitId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(f => f.AssignedAgent).WithMany().HasForeignKey(f => f.AssignedAgentId).OnDelete(DeleteBehavior.NoAction);
    }
}
