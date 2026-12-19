using System.Linq.Expressions;
using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Domain.Tasks;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class AttachmentRepository(AppDbContext db) : IAttachmentRepository
{
    public Task<TaskAttachment?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.TaskAttachments.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public void Add(TaskAttachment attachment) => db.TaskAttachments.Add(attachment);

    public void Remove(TaskAttachment attachment) => db.TaskAttachments.Remove(attachment);
}

public sealed class AttachmentReader(AppDbContext db) : IAttachmentReader
{
    public Task<AttachmentDto?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Rows(a => a.Id == id).SingleOrDefaultAsync(cancellationToken);

    public Task<List<AttachmentDto>> ListForTaskAsync(Guid taskId, CancellationToken cancellationToken) =>
        Rows(a => a.TaskId == taskId).ToListAsync(cancellationToken);

    // Filter FIRST (on the table), then join the uploader's name and shape the DTO.
    // (Not named "where": inside a LINQ query, "where" is a keyword.)
    private IQueryable<AttachmentDto> Rows(Expression<Func<TaskAttachment, bool>> filter) =>
        from a in db.TaskAttachments.Where(filter)
        join u in db.Users on a.UploadedById equals u.Id into users
        from u in users.DefaultIfEmpty()
        orderby a.CreatedAt descending
        select new AttachmentDto(a.Id, a.TaskId, a.FileName, a.ContentType, a.SizeBytes,
            a.UploadedById, u == null ? null : u.DisplayName, a.CreatedAt);
}