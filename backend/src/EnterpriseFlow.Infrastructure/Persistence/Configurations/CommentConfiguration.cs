using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Tasks;
using EnterpriseFlow.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EnterpriseFlow.Infrastructure.Persistence.Configurations;

public class CommentConfiguration : IEntityTypeConfiguration<TaskComment>
{
    public void Configure(EntityTypeBuilder<TaskComment> builder)
    {
        builder.ToTable("TaskComments");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Content).IsRequired().HasMaxLength(TaskComment.MaxLength);

        // The comments of one task, oldest first.
        builder.HasIndex(c => new { c.OrganizationId, c.TaskId, c.CreatedAt });

        builder.HasOne<Organization>().WithMany().HasForeignKey(c => c.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<TaskItem>().WithMany().HasForeignKey(c => c.TaskId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(c => c.AuthorId).OnDelete(DeleteBehavior.Restrict);

        // Mentions belong to their comment; EF Core fills the private _mentions list.
        builder.HasMany(c => c.Mentions).WithOne().HasForeignKey(m => m.CommentId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(c => c.Mentions).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public class CommentMentionConfiguration : IEntityTypeConfiguration<CommentMention>
{
    public void Configure(EntityTypeBuilder<CommentMention> builder)
    {
        builder.ToTable("CommentMentions");
        builder.HasKey(m => m.Id);

        // We create the Id ourselves (Guid.NewGuid()). Without this line, EF Core would think a NEW mention
        // added during an edit already exists, and try to UPDATE it instead of INSERT it.
        builder.Property(m => m.Id).ValueGeneratedNever();

        builder.HasIndex(m => new { m.CommentId, m.UserId }).IsUnique(); // one person, once per comment
        builder.HasIndex(m => new { m.OrganizationId, m.UserId });       // "where was I mentioned?" (Day 11)

        builder.HasOne<Organization>().WithMany().HasForeignKey(m => m.OrganizationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}