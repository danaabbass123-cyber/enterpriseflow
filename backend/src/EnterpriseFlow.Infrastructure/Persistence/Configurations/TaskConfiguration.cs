using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Projects;
using EnterpriseFlow.Domain.Tasks;
using EnterpriseFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseFlow.Infrastructure.Persistence.Configurations;

public class TaskConfiguration : IEntityTypeConfiguration<TaskItem>
{
    public void Configure(EntityTypeBuilder<TaskItem> builder)
    {
        builder.ToTable("Tasks");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.Title).IsRequired().HasMaxLength(200);
        builder.Property(t => t.Description).HasMaxLength(4000);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Priority).HasConversion<string>().HasMaxLength(20);

        // Concept 6: SQL Server "rowversion" column, changed automatically on every UPDATE.
        builder.Property(t => t.RowVersion).IsRowVersion();

        // The two indexes from the ERD: the Kanban board and the My Work page.
        builder.HasIndex(t => new { t.OrganizationId, t.ProjectId, t.Status, t.SortOrder });
        builder.HasIndex(t => new { t.OrganizationId, t.AssigneeId, t.Status, t.DueDate });

        builder.HasOne<Organization>().WithMany().HasForeignKey(t => t.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Project>().WithMany().HasForeignKey(t => t.ProjectId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.AssigneeId).IsRequired(false).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<User>().WithMany().HasForeignKey(t => t.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }
}