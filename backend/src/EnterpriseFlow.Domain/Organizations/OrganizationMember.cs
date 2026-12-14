using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Organizations;

public enum MemberStatus
{
    Active,
    Removed
}

public class OrganizationMember : ITenantOwned, IAuditable
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid RoleId { get; private set; }
    public Guid? ManagerUserId { get; private set; }
     public Guid? DepartmentId { get; private set; }
    public MemberStatus Status { get; private set; }
    public DateTime JoinedAt { get; private set; }

    private OrganizationMember() { } // used by EF Core only

    public static OrganizationMember Create(Guid organizationId, Guid userId, Guid roleId, DateTime now) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            UserId = userId,
            RoleId = roleId,
            Status = MemberStatus.Active,
            JoinedAt = now
        };

    public bool IsActive => Status == MemberStatus.Active;

    public void ChangeRole(Guid roleId) => RoleId = roleId;

    public void SetManager(Guid? managerUserId) => ManagerUserId = managerUserId;

    public void AssignDepartment(Guid? departmentId) => DepartmentId = departmentId;
    public void Remove() => Status = MemberStatus.Removed;

    // A removed member who is invited again gets the same row back (the unique index allows one row per user per org).
    public void Rejoin(Guid roleId, DateTime now)
    {
        Status = MemberStatus.Active;
        RoleId = roleId;
        JoinedAt = now;
    }
}