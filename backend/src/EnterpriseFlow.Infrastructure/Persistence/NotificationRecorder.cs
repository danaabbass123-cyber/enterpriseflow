using System.Globalization;
using System.Text.Json;
using EnterpriseFlow.Application.Notifications;
using EnterpriseFlow.Domain.Notifications;
using EnterpriseFlow.Domain.Requests;
using EnterpriseFlow.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EnterpriseFlow.Infrastructure.Persistence;

// Like ChangeRecorder (Day 8): looks at what is about to be saved and creates notifications and email outbox rows,
// saved in the SAME transaction. Nobody has to remember to "send a notification" in a handler.
internal static class NotificationRecorder
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<List<object>> CreateRecordsAsync(AppDbContext db, Guid? actorId, DateTime now, CancellationToken ct)
    {
        var records = new List<object>();
        var entries = db.ChangeTracker.Entries().ToList();

        foreach (var entry in entries)
        {
            switch (entry.Entity)
            {
                case TaskItem task when WasAssignedToSomeoneElse(entry, task, actorId):
                    records.Add(Notification.Create(task.OrganizationId, task.AssigneeId!.Value, NotificationType.TaskAssigned,
                        task.Title, $"/projects/{task.ProjectId}/board", actorId, now));
                    break;

                case CommentMention mention when entry.State == EntityState.Added && mention.UserId != actorId:
                    if (await ForMentionAsync(db, entries, mention, actorId, now, ct) is { } mentioned)
                        records.Add(mentioned);
                    break;

                case LeaveRequest request:
                    records.AddRange(await ForRequestAsync(db, entries, entry, request, actorId, now, ct));
                    break;
            }
        }

        return records;
    }

    // A new task with an assignee, or the assignee changed. Never notify people about their own actions.
    private static bool WasAssignedToSomeoneElse(EntityEntry entry, TaskItem task, Guid? actorId)
    {
        if (task.AssigneeId is not { } assignee || assignee == actorId) return false;
        if (entry.State == EntityState.Added) return true;

        var property = entry.Property(nameof(TaskItem.AssigneeId));
        return entry.State == EntityState.Modified && property.IsModified && !Equals(property.OriginalValue, property.CurrentValue);
    }

    private static async Task<Notification?> ForMentionAsync(AppDbContext db, List<EntityEntry> entries, CommentMention mention,
        Guid? actorId, DateTime now, CancellationToken ct)
    {
        var taskId = entries.Select(e => e.Entity).OfType<TaskComment>().FirstOrDefault(c => c.Id == mention.CommentId)?.TaskId;
        if (taskId is null) return null;

        var task = await db.Tasks.Where(t => t.Id == taskId).Select(t => new { t.ProjectId, t.Title }).FirstOrDefaultAsync(ct);
        return task is null
            ? null
            : Notification.Create(mention.OrganizationId, mention.UserId, NotificationType.Mentioned,
                task.Title, $"/projects/{task.ProjectId}/board", actorId, now);
    }

    private static async Task<List<object>> ForRequestAsync(AppDbContext db, List<EntityEntry> entries, EntityEntry entry,
        LeaveRequest request, Guid? actorId, DateTime now, CancellationToken ct)
    {
        var records = new List<object>();
        if (entry.State is not (EntityState.Added or EntityState.Modified)) return records;

        var state = entry.Property(nameof(LeaveRequest.State));
        var approver = entry.Property(nameof(LeaveRequest.CurrentApproverId));
        var stateChanged = entry.State == EntityState.Added || state.IsModified && !Equals(state.OriginalValue, state.CurrentValue);
        var approverChanged = entry.State == EntityState.Added
            ? request.CurrentApproverId is not null
            : approver.IsModified && !Equals(approver.OriginalValue, approver.CurrentValue);
        if (!stateChanged && !approverChanged) return records;

        var subject = $"{request.Type} leave {request.StartDate.ToString("d MMM", CultureInfo.InvariantCulture)} – " +
                      $"{request.EndDate.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}";
        var link = $"/requests/{request.Id}";

        // 1. Someone new must decide (submit, manager approval, delegation).
        if (approverChanged && request.CurrentApproverId is { } nextApprover && nextApprover != actorId)
            records.Add(Notification.Create(request.OrganizationId, nextApprover, NotificationType.RequestAwaitingDecision,
                subject, link, actorId, now));

        // 2. The employee hears about the outcome.
        NotificationType? outcome = request.State switch
        {
            RequestState.Returned => NotificationType.RequestReturned,
            RequestState.Approved => NotificationType.RequestApproved,
            RequestState.Rejected => NotificationType.RequestRejected,
            _ => null
        };
        if (stateChanged && outcome is { } type && request.SubmitterId != actorId)
        {
            records.Add(Notification.Create(request.OrganizationId, request.SubmitterId, type, subject, link, actorId, now));

            // 3. The FINAL decision also goes by email (US-29), through the outbox.
            if (type is NotificationType.RequestApproved or NotificationType.RequestRejected)
                records.Add(await DecisionEmailAsync(db, entries, request, type, subject, now, ct));
        }

        return records;
    }

    private static async Task<OutboxMessage> DecisionEmailAsync(AppDbContext db, List<EntityEntry> entries, LeaveRequest request,
        NotificationType type, string subject, DateTime now, CancellationToken ct)
    {
        var employee = await db.Users.Where(u => u.Id == request.SubmitterId)
            .Select(u => new { u.Email, u.DisplayName }).FirstAsync(ct);

        // The reason of the decision made in THIS save (the ApprovalAction being added right now).
        var reason = entries.Select(e => e.Entity).OfType<ApprovalAction>()
            .LastOrDefault(a => a.RequestId == request.Id)?.Reason;

        var decided = type == NotificationType.RequestApproved ? "approved" : "rejected";
        var body = $"Hello {employee.DisplayName},\n\nYour request ({subject}) was {decided}."
                   + (reason is null ? string.Empty : $"\nReason: {reason}")
                   + "\n\nOpen EnterpriseFlow to see the full timeline.";

        var email = new EmailMessage(employee.Email, $"Your leave request was {decided}", body);
        return OutboxMessage.Create(request.OrganizationId, OutboxMessage.EmailType, JsonSerializer.Serialize(email, Json), now);
    }
}