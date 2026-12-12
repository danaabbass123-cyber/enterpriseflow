using EnterpriseFlow.Domain.Notifications;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseFlow.Infrastructure.Persistence.Configurations;

public class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("Notifications");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Type).HasConversion<string>().HasMaxLength(40);
        builder.Property(n => n.Subject).IsRequired().HasMaxLength(Notification.MaxSubjectLength);
        builder.Property(n => n.Link).IsRequired().HasMaxLength(300);

        // The bell: MY notifications in this organization, unread first, newest first.
        builder.HasIndex(n => new { n.OrganizationId, n.RecipientId, n.ReadAt, n.CreatedAt });

        builder.HasOne<Organization>().WithMany().HasForeignKey(n => n.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(n => n.RecipientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(n => n.ActorId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
    }
}

public class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Type).IsRequired().HasMaxLength(50);
        builder.Property(m => m.Payload).IsRequired(); // nvarchar(max) JSON
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.LastError).HasMaxLength(2000);

        // The worker's question every 2 seconds: "which Pending messages are due now?"
        builder.HasIndex(m => new { m.Status, m.NextAttemptAt });

        builder.HasOne<Organization>().WithMany().HasForeignKey(m => m.OrganizationId).OnDelete(DeleteBehavior.Restrict);
    }
}