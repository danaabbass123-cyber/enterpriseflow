using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Application.Abstractions;

// Who is calling (from the JWT "sub" claim).
public interface ICurrentUser
{
    Guid UserId { get; }
        Guid? UserIdOrNull { get; } // null when nobody is signed in (for example during registration)
}

// Which organization this request works in, and what the caller may do there.
// Filled by the API only AFTER the membership was verified.
public interface ITenantContext
{
    Guid? OrganizationId { get; }
    IReadOnlyCollection<string> Permissions { get; }
    bool HasPermission(string permission);
}

public sealed record MembershipInfo(Guid OrganizationId, Guid RoleId, IReadOnlyList<string> Permissions);
public sealed record MyOrganization(Guid Id, string Name, string Slug, string Role);

public interface IMembershipReader
{
    Task<MembershipInfo?> GetActiveMembershipAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken);
    Task<List<MyOrganization>> GetOrganizationsForUserAsync(Guid userId, CancellationToken cancellationToken);
}

public interface IOrganizationRepository
{
    Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken);
    void Add(Organization organization);
    void AddMember(OrganizationMember member);
}