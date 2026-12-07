using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Users;

namespace EnterpriseFlow.Application.Organizations;

public static class RoleRules
{
    // Roles that can be given through invitations or role changes. Owner is only given when creating an organization.
    public static bool IsAssignable(Guid roleId) =>
        roleId != BuiltInRoles.OwnerId && BuiltInRoles.All.Any(r => r.Id == roleId);
}

public sealed record InviteMemberRequest(string Email, Guid RoleId);
public sealed record InvitationCreated(Guid InvitationId, string Email, DateTime ExpiresAt, string Token);

public sealed class InviteMemberHandler(
    IInvitationRepository invitations,
    IMemberRepository members,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IOneTimeTokenService tokens,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<InvitationCreated>> HandleAsync(InviteMemberRequest request, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
            errors["email"] = ["Enter a valid email address."];
        if (!RoleRules.IsAssignable(request.RoleId))
            errors["roleId"] = ["Choose Admin, Project manager, Member or Approver."];
        if (errors.Count > 0)
            return Result<InvitationCreated>.Failure(new Error(
                "validation_failed", "One or more fields are invalid.", ErrorType.Validation, errors));

        var email = User.NormalizeEmail(request.Email);
        if (await members.IsActiveMemberByEmailAsync(email, cancellationToken))
            return Result<InvitationCreated>.Failure(new Error(
                "already_member", "This person is already a member of the organization.", ErrorType.Conflict));

        var token = tokens.Create();
        var invitation = Invitation.Create(
            tenant.OrganizationId!.Value, email, request.RoleId, token.Hash, currentUser.UserId, DateTime.UtcNow);

        invitations.Add(invitation);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<InvitationCreated>.Success(
            new InvitationCreated(invitation.Id, invitation.Email, invitation.ExpiresAt, token.Token));
    }
}

public sealed record AcceptInvitationResult(Guid OrganizationId);

public sealed class AcceptInvitationHandler(
    IInvitationRepository invitations,
    IMemberRepository members,
    IOrganizationRepository organizations,
    IUserRepository users,
    ICurrentUser currentUser,
    IOneTimeTokenService tokens,
    IUnitOfWork unitOfWork)
{
    private static readonly Error InvalidInvitation =
        new("invitation_invalid", "This invitation is invalid or has expired.", ErrorType.NotFound);

    public async Task<Result<AcceptInvitationResult>> HandleAsync(string token, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var invitation = await invitations.GetByTokenHashAsync(tokens.Hash(token ?? string.Empty), cancellationToken);
        if (invitation is null || !invitation.IsUsable(now))
            return Result<AcceptInvitationResult>.Failure(InvalidInvitation);

        var user = await users.GetByIdAsync(currentUser.UserId, cancellationToken);
        if (user is null || user.Email != invitation.Email)
            return Result<AcceptInvitationResult>.Failure(new Error(
                "invitation_wrong_user", "This invitation was sent to a different email address.", ErrorType.Forbidden));

        var existing = await members.FindAnyAsync(invitation.OrganizationId, user.Id, cancellationToken);
        if (existing is { IsActive: true })
            return Result<AcceptInvitationResult>.Failure(new Error(
                "already_member", "You are already a member of this organization.", ErrorType.Conflict));

        if (existing is null)
            organizations.AddMember(OrganizationMember.Create(invitation.OrganizationId, user.Id, invitation.RoleId, now));
        else
            existing.Rejoin(invitation.RoleId, now);

        invitation.Accept(now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<AcceptInvitationResult>.Success(new AcceptInvitationResult(invitation.OrganizationId));
    }
}








