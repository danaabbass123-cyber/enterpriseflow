using EnterpriseFlow.Application.Abstractions;

namespace EnterpriseFlow.Api.Tenancy;

public sealed class TenantContext : ITenantContext
{
    private HashSet<string> _permissions = [];

    public Guid? OrganizationId { get; private set; }
    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    public void Set(MembershipInfo membership)
    {
        OrganizationId = membership.OrganizationId;
        _permissions = [.. membership.Permissions];
    }
}