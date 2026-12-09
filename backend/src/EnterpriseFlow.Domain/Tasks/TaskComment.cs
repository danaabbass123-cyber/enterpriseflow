using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Tasks;

public class TaskComment : ITenantOwned
{
    public const int MaxLength = 4000;
    private readonly List<CommentMention> _mentions = [];

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid TaskId { get; private set; }
    public Guid AuthorId { get; private set; }
    public string Content { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
    public DateTime? EditedAt { get; private set; } // not null = show "(edited)"
    public bool IsDeleted { get; private set; }
    public IReadOnlyCollection<CommentMention> Mentions => _mentions;

    private TaskComment() { } // used by EF Core only

    public static TaskComment Create(Guid organizationId, Guid taskId, Guid authorId, string content,
        IEnumerable<Guid> mentionedUserIds, DateTime now)
    {
        var comment = new TaskComment
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            TaskId = taskId,
            AuthorId = authorId,
            CreatedAt = now
        };
        comment.SetContent(content);
        comment.SetMentions(mentionedUserIds);
        return comment;
    }

    public void Edit(string content, IEnumerable<Guid> mentionedUserIds, DateTime now)
    {
        SetContent(content);
        SetMentions(mentionedUserIds);
        EditedAt = now;
    }

    private void SetContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
            throw new DomainException("Comment text is required.");
        if (content.Trim().Length > MaxLength)
            throw new DomainException($"Comment text cannot be longer than {MaxLength} characters.");
        Content = content.Trim();
    }

    // Keeps exactly the given people: removes the ones no longer mentioned, adds the new ones.
    private void SetMentions(IEnumerable<Guid> userIds)
    {
        var wanted = userIds.ToHashSet();
        _mentions.RemoveAll(m => !wanted.Contains(m.UserId));
        foreach (var userId in wanted.Where(id => _mentions.All(m => m.UserId != id)))
            _mentions.Add(CommentMention.Create(OrganizationId, Id, userId));
    }
}

// One row per mentioned person. Day 11 will send each of them a notification.
public class CommentMention : ITenantOwned
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid CommentId { get; private set; }
    public Guid UserId { get; private set; }

    private CommentMention() { } // used by EF Core only

    internal static CommentMention Create(Guid organizationId, Guid commentId, Guid userId) =>
        new() { Id = Guid.NewGuid(), OrganizationId = organizationId, CommentId = commentId, UserId = userId };
}