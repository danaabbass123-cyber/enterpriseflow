using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Projects;

namespace EnterpriseFlow.Application.Projects;

public sealed record ProjectDto(
    Guid Id, string Name, string? Description, string Status,
    Guid OwnerId, string OwnerName, DateOnly? StartDate, DateOnly? DueDate, DateTime CreatedAt);

public sealed record ProjectListQuery(string? Search, string? Status, string? Sort, int? Page, int? PageSize);

// Notice: NO OrganizationId field. The organization comes from the verified tenant context (Concept 1).
public sealed record CreateProjectRequest(string Name, string? Description, DateOnly? StartDate, DateOnly? DueDate);
public sealed record UpdateProjectRequest(string Name, string? Description, DateOnly? StartDate, DateOnly? DueDate, string Status);

public interface IProjectRepository
{
    Task<Project?> GetAsync(Guid id, CancellationToken cancellationToken);
    void Add(Project project);
}

public interface IProjectReader
{
    Task<ProjectDto?> GetAsync(Guid id, CancellationToken cancellationToken);
    Task<PagedResult<ProjectDto>> ListAsync(ProjectListQuery query, PageRequest page, CancellationToken cancellationToken);
}