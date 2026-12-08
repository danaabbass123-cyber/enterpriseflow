using EnterpriseFlow.Domain.Tasks;

namespace EnterpriseFlow.Application.Tasks;

public sealed record TaskDto(
    Guid Id, Guid ProjectId, string Title, string? Description, string Status, string Priority,
    Guid? AssigneeId, string? AssigneeName, DateOnly? DueDate, int SortOrder, string RowVersion, DateTime CreatedAt);

public sealed record CreateTaskRequest(
    Guid ProjectId, string Title, string? Description, string? Priority, Guid? AssigneeId, DateOnly? DueDate);

// The client sends ALL fields plus the RowVersion it read. Moving a card = the same request with a new Status.
public sealed record UpdateTaskRequest(
    string RowVersion, string Title, string? Description, string Status, string Priority,
    Guid? AssigneeId, DateOnly? DueDate);

public interface ITaskRepository
{
    Task<TaskItem?> GetAsync(Guid id, CancellationToken cancellationToken);
    void Add(TaskItem task);
    void SetExpectedVersion(TaskItem task, byte[] rowVersion);
    Task<int> GetNextSortOrderAsync(Guid projectId, TaskItemStatus status, CancellationToken cancellationToken);
}

public interface ITaskReader
{
    Task<TaskDto?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<List<TaskDto>> ListForProjectAsync(Guid projectId, CancellationToken cancellationToken);
    Task<List<TaskDto>> ListOpenAssignedToAsync(Guid userId, CancellationToken cancellationToken);
}