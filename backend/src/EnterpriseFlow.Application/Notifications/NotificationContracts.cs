using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Domain.Notifications;

namespace EnterpriseFlow.Application.Notifications;

public sealed record NotificationDto(
    Guid Id, string Type, string Subject, string Link, string? ActorName, DateTime CreatedAt, DateTime? ReadAt);

public sealed record NotificationList(int UnreadCount, List<NotificationDto> Items);

// What an email outbox row contains (JSON). Part 2's worker reads it and sends it.
public sealed record EmailMessage(string To, string Subject, string Body);

public interface INotificationReader
{
    Task<NotificationList> ListMineAsync(Guid userId, CancellationToken cancellationToken);
}

public interface INotificationRepository
{
    Task<Notification?> GetMineAsync(Guid id, Guid userId, CancellationToken cancellationToken);
    Task MarkAllReadAsync(Guid userId, DateTime now, CancellationToken cancellationToken);
}

public sealed class NotificationHandlers(INotificationRepository notifications, ICurrentUser currentUser, IUnitOfWork unitOfWork)
{
    // false = not found: not yours, or another organization (404, Concept 1).
    public async Task<bool> MarkReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var notification = await notifications.GetMineAsync(id, currentUser.UserId, cancellationToken);
        if (notification is null) return false;

        notification.MarkRead(DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task MarkAllReadAsync(CancellationToken cancellationToken) =>
        notifications.MarkAllReadAsync(currentUser.UserId, DateTime.UtcNow, cancellationToken);
}