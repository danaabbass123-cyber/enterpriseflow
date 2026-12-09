using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Tasks;

namespace EnterpriseFlow.Application.Tasks;

internal static class CommentRules
{
    public const int MaxMentions = 20;

    public static readonly Error NotFound = new("comment_not_found", "Comment not found.", ErrorType.NotFound);
    public static readonly Error NotAuthor = new("forbidden", "Only the author can edit this comment.", ErrorType.Forbidden);

    public static Error? ValidateContent(string? content) =>
        string.IsNullOrWhiteSpace(content) || content.Trim().Length > TaskComment.MaxLength
            ? TaskRules.Invalid("content", $"Comment text is required (max {TaskComment.MaxLength} characters).")
            : null;

    // Every ID in a request is client input: each mentioned person must be an ACTIVE member of THIS organization.
    public static async Task<Error?> ValidateMentionsAsync(IReadOnlyCollection<Guid> userIds, Guid organizationId,
        IMembershipReader memberships, CancellationToken cancellationToken)
    {
        if (userIds.Count > MaxMentions)
            return TaskRules.Invalid("mentionedUserIds", $"You can mention at most {MaxMentions} people.");

        foreach (var userId in userIds)
        {
            if (await memberships.GetActiveMembershipAsync(userId, organizationId, cancellationToken) is null)
                return TaskRules.Invalid("mentionedUserIds", "Everyone you mention must be a member of this organization.");
        }
        return null;
    }
}

public sealed class AddCommentHandler(
    ITaskRepository tasks,
    ICommentRepository comments,
    ICommentReader reader,
    IMembershipReader memberships,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<CommentDto>> HandleAsync(Guid taskId, AddCommentRequest request, CancellationToken cancellationToken)
    {
        if (CommentRules.ValidateContent(request.Content) is { } invalid)
            return Result<CommentDto>.Failure(invalid);

        // The tenant filter applies: another organization's task is simply not found (US-18: 404).
        var task = await tasks.GetAsync(taskId, cancellationToken);
        if (task is null)
            return Result<CommentDto>.Failure(TaskRules.NotFound);

        var mentioned = (request.MentionedUserIds ?? []).Distinct().ToList();
        if (await CommentRules.ValidateMentionsAsync(mentioned, task.OrganizationId, memberships, cancellationToken) is { } badMention)
            return Result<CommentDto>.Failure(badMention);

        var comment = TaskComment.Create(task.OrganizationId, task.Id, currentUser.UserId, request.Content, mentioned, DateTime.UtcNow);
        comments.Add(comment);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<CommentDto>.Success((await reader.GetAsync(comment.Id, cancellationToken))!);
    }
}

public sealed class EditCommentHandler(
    ICommentRepository comments,
    ICommentReader reader,
    IMembershipReader memberships,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<CommentDto>> HandleAsync(Guid id, EditCommentRequest request, CancellationToken cancellationToken)
    {
        if (CommentRules.ValidateContent(request.Content) is { } invalid)
            return Result<CommentDto>.Failure(invalid);

        var comment = await comments.GetAsync(id, cancellationToken);
        if (comment is null)
            return Result<CommentDto>.Failure(CommentRules.NotFound);

        // US-33: author only. Not even the Owner may change someone else's words.
        if (comment.AuthorId != currentUser.UserId)
            return Result<CommentDto>.Failure(CommentRules.NotAuthor);

        var mentioned = (request.MentionedUserIds ?? []).Distinct().ToList();
        if (await CommentRules.ValidateMentionsAsync(mentioned, comment.OrganizationId, memberships, cancellationToken) is { } badMention)
            return Result<CommentDto>.Failure(badMention);

        comment.Edit(request.Content, mentioned, DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<CommentDto>.Success((await reader.GetAsync(id, cancellationToken))!);
    }
}