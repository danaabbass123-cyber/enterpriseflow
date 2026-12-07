using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Application.Abstractions;

public sealed record OneTimeToken(string Token, string Hash);

public interface IOneTimeTokenService
{
    OneTimeToken Create();
    string Hash(string token);
}

public sealed record MemberDto(
    Guid MemberId, Guid UserId, string DisplayName, string Email, Guid RoleId, string Role, DateTime JoinedAt);

public interface IMemberRepository
{
    Task<OrganizationMember?> GetByIdAsync(Guid memberId, CancellationToken cancellationToken);
    Task<OrganizationMember?> FindAnyAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken);
    Task<bool> IsActiveMemberByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);
    Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken);
    Task<List<MemberDto>> ListActiveAsync(CancellationToken cancellationToken);
}

public interface IInvitationRepository
{
    Task<Invitation?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken);
    void Add(Invitation invitation);
}