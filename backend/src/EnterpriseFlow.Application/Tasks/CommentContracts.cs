using EnterpriseFlow.Domain.Tasks;

namespace EnterpriseFlow.Application.Tasks;

public sealed record MentionDto(Guid UserId, string DisplayName);

public sealed record CommentDto(
    Guid Id, Guid TaskId, Guid AuthorId, string AuthorName, string Content,
    DateTime CreatedAt, DateTime? EditedAt, List<MentionDto> Mentions);

public sealed record AddCommentRequest(string Content, List<Guid>? MentionedUserIds);

public sealed record EditCommentRequest(string Content, List<Guid>? MentionedUserIds);

public interface ICommentRepository
{
    Task<TaskComment?> GetAsync(Guid id, CancellationToken cancellationToken);
    void Add(TaskComment comment);
}

public interface ICommentReader
{
    Task<CommentDto?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<List<CommentDto>> ListForTaskAsync(Guid taskId, CancellationToken cancellationToken);
}