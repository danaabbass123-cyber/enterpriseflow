using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Requests;

namespace EnterpriseFlow.Application.Requests;

// ---------- what the API sends back ----------

public sealed record ApprovalActionDto(
    Guid Id, string Action, string FromState, string ToState, string? Reason,
    Guid ActorId, string ActorName, DateTime CreatedAt);

public sealed record LeaveRequestDto(
    Guid Id, string Type, DateOnly StartDate, DateOnly EndDate, string? Reason, string State,
    Guid SubmitterId, string SubmitterName, Guid? CurrentApproverId, string? CurrentApproverName,
    int? WorkflowVersion, DateTime CreatedAt, DateTime? SubmittedAt, DateTime? ClosedAt,
    string RowVersion, List<ApprovalActionDto> Timeline);

public sealed record LeaveRequestSummary(
    Guid Id, string Type, DateOnly StartDate, DateOnly EndDate, string State,
    Guid SubmitterId, string SubmitterName, string? CurrentApproverName, DateTime CreatedAt, DateTime? SubmittedAt);

public sealed record CreatedLeaveRequest(LeaveRequestDto Request, bool IsReplay);

public sealed record WorkflowDto(Guid? Id, int Version, Guid? HrApproverId, string? HrApproverName, DateTime? PublishedAt);

public sealed record MemberManagerDto(Guid MemberId, Guid UserId, Guid? ManagerUserId);

// ---------- what the client sends ----------

public sealed record CreateLeaveRequest(string Type, DateOnly StartDate, DateOnly EndDate, string? Reason, bool Submit);

public sealed record UpdateLeaveRequest(string RowVersion, string Type, DateOnly StartDate, DateOnly EndDate, string? Reason);

public sealed record VersionRequest(string RowVersion);

public sealed record DecisionRequest(string RowVersion, string? Reason);

public sealed record DelegateRequest(string RowVersion, Guid NewApproverId, string? Reason);

public sealed record SetManagerRequest(Guid? ManagerUserId);

public sealed record PublishWorkflowRequest(Guid? HrApproverId);

// ---------- what the Application needs from Infrastructure ----------

public interface ILeaveRequestRepository
{
    Task<LeaveRequest?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<Guid?> FindIdByIdempotencyKeyAsync(Guid submitterId, string key, CancellationToken cancellationToken);
    Task<bool> HasOverlapAsync(Guid submitterId, DateOnly start, DateOnly end, Guid excludeRequestId, CancellationToken cancellationToken);
    void Add(LeaveRequest request);
    void SetExpectedVersion(LeaveRequest request, byte[] rowVersion);
}

public interface IWorkflowRepository
{
    Task<WorkflowDefinition?> GetLatestAsync(string key, CancellationToken cancellationToken);
    Task<WorkflowDefinition?> GetAsync(Guid id, CancellationToken cancellationToken);
    void Add(WorkflowDefinition definition);
}

// Facts about people in the ACTIVE organization (the tenant filter applies).
public interface IRequestPeople
{
    Task<Guid?> GetManagerIdAsync(Guid userId, CancellationToken cancellationToken);
    Task<Guid?> GetOwnerIdAsync(CancellationToken cancellationToken);
    Task<OrganizationMember?> GetMemberAsync(Guid memberId, CancellationToken cancellationToken);
    Task<List<MemberManagerDto>> ListManagersAsync(CancellationToken cancellationToken);
}

public interface ILeaveRequestReader
{
    Task<LeaveRequestDto?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<LeaveRequestDto?> GetVisibleAsync(Guid id, Guid userId, bool canSeeAll, CancellationToken cancellationToken);
    Task<List<LeaveRequestSummary>> ListMineAsync(Guid userId, CancellationToken cancellationToken);
    Task<List<LeaveRequestSummary>> ListInboxAsync(Guid userId, CancellationToken cancellationToken);
    Task<WorkflowDto> GetCurrentWorkflowAsync(CancellationToken cancellationToken);
}