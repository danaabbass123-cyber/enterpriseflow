using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class MembershipReader(AppDbContext db) : IMembershipReader
{
    // IgnoreQueryFilters: we are DECIDING which organization the user may use,
    // so the tenant filter cannot apply yet. This is the only place we skip it.
    public async Task<MembershipInfo?> GetActiveMembershipAsync(Guid userId, Guid organizationId, CancellationToken cancellationToken)
    {
        var member = await db.OrganizationMembers
            .IgnoreQueryFilters()
            .Where(m => m.UserId == userId && m.OrganizationId == organizationId && m.Status == MemberStatus.Active)
            .Select(m => new { m.RoleId })
            .SingleOrDefaultAsync(cancellationToken);

        if (member is null) return null;

        var permissions = await db.RolePermissions
            .Where(rp => rp.RoleId == member.RoleId)
            .Select(rp => rp.PermissionCode)
            .ToListAsync(cancellationToken);

        return new MembershipInfo(organizationId, member.RoleId, permissions);
    }

    public Task<List<MyOrganization>> GetOrganizationsForUserAsync(Guid userId, CancellationToken cancellationToken) =>
        (from m in db.OrganizationMembers.IgnoreQueryFilters()
         join o in db.Organizations on m.OrganizationId equals o.Id
         join r in db.Roles on m.RoleId equals r.Id
         where m.UserId == userId && m.Status == MemberStatus.Active
         orderby o.Name
         select new MyOrganization(o.Id, o.Name, o.Slug, r.Name))
        .ToListAsync(cancellationToken);
}