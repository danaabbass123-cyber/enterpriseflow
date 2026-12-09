using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Tasks;

// One line of a task's history (US-20): who, when, which field, old value, new value.
// Append-only: rows are added, never changed or deleted.
public class TaskActivity : ITenantOwned
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid TaskId { get; private set; }
    public Guid? UserId { get; private set; }
    public string Kind { get; private set; } = string.Empty;   // Created, Changed, Commented, CommentEdited
    public string? Field { get; private set; }                 // Title, Status, Priority, Assignee, DueDate, Comment...
    public string? OldValue { get; private set; }
    public string? NewValue { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private TaskActivity() { } // used by EF Core only

    public static TaskActivity Create(Guid organizationId, Guid taskId, Guid? userId, string kind,
        string? field, string? oldValue, string? newValue, DateTime now) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            TaskId = taskId,
            UserId = userId,
            Kind = kind,
            Field = field,
            OldValue = oldValue,
            NewValue = newValue,
            CreatedAt = now
        };
}