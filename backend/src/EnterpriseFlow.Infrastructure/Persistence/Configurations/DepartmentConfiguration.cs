using EnterpriseFlow.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseFlow.Infrastructure.Persistence.Configurations;

public class DepartmentConfiguration : IEntityTypeConfiguration<Department>
{
    public void Configure(EntityTypeBuilder<Department> builder)
    {
        builder.ToTable("Departments");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Name).IsRequired().HasMaxLength(Department.MaxNameLength);

        // US-10: names are unique INSIDE one organization (Acme and Beta can both have "Sales").
        builder.HasIndex(d => new { d.OrganizationId, d.Name }).IsUnique();

        builder.HasOne<Organization>().WithMany().HasForeignKey(d => d.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Department>().WithMany().HasForeignKey(d => d.ParentDepartmentId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);

        // Members point to their department. Deleting a department keeps its members, with "no department".
        builder.HasMany<OrganizationMember>().WithOne().HasForeignKey(m => m.DepartmentId).IsRequired(false).OnDelete(DeleteBehavior.SetNull);
    }
}