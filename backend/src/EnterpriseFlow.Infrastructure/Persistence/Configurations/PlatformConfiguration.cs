using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Platform;
using EnterpriseFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseFlow.Infrastructure.Persistence.Configurations;

public class PlatformAuditEntryConfiguration : IEntityTypeConfiguration<PlatformAuditEntry>
{
    public void Configure(EntityTypeBuilder<PlatformAuditEntry> builder)
    {
        builder.ToTable("PlatformAuditLog");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Action).IsRequired().HasMaxLength(100);
        builder.Property(a => a.TargetType).IsRequired().HasMaxLength(50);
        builder.Property(a => a.TargetName).IsRequired().HasMaxLength(300);
        builder.Property(a => a.Reason).IsRequired().HasMaxLength(Organization.MaxReasonLength);
        builder.HasIndex(a => a.CreatedAt); // newest first

        builder.HasOne<User>().WithMany().HasForeignKey(a => a.ActorUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

// Day 13: the suspension columns of Organizations, kept here so OrganizationConfiguration.cs doesn't change.
// (EF Core combines several configurations of the same entity.)
public class OrganizationSuspensionConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder) =>
        builder.Property(o => o.SuspensionReason).HasMaxLength(Organization.MaxReasonLength);
}