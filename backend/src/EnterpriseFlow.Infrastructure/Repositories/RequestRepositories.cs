using EnterpriseFlow.Application.Requests;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Requests;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class LeaveRequestRepository(AppDbContext db) : ILeaveRequestRepository
{
    private static readonly RequestState[] Blocking =
        [RequestState.ManagerReview, RequestState.HrReview, RequestState.Returned, RequestState.Approved];

    public Task<LeaveRequest?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.LeaveRequests.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Guid?> FindIdByIdempotencyKeyAsync(Guid submitterId, string key, CancellationToken cancellationToken) =>
        db.LeaveRequests.Where(r => r.SubmitterId == submitterId && r.IdempotencyKey == key)
            .Select(r => (Guid?)r.Id).SingleOrDefaultAsync(cancellationToken);

    // Two date ranges overlap when each one starts before the other ends.
    public Task<bool> HasOverlapAsync(Guid submitterId, DateOnly start, DateOnly end, Guid excludeRequestId, CancellationToken cancellationToken) =>
        db.LeaveRequests.AnyAsync(r =>
            r.SubmitterId == submitterId && r.Id != excludeRequestId &&
            Blocking.Contains(r.State) && r.StartDate <= end && r.EndDate >= start, cancellationToken);

    public void Add(LeaveRequest request) => db.LeaveRequests.Add(request);

    public void SetExpectedVersion(LeaveRequest request, byte[] rowVersion) =>
        db.Entry(request).Property(r => r.RowVersion).OriginalValue = rowVersion;
}

public sealed class WorkflowRepository(AppDbContext db) : IWorkflowRepository
{
    public Task<WorkflowDefinition?> GetLatestAsync(string key, CancellationToken cancellationToken) =>
        db.WorkflowDefinitions.Where(w => w.Key == key).OrderByDescending(w => w.Version).FirstOrDefaultAsync(cancellationToken);

    public Task<WorkflowDefinition?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.WorkflowDefinitions.SingleOrDefaultAsync(w => w.Id == id, cancellationToken);

    public void Add(WorkflowDefinition definition) => db.WorkflowDefinitions.Add(definition);
}

public sealed class RequestPeople(AppDbContext db) : IRequestPeople
{
    public Task<Guid?> GetManagerIdAsync(Guid userId, CancellationToken cancellationToken) =>
        db.OrganizationMembers.Where(m => m.UserId == userId && m.Status == MemberStatus.Active)
            .Select(m => m.ManagerUserId).SingleOrDefaultAsync(cancellationToken);

    public Task<Guid?> GetOwnerIdAsync(CancellationToken cancellationToken) =>
        db.OrganizationMembers.Where(m => m.RoleId == BuiltInRoles.OwnerId && m.Status == MemberStatus.Active)
            .OrderBy(m => m.JoinedAt).Select(m => (Guid?)m.UserId).FirstOrDefaultAsync(cancellationToken);

    public Task<OrganizationMember?> GetMemberAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.OrganizationMembers.SingleOrDefaultAsync(m => m.Id == memberId && m.Status == MemberStatus.Active, cancellationToken);

    public Task<List<MemberManagerDto>> ListManagersAsync(CancellationToken cancellationToken) =>
        db.OrganizationMembers.Where(m => m.Status == MemberStatus.Active)
            .Select(m => new MemberManagerDto(m.Id, m.UserId, m.ManagerUserId)).ToListAsync(cancellationToken);
}

