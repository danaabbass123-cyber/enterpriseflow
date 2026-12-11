using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Requests;

namespace EnterpriseFlow.Application.Requests;

// Who is whose manager (the first approval step). Changes are audited automatically (OrganizationMember is IAuditable).
public sealed class SetManagerHandler(
    IRequestPeople people,
    IMembershipReader memberships,
    ITenantContext tenant,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<MemberManagerDto>> HandleAsync(Guid memberId, SetManagerRequest input, CancellationToken ct)
    {
        var member = await people.GetMemberAsync(memberId, ct);
        if (member is null)
            return Result<MemberManagerDto>.Failure(new Error("member_not_found", "Member not found.", ErrorType.NotFound));

        if (input.ManagerUserId is { } managerId)
        {
            if (managerId == member.UserId)
                return Result<MemberManagerDto>.Failure(RequestRules.Invalid("managerUserId", "A person cannot be their own manager."));

            var manager = await memberships.GetActiveMembershipAsync(managerId, tenant.OrganizationId!.Value, ct);
            if (manager is null)
                return Result<MemberManagerDto>.Failure(RequestRules.Invalid("managerUserId", "The manager must be a member of this organization."));
            if (!manager.Permissions.Contains(Permissions.RequestsApprove))
                return Result<MemberManagerDto>.Failure(RequestRules.Invalid("managerUserId", "The manager must be able to approve requests."));
        }

        member.SetManager(input.ManagerUserId);
        await unitOfWork.SaveChangesAsync(ct);
        return Result<MemberManagerDto>.Success(new MemberManagerDto(member.Id, member.UserId, member.ManagerUserId));
    }
}

// US-27: publishing creates version N+1. Requests already in progress keep the version they started with.
public sealed class PublishWorkflowHandler(
    IWorkflowRepository workflows,
    ILeaveRequestReader reader,
    IMembershipReader memberships,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<WorkflowDto>> HandleAsync(PublishWorkflowRequest input, CancellationToken ct)
    {
        var organizationId = tenant.OrganizationId!.Value;

        if (input.HrApproverId is { } hrId &&
            (await memberships.GetActiveMembershipAsync(hrId, organizationId, ct))?.Permissions.Contains(Permissions.RequestsApprove) != true)
            return Result<WorkflowDto>.Failure(RequestRules.Invalid("hrApproverId", "The HR approver must be a member who can approve requests."));

        var latest = await workflows.GetLatestAsync(WorkflowDefinition.LeaveKey, ct);
        var next = WorkflowDefinition.Publish(organizationId, WorkflowDefinition.LeaveKey, (latest?.Version ?? 0) + 1,
            input.HrApproverId, currentUser.UserId, DateTime.UtcNow);
        workflows.Add(next);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DuplicateKeyException)
        {
            return Result<WorkflowDto>.Failure(new Error("concurrency_conflict",
                "Someone published a new version at the same time. Reload and try again.", ErrorType.Conflict));
        }

        return Result<WorkflowDto>.Success(await reader.GetCurrentWorkflowAsync(ct));
    }
}