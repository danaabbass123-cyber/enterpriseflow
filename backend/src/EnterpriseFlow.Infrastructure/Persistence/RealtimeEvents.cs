using EnterpriseFlow.Application.Notifications;
using EnterpriseFlow.Domain.Notifications;
using EnterpriseFlow.Domain.Requests;
using EnterpriseFlow.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EnterpriseFlow.Infrastructure.Persistence;

// Decides WHO must hear about this save. Runs BEFORE saving (afterwards every entry is "Unchanged").
internal static class RealtimeEvents
{
    public static List<RealtimeEvent> Collect(ChangeTracker changeTracker, IEnumerable<object> records)
    {
        var events = new HashSet<RealtimeEvent>(); // the same event twice = sent once

        foreach (var entry in changeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;

            switch (entry.Entity)
            {
                // Tasks and comments are visible to the whole organization: tell everyone in it.
                case TaskItem task:
                    events.Add(new RealtimeEvent(task.OrganizationId, null, "task", task.Id, task.ProjectId));
                    break;
                case TaskComment comment:
                    events.Add(new RealtimeEvent(comment.OrganizationId, null, "comment", comment.TaskId, null));
                    break;

                // Leave requests are private: tell only the people involved.
                case LeaveRequest request:
                    foreach (var userId in PeopleInvolved(entry, request))
                        events.Add(new RealtimeEvent(request.OrganizationId, userId, "request", request.Id, null));
                    break;
            }
        }

        // New notifications: one "your bell changed" per person.
        foreach (var notification in records.OfType<Notification>())
            events.Add(new RealtimeEvent(notification.OrganizationId, notification.RecipientId, "notification", Guid.Empty, null));

        return [.. events];
    }

    private static IEnumerable<Guid> PeopleInvolved(EntityEntry entry, LeaveRequest request)
    {
        yield return request.SubmitterId;
        if (request.CurrentApproverId is { } current)
            yield return current;
        // The previous approver too (after a decision or a delegation, it left their inbox).
        if (entry.State == EntityState.Modified &&
            entry.Property(nameof(LeaveRequest.CurrentApproverId)).OriginalValue is Guid previous)
            yield return previous;
    }
}