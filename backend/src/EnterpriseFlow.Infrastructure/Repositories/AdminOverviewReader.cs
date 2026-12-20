using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Organizations;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

// Company world: NO IgnoreQueryFilters here. Every query is filtered to the active organization automatically.
// Counted by SQL Server (Day 12): only small results travel to the API.
public sealed class AdminOverviewReader(AppDbContext db, ITenantContext tenant) : IAdminOverviewReader
{
    public async Task<AdminOverview> GetAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var organizationId = tenant.OrganizationId!.Value;
        var organization = await db.Organizations
            .Where(o => o.Id == organizationId)
            .Select(o => new { o.Name, o.CreatedAt })
            .SingleAsync(ct);

        var active = db.OrganizationMembers.Where(m => m.Status == MemberStatus.Active);

        // Members by role: "Owner 1, Admin 2, Member 14..."
        var byRole = await (
                from m in active
                join r in db.Roles on m.RoleId equals r.Id
                group m by r.Name into g
                orderby g.Count() descending
                select new RoleCount(g.Key, g.Count()))
            .ToListAsync(ct);

        // Invitations: pending = not accepted and not expired (the same rule as Invitation.IsUsable).
        var pending = db.Invitations.Where(i => i.AcceptedAt == null && i.ExpiresAt > now);
        var nextInvitations = await (
                from i in pending
                join r in db.Roles on i.RoleId equals r.Id
                orderby i.ExpiresAt
                select new PendingInvitation(i.Email, r.Name, i.CreatedAt, i.ExpiresAt))
            .Take(10)
            .ToListAsync(ct);

        // People without a manager cannot submit leave requests (Days 9-10): show their names, so the admin can act.
        var withoutManager = active.Where(m => m.ManagerUserId == null);
        var peopleWithoutManager = await (
                from m in withoutManager
                join u in db.Users on m.UserId equals u.Id
                orderby u.DisplayName
                select u.DisplayName)
            .Take(10)
            .ToListAsync(ct);

        var recentActions = await (
                from a in db.AuditLogs
                join u in db.Users on a.UserId equals (Guid?)u.Id into users
                from u in users.DefaultIfEmpty()
                orderby a.CreatedAt descending
                select new AdminAction(a.CreatedAt, u == null ? null : u.DisplayName, a.Action))
            .Take(10)
            .ToListAsync(ct);

        return new AdminOverview(
            organization.Name,
            organization.CreatedAt,
            await active.CountAsync(ct),
            byRole,
            await pending.CountAsync(ct),
            await db.Invitations.CountAsync(i => i.AcceptedAt == null && i.ExpiresAt <= now, ct),
            nextInvitations,
            await db.Departments.CountAsync(ct),
            await active.CountAsync(m => m.DepartmentId == null, ct),
            await withoutManager.CountAsync(ct),
            peopleWithoutManager,
            await db.TaskAttachments.CountAsync(ct),
            await db.TaskAttachments.SumAsync(a => (long?)a.SizeBytes, ct) ?? 0,
            recentActions,
            now);
    }
}