namespace EnterpriseFlow.Domain.Organizations;

public class Role
{
    public Guid Id { get; private set; }
    public Guid? OrganizationId { get; private set; } // null = built-in role for every organization
    public string Name { get; private set; } = string.Empty;
    public bool IsBuiltIn { get; private set; }

    private Role() { }
}

public class RolePermission
{
    public Guid RoleId { get; private set; }
    public string PermissionCode { get; private set; } = string.Empty;

    private RolePermission() { }
}