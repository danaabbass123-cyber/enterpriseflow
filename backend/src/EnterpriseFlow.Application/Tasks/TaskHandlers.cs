using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Application.Projects;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Tasks;

namespace EnterpriseFlow.Application.Tasks;

internal static class TaskRules
{
    public static readonly Error NotFound = new("task_not_found", "Task not found.", ErrorType.NotFound);

    public static readonly Error Conflict = new("concurrency_conflict",
        "This task was changed by someone else. Reload to see the latest version.", ErrorType.Conflict);

    public static Error Invalid(string field, string message) =>
        new("validation_failed", "One or more fields are invalid.", ErrorType.Validation,
            new Dictionary<string, string[]> { [field] = [message] });

    public static bool TryParse<TEnum>(string? value, out TEnum result) where TEnum : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out result) && Enum.IsDefined(result);

    public static bool IsValidTitle(string? title) =>
        !string.IsNullOrWhiteSpace(title) && title.Trim().Length <= 200;
}

public sealed class CreateTaskHandler(
    ITaskRepository tasks,
    ITaskReader reader,
    IProjectRepository projects,
    IMembershipReader memberships,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<TaskDto>> HandleAsync(CreateTaskRequest request, CancellationToken cancellationToken)
    {
        if (!TaskRules.IsValidTitle(request.Title))
            return Result<TaskDto>.Failure(TaskRules.Invalid("title", "Task title is required (max 200 characters)."));

        var priority = TaskPriority.Medium;
        if (request.Priority is not null && !TaskRules.TryParse(request.Priority, out priority))
            return Result<TaskDto>.Failure(TaskRules.Invalid("priority", "Priority must be Low, Medium or High."));

        // The tenant filter applies: a project of another organization is not found.
        if (await projects.GetAsync(request.ProjectId, cancellationToken) is null)
            return Result<TaskDto>.Failure(new Error("project_not_found", "Project not found.", ErrorType.NotFound));

        var organizationId = tenant.OrganizationId!.Value;
        if (request.AssigneeId is { } assigneeId &&
            await memberships.GetActiveMembershipAsync(assigneeId, organizationId, cancellationToken) is null)
            return Result<TaskDto>.Failure(TaskRules.Invalid("assigneeId", "The assignee must be a member of this organization."));

        var sortOrder = await tasks.GetNextSortOrderAsync(request.ProjectId, TaskItemStatus.Todo, cancellationToken);
        var task = TaskItem.Create(organizationId, request.ProjectId, request.Title, request.Description,
            priority, request.AssigneeId, request.DueDate, sortOrder, currentUser.UserId, DateTime.UtcNow);

        tasks.Add(task);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<TaskDto>.Success((await reader.GetAsync(task.Id, cancellationToken))!);
    }
}

public sealed class UpdateTaskHandler(
    ITaskRepository tasks,
    ITaskReader reader,
    IMembershipReader memberships,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<TaskDto>> HandleAsync(Guid id, UpdateTaskRequest request, CancellationToken cancellationToken)
    {
        // 1. Validate the input.
        byte[] rowVersion;
        try { rowVersion = Convert.FromBase64String(request.RowVersion ?? string.Empty); }
        catch (FormatException) { return Result<TaskDto>.Failure(TaskRules.Invalid("rowVersion", "A valid rowVersion is required.")); }

        if (!TaskRules.IsValidTitle(request.Title))
            return Result<TaskDto>.Failure(TaskRules.Invalid("title", "Task title is required (max 200 characters)."));
        if (!TaskRules.TryParse(request.Status, out TaskItemStatus status))
            return Result<TaskDto>.Failure(TaskRules.Invalid("status", "Status must be Todo, InProgress or Done."));
        if (!TaskRules.TryParse(request.Priority, out TaskPriority priority))
            return Result<TaskDto>.Failure(TaskRules.Invalid("priority", "Priority must be Low, Medium or High."));

        // 2. Load it. The tenant filter applies: another organization's task is simply not found.
        var task = await tasks.GetAsync(id, cancellationToken);
        if (task is null)
            return Result<TaskDto>.Failure(TaskRules.NotFound);

        // 3. Resource rule (RBAC is not enough alone, Concept 3):
        //    without tasks.assign, you may only change tasks assigned to YOU, and not reassign them.
        var canManageAllTasks = tenant.HasPermission(Permissions.TasksAssign);
        if (!canManageAllTasks && task.AssigneeId != currentUser.UserId)
            return Result<TaskDto>.Failure(new Error("forbidden", "You can only update tasks assigned to you.", ErrorType.Forbidden));
        if (!canManageAllTasks && request.AssigneeId != task.AssigneeId)
            return Result<TaskDto>.Failure(new Error("forbidden", "You cannot change who a task is assigned to.", ErrorType.Forbidden));

        if (request.AssigneeId != task.AssigneeId && request.AssigneeId is { } newAssignee &&
            await memberships.GetActiveMembershipAsync(newAssignee, task.OrganizationId, cancellationToken) is null)
            return Result<TaskDto>.Failure(TaskRules.Invalid("assigneeId", "The assignee must be a member of this organization."));

        // 4. Concept 6: is the version the client read still the current one?
        if (!task.HasVersion(rowVersion))
            return Result<TaskDto>.Failure(TaskRules.Conflict);
        tasks.SetExpectedVersion(task, rowVersion); // also protects against a change between our read and our save

        // 5. Apply the changes.
        var now = DateTime.UtcNow;
        task.UpdateDetails(request.Title, request.Description, priority, request.DueDate, now);
        task.Assign(request.AssigneeId, now);
        if (status != task.Status)
            task.MoveTo(status, await tasks.GetNextSortOrderAsync(task.ProjectId, status, cancellationToken), now);

        // 6. Save. If someone else saved in the meantime, the database refuses: 409.
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return Result<TaskDto>.Failure(TaskRules.Conflict);
        }

        return Result<TaskDto>.Success((await reader.GetAsync(id, cancellationToken))!);
    }
}