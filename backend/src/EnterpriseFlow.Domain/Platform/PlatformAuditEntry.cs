namespace EnterpriseFlow.Domain.Platform;

// One platform-level admin action (suspend a company, disable a user...). Append-only.
// NOT tenant-owned on purpose: it belongs to the platform, above all organizations.
public class PlatformAuditEntry
{
    public Guid Id { get; private set; }
    public Guid ActorUserId { get; private set; }
    public string Action { get; private set; } = string.Empty;     // e.g. "Organization.Suspended"
    public string TargetType { get; private set; } = string.Empty; // "Organization" or "User"
    public Guid TargetId { get; private set; }
    public string TargetName { get; private set; } = string.Empty; // the company name or email at that moment
    public string Reason { get; private set; } = string.Empty;     // always required
    public DateTime CreatedAt { get; private set; }

    private PlatformAuditEntry() { } // used by EF Core only

    public static PlatformAuditEntry Create(Guid actorUserId, string action, string targetType, Guid targetId,
        string targetName, string reason, DateTime now) =>
        new()
        {
            Id = Guid.NewGuid(),
            ActorUserId = actorUserId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId,
            TargetName = targetName,
            Reason = reason,
            CreatedAt = now
        };
}