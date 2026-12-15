
using EnterpriseFlow.Domain.Audit;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Tasks;
using EnterpriseFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseFlow.Infrastructure.Persistence.Configurations;

public class TaskActivityConfiguration : IEntityTypeConfiguration<TaskActivity>
{
    public void Configure(EntityTypeBuilder<TaskActivity> builder)
    {
        builder.ToTable("TaskActivities");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Kind).IsRequired().HasMaxLength(30);
        builder.Property(a => a.Field).HasMaxLength(50);
        builder.Property(a => a.OldValue).HasMaxLength(4000);
        builder.Property(a => a.NewValue).HasMaxLength(4000);

        builder.HasIndex(a => new { a.OrganizationId, a.TaskId, a.CreatedAt }); // the History tab

        // Day 12: the dashboard's activity feed (newest first). SQL Server reads the newest rows and stops after 15.
        builder.HasIndex(a => new { a.OrganizationId, a.CreatedAt }, "IX_TaskActivities_Feed");

        // Day 12: "tasks completed per week". A FILTERED index: it only contains the "Status -> Done" rows,
        // already sorted by date, plus UserId for the people filter. Small, and exactly what the query needs.
        builder.HasIndex(a => new { a.OrganizationId, a.CreatedAt }, "IX_TaskActivities_Completions")
            .HasFilter("[Kind] = N'Changed' AND [Field] = N'Status' AND [NewValue] = N'Done'")
            .IncludeProperties(a => a.UserId);

        builder.HasOne<Organization>().WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaskItem>().WithMany().HasForeignKey(a => a.TaskId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

public class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditLogs");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Action).IsRequired().HasMaxLength(100);
        builder.Property(a => a.EntityType).IsRequired().HasMaxLength(100);
        builder.Property(a => a.Changes).IsRequired(); // nvarchar(max) JSON

        builder.HasIndex(a => new { a.OrganizationId, a.CreatedAt }); // the Audit log page, newest first

        builder.HasOne<Organization>().WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}