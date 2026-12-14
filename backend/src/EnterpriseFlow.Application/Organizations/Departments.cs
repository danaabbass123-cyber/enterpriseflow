using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Application.Organizations;

public sealed record DepartmentDto(Guid Id, string Name, Guid? ParentDepartmentId, int MemberCount);
public sealed record MemberDepartmentDto(Guid MemberId, Guid UserId, Guid? DepartmentId);
public sealed record SaveDepartmentRequest(string Name, Guid? ParentDepartmentId);
public sealed record AssignDepartmentRequest(Guid? DepartmentId);

public interface IDepartmentRepository
{
    Task<Department?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<List<Department>> ListAsync(CancellationToken cancellationToken);
    Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken cancellationToken);
    Task<bool> HasChildrenAsync(Guid id, CancellationToken cancellationToken);
    Task<OrganizationMember?> GetMemberAsync(Guid memberId, CancellationToken cancellationToken);
    void Add(Department department);
    void Remove(Department department);
}

public interface IDepartmentReader
{
    Task<List<DepartmentDto>> ListAsync(CancellationToken cancellationToken);
    Task<List<MemberDepartmentDto>> ListAssignmentsAsync(CancellationToken cancellationToken);
}

public sealed class DepartmentHandlers(
    IDepartmentRepository departments,
    IDepartmentReader reader,
    ITenantContext tenant,
    IUnitOfWork unitOfWork)
{
    private static readonly Error NotFound = new("department_not_found", "Department not found.", ErrorType.NotFound);

    private static Error Invalid(string field, string message) =>
        new("validation_failed", "One or more fields are invalid.", ErrorType.Validation,
            new Dictionary<string, string[]> { [field] = [message] });

    public async Task<Result<DepartmentDto>> CreateAsync(SaveDepartmentRequest input, CancellationToken ct)
    {
        if (await ValidateAsync(null, input, ct) is { } error)
            return Result<DepartmentDto>.Failure(error);

        var department = Department.Create(tenant.OrganizationId!.Value, input.Name, input.ParentDepartmentId, DateTime.UtcNow);
        departments.Add(department);
        return await SaveAsync(department.Id, ct);
    }

    public async Task<Result<DepartmentDto>> UpdateAsync(Guid id, SaveDepartmentRequest input, CancellationToken ct)
    {
        var department = await departments.GetAsync(id, ct); // the tenant filter applies: another org's = not found
        if (department is null)
            return Result<DepartmentDto>.Failure(NotFound);
        if (await ValidateAsync(id, input, ct) is { } error)
            return Result<DepartmentDto>.Failure(error);

        department.Rename(input.Name);
        department.MoveTo(input.ParentDepartmentId);
        return await SaveAsync(id, ct);
    }

    // null = deleted; otherwise the reason it was refused.
    public async Task<Error?> DeleteAsync(Guid id, CancellationToken ct)
    {
        var department = await departments.GetAsync(id, ct);
        if (department is null)
            return NotFound;
        if (await departments.HasChildrenAsync(id, ct))
            return new Error("department_has_children", "Move or delete its sub-departments first.", ErrorType.Conflict);

        departments.Remove(department);
        await unitOfWork.SaveChangesAsync(ct); // its members stay, with "no department" (ON DELETE SET NULL)
        return null;
    }

    public async Task<Result<MemberDepartmentDto>> AssignAsync(Guid memberId, AssignDepartmentRequest input, CancellationToken ct)
    {
        var member = await departments.GetMemberAsync(memberId, ct);
        if (member is null)
            return Result<MemberDepartmentDto>.Failure(new Error("member_not_found", "Member not found.", ErrorType.NotFound));

        // Every ID in a request is client input: the department must belong to THIS organization.
        if (input.DepartmentId is { } departmentId && await departments.GetAsync(departmentId, ct) is null)
            return Result<MemberDepartmentDto>.Failure(Invalid("departmentId", "Choose a department of this organization."));

        member.AssignDepartment(input.DepartmentId);
        await unitOfWork.SaveChangesAsync(ct);
        return Result<MemberDepartmentDto>.Success(new MemberDepartmentDto(member.Id, member.UserId, member.DepartmentId));
    }

    private async Task<Error?> ValidateAsync(Guid? id, SaveDepartmentRequest input, CancellationToken ct)
    {
        var name = input.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > Department.MaxNameLength)
            return Invalid("name", $"A name is required (max {Department.MaxNameLength} characters).");
        if (await departments.NameExistsAsync(name, id, ct))
            return Invalid("name", "Another department in this organization already has this name.");

        if (input.ParentDepartmentId is { } parentId)
        {
            var all = await departments.ListAsync(ct);
            if (all.All(d => d.Id != parentId))
                return Invalid("parentDepartmentId", "Choose a parent department of this organization.");

            // No loops: walk UP from the chosen parent. If we meet this department, it would end up inside itself.
            for (Guid? current = parentId; current is { } step; current = all.FirstOrDefault(d => d.Id == step)?.ParentDepartmentId)
            {
                if (step == id)
                    return Invalid("parentDepartmentId", "A department cannot be inside itself or one of its sub-departments.");
            }
        }
        return null;
    }

    private async Task<Result<DepartmentDto>> SaveAsync(Guid id, CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DuplicateKeyException)
        {
            // Two people created the same name at the same moment: the unique index refused the second.
            return Result<DepartmentDto>.Failure(Invalid("name", "Another department in this organization already has this name."));
        }
        return Result<DepartmentDto>.Success((await reader.ListAsync(ct)).Single(d => d.Id == id));
    }
}