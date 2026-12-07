using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Projects;
using EnterpriseFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseFlow.Infrastructure.Persistence.Configurations;

public class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("Projects", table => table.HasCheckConstraint(
            "CK_Projects_DueDate",
            "[DueDate] IS NULL OR [StartDate] IS NULL OR [DueDate] >= [StartDate]"));

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name).IsRequired().HasMaxLength(200);
        builder.Property(p => p.Description).HasMaxLength(2000);
        builder.Property(p => p.Status).HasConversion<string>().HasMaxLength(20);

        // The index from the ERD, matching the project list query: org -> status -> due date.
        builder.HasIndex(p => new { p.OrganizationId, p.Status, p.DueDate });

        builder.HasOne<Organization>().WithMany().HasForeignKey(p => p.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(p => p.OwnerId).OnDelete(DeleteBehavior.Restrict);
    }
}