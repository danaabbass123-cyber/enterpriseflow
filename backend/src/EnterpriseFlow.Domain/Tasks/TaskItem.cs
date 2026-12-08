using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Tasks;

public enum TaskItemStatus
{
    Todo,
    InProgress,
    Done
}

public enum TaskPriority
{
    Low,
    Medium,
    High
}

// Called TaskItem, not Task, so it never gets confused with C#'s own Task (async code).
public class TaskItem : ITenantOwned
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public TaskItemStatus Status { get; private set; }
    public TaskPriority Priority { get; private set; }
    public Guid? AssigneeId { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public int SortOrder { get; private set; }
    public Guid CreatedById { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public bool IsDeleted { get; private set; }

    // Concept 6: SQL Server changes this automatically on every update.
    public byte[] RowVersion { get; private set; } = [];

    private TaskItem() { } // used by EF Core only

    public static TaskItem Create(Guid organizationId, Guid projectId, string title, string? description,
        TaskPriority priority, Guid? assigneeId, DateOnly? dueDate, int sortOrder, Guid createdById, DateTime now)
    {
        var task = new TaskItem
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            ProjectId = projectId,
            Status = TaskItemStatus.Todo,
            AssigneeId = assigneeId,
            SortOrder = sortOrder,
            CreatedById = createdById,
            CreatedAt = now
        };
        task.UpdateDetails(title, description, priority, dueDate, now);
        return task;
    }

    public void UpdateDetails(string title, string? description, TaskPriority priority, DateOnly? dueDate, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new DomainException("Task title is required.");

        Title = title.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Priority = priority;
        DueDate = dueDate;
        UpdatedAt = now;
    }

    public void Assign(Guid? assigneeId, DateTime now)
    {
        AssigneeId = assigneeId;
        UpdatedAt = now;
    }

    public void MoveTo(TaskItemStatus status, int sortOrder, DateTime now)
    {
        Status = status;
        SortOrder = sortOrder;
        UpdatedAt = now;
    }

    public bool HasVersion(byte[] rowVersion) => RowVersion.AsSpan().SequenceEqual(rowVersion);
}