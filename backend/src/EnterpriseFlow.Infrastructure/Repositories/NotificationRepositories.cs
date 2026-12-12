using EnterpriseFlow.Application.Notifications;
using EnterpriseFlow.Domain.Notifications;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class NotificationRepository(AppDbContext db) : INotificationRepository
{
    // The tenant filter applies AND it must be MY notification.
    public Task<Notification?> GetMineAsync(Guid id, Guid userId, CancellationToken cancellationToken) =>
        db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.RecipientId == userId, cancellationToken);

    // One UPDATE statement for all of them (no need to load each row).
    public Task MarkAllReadAsync(Guid userId, DateTime now, CancellationToken cancellationToken) =>
        db.Notifications.Where(n => n.RecipientId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), cancellationToken);
}

public sealed class NotificationReader(AppDbContext db) : INotificationReader
{
    public async Task<NotificationList> ListMineAsync(Guid userId, CancellationToken cancellationToken)
    {
        var mine = db.Notifications.Where(n => n.RecipientId == userId);
        var unread = await mine.CountAsync(n => n.ReadAt == null, cancellationToken);

        var items = await (
                from n in mine
                join a in db.Users on n.ActorId equals (Guid?)a.Id into actors
                from a in actors.DefaultIfEmpty()
                orderby n.CreatedAt descending
                select new NotificationDto(n.Id, n.Type.ToString(), n.Subject, n.Link,
                    a != null ? a.DisplayName : null, n.CreatedAt, n.ReadAt))
            .Take(50)
            .ToListAsync(cancellationToken);

        return new NotificationList(unread, items);
    }
}