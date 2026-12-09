using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Domain.Tasks;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class CommentRepository(AppDbContext db) : ICommentRepository
{
    // Include: load the mentions too, so Edit can add and remove them.
    public Task<TaskComment?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.TaskComments.Include(c => c.Mentions).SingleOrDefaultAsync(c => c.Id == id && !c.IsDeleted, cancellationToken);

    public void Add(TaskComment comment) => db.TaskComments.Add(comment);
}

public sealed class CommentReader(AppDbContext db) : ICommentReader
{
    public async Task<CommentDto?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        (await LoadAsync(db.TaskComments.Where(c => c.Id == id), cancellationToken)).SingleOrDefault();

    public Task<List<CommentDto>> ListForTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        LoadAsync(db.TaskComments.Where(c => c.TaskId == taskId), cancellationToken);

    // Two simple queries (comments with author names, then their mentions), joined in memory.
    private async Task<List<CommentDto>> LoadAsync(IQueryable<TaskComment> query, CancellationToken cancellationToken)
    {
        var comments = await (
                from c in query
                where !c.IsDeleted
                join u in db.Users on c.AuthorId equals u.Id
                orderby c.CreatedAt
                select new { c.Id, c.TaskId, c.AuthorId, AuthorName = u.DisplayName, c.Content, c.CreatedAt, c.EditedAt })
            .ToListAsync(cancellationToken);

        var ids = comments.Select(c => c.Id).ToList();
        var mentions = await (
                from m in db.CommentMentions
                where ids.Contains(m.CommentId)
                join u in db.Users on m.UserId equals u.Id
                select new { m.CommentId, m.UserId, u.DisplayName })
            .ToListAsync(cancellationToken);

        return comments.Select(c => new CommentDto(
                c.Id, c.TaskId, c.AuthorId, c.AuthorName, c.Content, c.CreatedAt, c.EditedAt,
                mentions.Where(m => m.CommentId == c.Id).Select(m => new MentionDto(m.UserId, m.DisplayName)).ToList()))
            .ToList();
    }
}