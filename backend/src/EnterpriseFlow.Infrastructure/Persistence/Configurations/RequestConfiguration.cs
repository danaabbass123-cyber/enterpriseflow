using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Requests;
using EnterpriseFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseFlow.Infrastructure.Persistence.Configurations;

public class LeaveRequestConfiguration : IEntityTypeConfiguration<LeaveRequest>
{
    public void Configure(EntityTypeBuilder<LeaveRequest> builder)
    {
        // Defense in depth: even a bug in our code cannot store an end date before the start date.
        builder.ToTable("LeaveRequests", t => t.HasCheckConstraint("CK_LeaveRequests_Dates", "[EndDate] >= [StartDate]"));
        builder.HasKey(r => r.Id);

        builder.Property(r => r.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.State).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Reason).HasMaxLength(LeaveRequest.MaxReasonLength);
        builder.Property(r => r.IdempotencyKey).HasMaxLength(100);
        builder.Property(r => r.RowVersion).IsRowVersion();

        builder.HasIndex(r => new { r.OrganizationId, r.SubmitterId, r.State });       // "My requests"
        builder.HasIndex(r => new { r.OrganizationId, r.CurrentApproverId, r.State }); // the approval inbox

        // Concept 6: one request per idempotency key and person. The DATABASE refuses a duplicate.
        builder.HasIndex(r => new { r.OrganizationId, r.SubmitterId, r.IdempotencyKey })
            .IsUnique().HasFilter("[IdempotencyKey] IS NOT NULL");

        builder.HasOne<Organization>().WithMany().HasForeignKey(r => r.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.SubmitterId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.CurrentApproverId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WorkflowDefinition>().WithMany().HasForeignKey(r => r.WorkflowDefinitionId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(r => r.Actions).WithOne().HasForeignKey(a => a.RequestId).OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(r => r.Actions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public class ApprovalActionConfiguration : IEntityTypeConfiguration<ApprovalAction>
{
    public void Configure(EntityTypeBuilder<ApprovalAction> builder)
    {
        builder.ToTable("ApprovalActions");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever(); // we create the Guid (same reason as CommentMention)
        builder.Property(a => a.Action).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.FromState).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.ToState).HasConversion<string>().HasMaxLength(20);
        builder.Property(a => a.Reason).HasMaxLength(LeaveRequest.MaxReasonLength);

        builder.HasIndex(a => new { a.OrganizationId, a.RequestId, a.CreatedAt }); // the timeline

        builder.HasOne<Organization>().WithMany().HasForeignKey(a => a.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class WorkflowDefinitionConfiguration : IEntityTypeConfiguration<WorkflowDefinition>
{
    public void Configure(EntityTypeBuilder<WorkflowDefinition> builder)
    {
        builder.ToTable("WorkflowDefinitions");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.Key).IsRequired().HasMaxLength(50);

        builder.HasIndex(w => new { w.OrganizationId, w.Key, w.Version }).IsUnique(); // version 2 exists only once

        builder.HasOne<Organization>().WithMany().HasForeignKey(w => w.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(w => w.HrApproverId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(w => w.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }
}