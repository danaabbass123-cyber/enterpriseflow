namespace EnterpriseFlow.Application.Organizations;

// One company's admin summary. Company world: the tenant filter applies to every number in it.
public sealed record AdminOverview(
    string OrganizationName,
    DateTime OrganizationCreatedAt,
    int ActiveMembers,
    List<RoleCount> MembersByRole,
    int PendingInvitations,
    int ExpiredInvitations,
    List<PendingInvitation> NextInvitations,
    int Departments,
    int MembersWithoutDepartment,
    int MembersWithoutManager,
    List<string> PeopleWithoutManager,
    int Attachments,
    long AttachmentBytes,
    List<AdminAction> RecentAdminActions,
    DateTime GeneratedAt);

public sealed record RoleCount(string Role, int Count);
public sealed record PendingInvitation(string Email, string Role, DateTime CreatedAt, DateTime ExpiresAt);
public sealed record AdminAction(DateTime At, string? UserName, string Action);

public interface IAdminOverviewReader
{
    Task<AdminOverview> GetAsync(CancellationToken cancellationToken);
}