public sealed class LeaveRequestReader(AppDbContext db) : ILeaveRequestReader
{
    public async Task<LeaveRequestDto?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await (
                from r in db.LeaveRequests.AsNoTracking()
                where r.Id == id
                join s in db.Users on r.SubmitterId equals s.Id
                join a in db.Users on r.CurrentApproverId equals (Guid?)a.Id into approvers
                from a in approvers.DefaultIfEmpty()
                join w in db.WorkflowDefinitions on r.WorkflowDefinitionId equals (Guid?)w.Id into versions
                from w in versions.DefaultIfEmpty()
                select new
                {
                    Request = r,
                    SubmitterName = s.DisplayName,
                    ApproverName = a != null ? a.DisplayName : null,
                    WorkflowVersion = w != null ? (int?)w.Version : null
                })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null) return null;

        // The timeline (US-26): every move, oldest first, with the person's name.
        var timeline = await (
                from x in db.ApprovalActions
                where x.RequestId == id
                join u in db.Users on x.ActorId equals u.Id
                orderby x.CreatedAt
                select new ApprovalActionDto(x.Id, x.Action.ToString(), x.FromState.ToString(), x.ToState.ToString(),
                    x.Reason, x.ActorId, u.DisplayName, x.CreatedAt))
            .ToListAsync(cancellationToken);

                var request = row.Request;
        return new LeaveRequestDto(request.Id, request.Type.ToString(), request.StartDate, request.EndDate, request.Reason,
            request.State.ToString(), request.SubmitterId, row.SubmitterName, request.CurrentApproverId, row.ApproverName,
            row.WorkflowVersion, request.CreatedAt, request.SubmittedAt, request.ClosedAt,
            Convert.ToBase64String(request.RowVersion), timeline);
    }
    // Leave requests are personal: only the people involved (or admins with audit.view) may open one.
    // Everyone else gets 404, so they do not even learn that the request exists.
    public async Task<LeaveRequestDto?> GetVisibleAsync(Guid id, Guid userId, bool canSeeAll, CancellationToken cancellationToken)
    {
        var allowed = canSeeAll
            || await db.LeaveRequests.AnyAsync(r => r.Id == id && (r.SubmitterId == userId || r.CurrentApproverId == userId), cancellationToken)
            || await db.ApprovalActions.AnyAsync(a => a.RequestId == id && a.ActorId == userId, cancellationToken);
        return allowed ? await GetAsync(id, cancellationToken) : null;
    }

    public async Task<List<LeaveRequestSummary>> ListMineAsync(Guid userId, CancellationToken cancellationToken) =>
        (await Summaries(db.LeaveRequests.Where(r => r.SubmitterId == userId)).ToListAsync(cancellationToken))
            .OrderByDescending(s => s.CreatedAt).ToList();

    // The approval inbox: requests waiting for MY decision, oldest first (fair: first come, first served).
    public async Task<List<LeaveRequestSummary>> ListInboxAsync(Guid userId, CancellationToken cancellationToken) =>
        (await Summaries(db.LeaveRequests.Where(r => r.CurrentApproverId == userId &&
                (r.State == RequestState.ManagerReview || r.State == RequestState.HrReview)))
            .ToListAsync(cancellationToken))
            .OrderBy(s => s.SubmittedAt).ToList();

    public async Task<WorkflowDto> GetCurrentWorkflowAsync(CancellationToken cancellationToken) =>
        await (
                from w in db.WorkflowDefinitions
                where w.Key == WorkflowDefinition.LeaveKey
                join u in db.Users on w.HrApproverId equals (Guid?)u.Id into hr
                from u in hr.DefaultIfEmpty()
                orderby w.Version descending
                select new WorkflowDto(w.Id, w.Version, w.HrApproverId, u != null ? u.DisplayName : null, w.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken)
        ?? new WorkflowDto(null, 0, null, null, null); // nothing published yet: version 0, HR = the Owner

    private IQueryable<LeaveRequestSummary> Summaries(IQueryable<LeaveRequest> source) =>
        from r in source
        join s in db.Users on r.SubmitterId equals s.Id
        join a in db.Users on r.CurrentApproverId equals (Guid?)a.Id into approvers
        from a in approvers.DefaultIfEmpty()
        select new LeaveRequestSummary(r.Id, r.Type.ToString(), r.StartDate, r.EndDate, r.State.ToString(),
            r.SubmitterId, s.DisplayName, a != null ? a.DisplayName : null, r.CreatedAt, r.SubmittedAt);
}
