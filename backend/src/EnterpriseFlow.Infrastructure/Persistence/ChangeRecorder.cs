using System.Text.Json;
using EnterpriseFlow.Domain.Audit;
using EnterpriseFlow.Domain.Common;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using EnterpriseFlow.Domain.Requests;
namespace EnterpriseFlow.Infrastructure.Persistence;

// Looks at everything EF Core is about to save and turns it into history and audit rows.
// Called from AppDbContext.SaveChangesAsync, so the rows are saved in the SAME transaction.
internal static class ChangeRecorder
{
    // The task fields people care about. UpdatedAt, SortOrder and RowVersion change all the time: not history.
    private static readonly string[] TaskFields =
    [
        nameof(TaskItem.Title), nameof(TaskItem.Description), nameof(TaskItem.Status), nameof(TaskItem.Priority),
        nameof(TaskItem.AssigneeId), nameof(TaskItem.DueDate), nameof(TaskItem.IsDeleted)
    ];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static List<object> CreateRecords(ChangeTracker changeTracker, Guid? userId, DateTime now)
    {
        var records = new List<object>();

        foreach (var entry in changeTracker.Entries().ToList())
        {
            // Append-only, enforced here too: history and audit rows can only be ADDED.
            if (entry.Entity is TaskActivity or AuditEntry or ApprovalAction)
            {
                if (entry.State is EntityState.Modified or EntityState.Deleted)
                    throw new InvalidOperationException("History and audit entries are append-only: they cannot be changed or deleted.");
                continue;
            }

            switch (entry.Entity)
            {
                case TaskItem task:
                    records.AddRange(ForTask(entry, task, userId, now));
                    break;
                case TaskComment comment:
                    records.AddRange(ForComment(entry, comment, userId, now));
                    break;
                                    case TaskAttachment attachment:
                    records.AddRange(ForAttachment(entry, attachment, userId, now));
                    break;
            }

            if (entry.Entity is IAuditable && ForAudit(entry, userId, now) is { } audit)
                records.Add(audit);
        }

        return records;
    }

    private static IEnumerable<TaskActivity> ForTask(EntityEntry entry, TaskItem task, Guid? userId, DateTime now)
    {
        if (entry.State == EntityState.Added)
        {
            yield return TaskActivity.Create(task.OrganizationId, task.Id, userId, "Created", null, null, task.Title, now);
            yield break;
        }
        if (entry.State != EntityState.Modified) yield break;

        foreach (var name in TaskFields)
        {
            var property = entry.Property(name);
            if (!property.IsModified || Equals(property.OriginalValue, property.CurrentValue)) continue;

            var field = name == nameof(TaskItem.AssigneeId) ? "Assignee" : name;
            yield return TaskActivity.Create(task.OrganizationId, task.Id, userId, "Changed", field,
                Format(property.OriginalValue), Format(property.CurrentValue), now);
        }
    }

    private static IEnumerable<TaskActivity> ForComment(EntityEntry entry, TaskComment comment, Guid? userId, DateTime now)
    {
        if (entry.State == EntityState.Added)
        {
            yield return TaskActivity.Create(comment.OrganizationId, comment.TaskId, userId, "Commented", "Comment", null, comment.Content, now);
            yield break;
        }

        // US-33: the OLD text is kept here, so editing a comment never hides what was said.
        var content = entry.Property(nameof(TaskComment.Content));
        if (entry.State == EntityState.Modified && content.IsModified && !Equals(content.OriginalValue, content.CurrentValue))
        {
            yield return TaskActivity.Create(comment.OrganizationId, comment.TaskId, userId, "CommentEdited", "Comment",
                Format(content.OriginalValue), Format(content.CurrentValue), now);
        }
    }
    // Day 13: attaching and removing files shows in the task's history (US-20).
    private static IEnumerable<TaskActivity> ForAttachment(EntityEntry entry, TaskAttachment attachment, Guid? userId, DateTime now)
    {
        if (entry.State == EntityState.Added)
            yield return TaskActivity.Create(attachment.OrganizationId, attachment.TaskId, userId,
                "Attached", "Attachment", null, attachment.FileName, now);
        else if (entry.State == EntityState.Deleted)
            yield return TaskActivity.Create(attachment.OrganizationId, attachment.TaskId, userId,
                "AttachmentRemoved", "Attachment", attachment.FileName, null, now);
    }
    private static AuditEntry? ForAudit(EntityEntry entry, Guid? userId, DateTime now)
    {
        if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) return null;

        // Which organization does this belong to? An Organization IS one; everything else has OrganizationId.
        Guid? organizationId = entry.Entity is Organization organization
            ? organization.Id
            : entry.Metadata.FindProperty("OrganizationId") is null ? null : (Guid?)entry.Property("OrganizationId").CurrentValue;
        if (organizationId is null) return null;

        // Never copy secrets (TokenHash, PasswordHash...) into the audit log.
        var properties = entry.Properties
                    .Where(p => !p.Metadata.IsPrimaryKey() && !p.Metadata.IsConcurrencyToken
                        && !p.Metadata.Name.EndsWith("Hash", StringComparison.Ordinal))
           
            .ToList();

        Dictionary<string, object?> changes = entry.State == EntityState.Modified
            ? properties
                .Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue))
                .ToDictionary(p => p.Metadata.Name, p => (object?)new { old = Format(p.OriginalValue), @new = Format(p.CurrentValue) })
            : properties.ToDictionary(p => p.Metadata.Name, p => (object?)Format(p.CurrentValue));

        if (entry.State == EntityState.Modified && changes.Count == 0) return null; // nothing really changed

        var entityType = entry.Metadata.ClrType.Name;
        var verb = entry.State switch { EntityState.Added => "Created", EntityState.Deleted => "Deleted", _ => "Updated" };
        var entityId = entry.Property("Id").CurrentValue is Guid id ? id : Guid.Empty;

        return AuditEntry.Create(organizationId.Value, userId, $"{entityType}.{verb}", entityType, entityId,
            JsonSerializer.Serialize(changes, Json), now);
    }

    private static string? Format(object? value) => value switch
    {
        null => null,
        DateOnly date => date.ToString("yyyy-MM-dd"),
        DateTime time => time.ToString("O"),
        _ => value.ToString()
    };
}