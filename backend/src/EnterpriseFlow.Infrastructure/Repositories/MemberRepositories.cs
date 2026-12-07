using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class MemberRepository(AppDbContext db) : IMemberRepository
{
    public Task<OrganizationMember?> GetByIdAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.OrganizationMembers.SingleOrDefaultAsync(m => m.Id == memberId, cancellationToken);

    // IgnoreQueryFilters: used when accepting an invitation, before the user has an organization context.
    public Task<OrganizationMember?> FindAnyAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken) =>
        db.OrganizationMembers.IgnoreQueryFilters()
            .SingleOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == userId, cancellationToken);

    public Task<bool> IsActiveMemberByEmailAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        (from m in db.OrganizationMembers
         join u in db.Users on m.UserId equals u.Id
         where u.Email == normalizedEmail && m.Status == MemberStatus.Active
         select m.Id).AnyAsync(cancellationToken);

    public Task<int> CountActiveOwnersAsync(CancellationToken cancellationToken) =>
        db.OrganizationMembers.CountAsync(
            m => m.RoleId == BuiltInRoles.OwnerId && m.Status == MemberStatus.Active, cancellationToken);

    // No "where OrganizationId = ..." here: the tenant filter adds it automatically.
    public Task<List<MemberDto>> ListActiveAsync(CancellationToken cancellationToken) =>
        (from m in db.OrganizationMembers
         join u in db.Users on m.UserId equals u.Id
         join r in db.Roles on m.RoleId equals r.Id
         where m.Status == MemberStatus.Active
         orderby u.DisplayName
         select new MemberDto(m.Id, u.Id, u.DisplayName, u.Email, r.Id, r.Name, m.JoinedAt))
        .ToListAsync(cancellationToken);
}

public sealed class InvitationRepository(AppDbContext db) : IInvitationRepository
{
    // IgnoreQueryFilters: the person accepting is not a member yet, so there is no organization context.
    // The secret token is the proof; we look it up by its hash only.
    public Task<Invitation?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.Invitations.IgnoreQueryFilters().SingleOrDefaultAsync(i => i.TokenHash == tokenHash, cancellationToken);

    public void Add(Invitation invitation) => db.Invitations.Add(invitation);
}