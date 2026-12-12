using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Notifications;

public enum NotificationType
{
    TaskAssigned,
    Mentioned,
    RequestAwaitingDecision,
    RequestReturned,
    RequestApproved,
    RequestRejected
}

// One item in someone's notification center (US-28). It belongs to ONE organization and ONE recipient.
public class Notification : ITenantOwned
{
    public const int MaxSubjectLength = 300;

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid RecipientId { get; private set; }
    public NotificationType Type { get; private set; }
    public string Subject { get; private set; } = string.Empty; // e.g. the task title or "Annual leave 4 Jan – 8 Jan 2027"
    public string Link { get; private set; } = string.Empty;    // where clicking takes you, e.g. "/requests/{id}"
    public Guid? ActorId { get; private set; }                  // who caused it
    public DateTime CreatedAt { get; private set; }
    public DateTime? ReadAt { get; private set; }

    private Notification() { } // used by EF Core only

    public static Notification Create(Guid organizationId, Guid recipientId, NotificationType type,
        string subject, string link, Guid? actorId, DateTime now) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            RecipientId = recipientId,
            Type = type,
            Subject = subject.Length > MaxSubjectLength ? subject[..MaxSubjectLength] : subject,
            Link = link,
            ActorId = actorId,
            CreatedAt = now
        };

    public void MarkRead(DateTime now) => ReadAt ??= now;
}

public enum OutboxStatus { Pending, Processed, Failed }

// "Send this email" saved IN THE SAME TRANSACTION as the change that caused it (the transactional outbox).
// Not ITenantOwned on purpose: only the background worker reads it, and the worker has no "active organization".
// It still stores OrganizationId, so we always know which company a message belongs to.
public class OutboxMessage
{
    public const string EmailType = "email";
    public const int MaxAttempts = 10;

    // Backoff: each wait is LONGER than the one before, so a broken server is not flooded.
    private static readonly TimeSpan[] Delays =
        [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10)];

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Type { get; private set; } = string.Empty;
    public string Payload { get; private set; } = string.Empty; // JSON: who, subject, body
    public OutboxStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public DateTime NextAttemptAt { get; private set; }
    public string? LastError { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? ProcessedAt { get; private set; }

    private OutboxMessage() { } // used by EF Core only

    public static OutboxMessage Create(Guid organizationId, string type, string payload, DateTime now) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            Type = type,
            Payload = payload,
            Status = OutboxStatus.Pending,
            NextAttemptAt = now,
            CreatedAt = now
        };

    public void MarkProcessed(DateTime now)
    {
        Status = OutboxStatus.Processed;
        ProcessedAt = now;
        LastError = null;
    }

    public void RecordFailure(string error, DateTime now)
    {
        Attempts++;
        LastError = error.Length > 2000 ? error[..2000] : error;
        if (Attempts >= MaxAttempts)
        {
            Status = OutboxStatus.Failed; // give up: an admin must look at it
            return;
        }
        NextAttemptAt = now + DelayAfter(Attempts);
    }

    // 1st failure -> 10 s, 2nd -> 30 s, 3rd -> 2 min, 4th -> 10 min, then every hour.
    public static TimeSpan DelayAfter(int attempts) =>
        attempts <= Delays.Length ? Delays[attempts - 1] : TimeSpan.FromHours(1);
}