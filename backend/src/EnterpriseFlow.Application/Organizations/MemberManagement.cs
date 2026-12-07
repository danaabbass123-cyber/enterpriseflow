using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Application.Organizations;

public sealed record ChangeMemberRoleRequest(Guid RoleId);

public sealed class ChangeMemberRoleHandler(IMemberRepository members, IUnitOfWork unitOfWork)
{
    public async Task<Result<bool>> HandleAsync(Guid memberId, ChangeMemberRoleRequest request, CancellationToken cancellationToken)
    {
        if (!RoleRules.IsAssignable(request.RoleId))
            return Result<bool>.Failure(new Error(
                "validation_failed", "One or more fields are invalid.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["roleId"] = ["Choose Admin, Project manager, Member or Approver."] }));

        // The tenant filter applies: a member of ANOTHER organization is simply not found.
        var member = await members.GetByIdAsync(memberId, cancellationToken);
        if (member is null || !member.IsActive)
            return Result<bool>.Failure(MemberErrors.NotFound);

        if (member.RoleId == BuiltInRoles.OwnerId && await members.CountActiveOwnersAsync(cancellationToken) <= 1)
            return Result<bool>.Failure(MemberErrors.LastOwner);

        member.ChangeRole(request.RoleId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }
}

public sealed class RemoveMemberHandler(IMemberRepository members, IUnitOfWork unitOfWork)
{
    public async Task<Result<bool>> HandleAsync(Guid memberId, CancellationToken cancellationToken)
    {
        var member = await members.GetByIdAsync(memberId, cancellationToken);
        if (member is null || !member.IsActive)
            return Result<bool>.Failure(MemberErrors.NotFound);

        if (member.RoleId == BuiltInRoles.OwnerId && await members.CountActiveOwnersAsync(cancellationToken) <= 1)
            return Result<bool>.Failure(MemberErrors.LastOwner);

        member.Remove();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }
}

public static class MemberErrors
{
    public static readonly Error NotFound = new("member_not_found", "Member not found.", ErrorType.NotFound);
    public static readonly Error LastOwner =
        new("last_owner", "An organization must keep at least one Owner.", ErrorType.Conflict);
}