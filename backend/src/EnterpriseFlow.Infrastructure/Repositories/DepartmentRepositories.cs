using EnterpriseFlow.Application.Organizations;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class DepartmentRepository(AppDbContext db) : IDepartmentRepository
{
    public Task<Department?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Departments.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    public Task<List<Department>> ListAsync(CancellationToken cancellationToken) =>
        db.Departments.ToListAsync(cancellationToken);

    // SQL Server compares text case-insensitively by default: "sales" = "Sales".
    public Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        db.Departments.AnyAsync(d => d.Name == name && (exceptId == null || d.Id != exceptId.Value), cancellationToken);

    public Task<bool> HasChildrenAsync(Guid id, CancellationToken cancellationToken) =>
        db.Departments.AnyAsync(d => d.ParentDepartmentId == id, cancellationToken);

    public Task<OrganizationMember?> GetMemberAsync(Guid memberId, CancellationToken cancellationToken) =>
        db.OrganizationMembers.SingleOrDefaultAsync(m => m.Id == memberId && m.Status == MemberStatus.Active, cancellationToken);

    public void Add(Department department) => db.Departments.Add(department);

    public void Remove(Department department) => db.Departments.Remove(department);
}

public sealed class DepartmentReader(AppDbContext db) : IDepartmentReader
{
    // Each department with how many ACTIVE members it has, counted by SQL Server (today's lesson).
    public Task<List<DepartmentDto>> ListAsync(CancellationToken cancellationToken) =>
        db.Departments
            .OrderBy(d => d.Name)
            .Select(d => new DepartmentDto(d.Id, d.Name, d.ParentDepartmentId,
                db.OrganizationMembers.Count(m => m.DepartmentId == d.Id && m.Status == MemberStatus.Active)))
            .ToListAsync(cancellationToken);

    public Task<List<MemberDepartmentDto>> ListAssignmentsAsync(CancellationToken cancellationToken) =>
        db.OrganizationMembers
            .Where(m => m.Status == MemberStatus.Active)
            .Select(m => new MemberDepartmentDto(m.Id, m.UserId, m.DepartmentId))
            .ToListAsync(cancellationToken);
}