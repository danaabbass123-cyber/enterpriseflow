using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Projects;

public enum ProjectStatus
{
    Active,
    OnHold,
    Completed
}

public class Project : ITenantOwned
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public Guid OwnerId { get; private set; }
    public ProjectStatus Status { get; private set; }
    public DateOnly? StartDate { get; private set; }
    public DateOnly? DueDate { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public bool IsDeleted { get; private set; }

    private Project() { } // used by EF Core only

    public static Project Create(Guid organizationId, string name, string? description, Guid ownerId,
        DateOnly? startDate, DateOnly? dueDate, DateTime now)
    {
        var project = new Project
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            OwnerId = ownerId,
            CreatedAt = now
        };
        project.Update(name, description, startDate, dueDate, ProjectStatus.Active, now);
        return project;
    }

    public void Update(string name, string? description, DateOnly? startDate, DateOnly? dueDate,
        ProjectStatus status, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new DomainException("Project name is required.");
        if (startDate is not null && dueDate is not null && dueDate < startDate)
            throw new DomainException("The due date cannot be before the start date.");

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        StartDate = startDate;
        DueDate = dueDate;
        Status = status;
        UpdatedAt = now;
    }

    public void Delete(DateTime now)
    {
        IsDeleted = true;
        UpdatedAt = now;
    }
}