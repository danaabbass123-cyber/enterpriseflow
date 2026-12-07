using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class OrganizationRepository(AppDbContext db) : IOrganizationRepository
{
    public Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken) =>
        db.Organizations.AnyAsync(o => o.Slug == slug, cancellationToken);

    public void Add(Organization organization) => db.Organizations.Add(organization);

    public void AddMember(OrganizationMember member) => db.OrganizationMembers.Add(member);
}