namespace EnterpriseFlow.Application.Tasks;

public sealed record TaskActivityDto(
    Guid Id, string Kind, string? Field, string? OldValue, string? NewValue,
    Guid? UserId, string? UserName, DateTime CreatedAt);

public interface ITaskHistoryReader
{
    Task<List<TaskActivityDto>> ListForTaskAsync(Guid taskId, CancellationToken cancellationToken);
}