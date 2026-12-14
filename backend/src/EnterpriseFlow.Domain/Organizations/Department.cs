using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Organizations;

// A team inside an organization (US-10). Can sit inside a parent department (Engineering -> Frontend).
public class Department : ITenantOwned, IAuditable
{
    public const int MaxNameLength = 100;

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public Guid? ParentDepartmentId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private Department() { } // used by EF Core only

    public static Department Create(Guid organizationId, string name, Guid? parentDepartmentId, DateTime now)
    {
        var department = new Department { Id = Guid.NewGuid(), OrganizationId = organizationId, CreatedAt = now };
        department.Rename(name);
        department.MoveTo(parentDepartmentId);
        return department;
    }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("A department name is required.");
        if (name.Trim().Length > MaxNameLength)
            throw new DomainException($"A department name cannot be longer than {MaxNameLength} characters.");
        Name = name.Trim();
    }

    public void MoveTo(Guid? parentDepartmentId)
    {
        if (parentDepartmentId == Id)
            throw new DomainException("A department cannot be its own parent.");
        ParentDepartmentId = parentDepartmentId;
    }
}