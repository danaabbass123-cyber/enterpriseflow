using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Audit;

// One line of the organization's audit log (US-32). Append-only.
public class AuditEntry : ITenantOwned
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid? UserId { get; private set; }
    public string Action { get; private set; } = string.Empty;      // e.g. "OrganizationMember.Updated"
    public string EntityType { get; private set; } = string.Empty;  // e.g. "OrganizationMember"
    public Guid EntityId { get; private set; }
    public string Changes { get; private set; } = "{}";             // JSON: what changed (old -> new)
    public DateTime CreatedAt { get; private set; }

    private AuditEntry() { } // used by EF Core only

    public static AuditEntry Create(Guid organizationId, Guid? userId, string action, string entityType,
        Guid entityId, string changes, DateTime now) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            UserId = userId,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Changes = changes,
            CreatedAt = now
        };
}