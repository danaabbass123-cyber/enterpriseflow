using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Domain.Tasks;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class TaskRepository(AppDbContext db) : ITaskRepository
{
    public Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Tasks.SingleOrDefaultAsync(t => t.Id == id && !t.IsDeleted, cancellationToken);

    public void Add(TaskItem task) => db.Tasks.Add(task);

    // EF Core adds "WHERE RowVersion = @expected" to the UPDATE: the database itself refuses a stale save.
    public void SetExpectedVersion(TaskItem task, byte[] rowVersion) =>
        db.Entry(task).Property(t => t.RowVersion).OriginalValue = rowVersion;

    public async Task<int> GetNextSortOrderAsync(Guid projectId, TaskItemStatus status, CancellationToken cancellationToken) =>
        (await db.Tasks
            .Where(t => t.ProjectId == projectId && t.Status == status)
            .MaxAsync(t => (int?)t.SortOrder, cancellationToken) ?? 0) + 1;
}

public sealed class TaskReader(AppDbContext db) : ITaskReader
{
    public Task<TaskDto?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Rows().Where(r => r.Task.Id == id).Select(ToDto).SingleOrDefaultAsync(cancellationToken);

    public Task<List<TaskDto>> ListForProjectAsync(Guid projectId, CancellationToken cancellationToken) =>
        Rows().Where(r => r.Task.ProjectId == projectId)
            .OrderBy(r => r.Task.Status).ThenBy(r => r.Task.SortOrder)
            .Select(ToDto).ToListAsync(cancellationToken);

    // My Work (US-17): my open tasks, soonest due date first, then High before Medium before Low.
    public Task<List<TaskDto>> ListOpenAssignedToAsync(Guid userId, CancellationToken cancellationToken) =>
        Rows().Where(r => r.Task.AssigneeId == userId && r.Task.Status != TaskItemStatus.Done)
            .OrderBy(r => r.Task.DueDate == null)
            .ThenBy(r => r.Task.DueDate)
            .ThenBy(r => r.Task.Priority == TaskPriority.High ? 0 : r.Task.Priority == TaskPriority.Medium ? 1 : 2)
            .Select(ToDto).ToListAsync(cancellationToken);

    // Tasks with their assignee's name (a LEFT JOIN, because the assignee is optional).
    private IQueryable<TaskRow> Rows() =>
        from t in db.Tasks
        where !t.IsDeleted
        join u in db.Users on t.AssigneeId equals (Guid?)u.Id into assignees
        from a in assignees.DefaultIfEmpty()
        select new TaskRow { Task = t, AssigneeName = a != null ? a.DisplayName : null };

    private static readonly System.Linq.Expressions.Expression<Func<TaskRow, TaskDto>> ToDto = r =>
        new TaskDto(r.Task.Id, r.Task.ProjectId, r.Task.Title, r.Task.Description,
            r.Task.Status.ToString(), r.Task.Priority.ToString(), r.Task.AssigneeId, r.AssigneeName,
            r.Task.DueDate, r.Task.SortOrder, Convert.ToBase64String(r.Task.RowVersion), r.Task.CreatedAt);

    private sealed class TaskRow
    {
        public TaskItem Task { get; init; } = null!;
        public string? AssigneeName { get; init; }
    }
}