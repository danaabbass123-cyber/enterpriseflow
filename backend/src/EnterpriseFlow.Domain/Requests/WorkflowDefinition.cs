using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Requests;

// One VERSION of an organization's leave workflow. Versions are never changed:
// "publishing" a change creates version N+1, and requests already in progress keep the version they started with.
// Step 1 is always the employee's manager; step 2 (HR) is configurable.
public class WorkflowDefinition : ITenantOwned, IAuditable
{
    public const string LeaveKey = "leave-request";

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Key { get; private set; } = string.Empty;
    public int Version { get; private set; }
    public Guid? HrApproverId { get; private set; } // null = the organization's Owner decides
    public Guid CreatedById { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private WorkflowDefinition() { } // used by EF Core only

    public static WorkflowDefinition Publish(Guid organizationId, string key, int version, Guid? hrApproverId,
        Guid createdById, DateTime now)
    {
        if (version < 1)
            throw new DomainException("Workflow versions start at 1.");

        return new WorkflowDefinition
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            Key = key,
            Version = version,
            HrApproverId = hrApproverId,
            CreatedById = createdById,
            CreatedAt = now
        };
    }
}