using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Application.Projects;
using EnterpriseFlow.Domain.Projects;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class ProjectRepository(AppDbContext db) : IProjectRepository
{
    public Task<Project?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Projects.SingleOrDefaultAsync(p => p.Id == id && !p.IsDeleted, cancellationToken);

    public void Add(Project project) => db.Projects.Add(project);
}

public sealed class ProjectReader(AppDbContext db) : IProjectReader
{
    public Task<ProjectDto?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        (from p in db.Projects
         join u in db.Users on p.OwnerId equals u.Id
         where p.Id == id && !p.IsDeleted
         select new ProjectDto(p.Id, p.Name, p.Description, p.Status.ToString(), p.OwnerId, u.DisplayName,
             p.StartDate, p.DueDate, p.CreatedAt))
        .SingleOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<ProjectDto>> ListAsync(ProjectListQuery query, PageRequest page, CancellationToken cancellationToken)
    {
        // The tenant filter adds "WHERE OrganizationId = @current" automatically.
        var projects = db.Projects.Where(p => !p.IsDeleted);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            projects = projects.Where(p => p.Name.Contains(search));
        }

        if (Enum.TryParse<ProjectStatus>(query.Status, ignoreCase: true, out var status) && Enum.IsDefined(status))
            projects = projects.Where(p => p.Status == status);

        var rows = from p in projects
                   join u in db.Users on p.OwnerId equals u.Id
                   select new { Project = p, OwnerName = u.DisplayName };

        rows = query.Sort switch
        {
            "name" => rows.OrderBy(r => r.Project.Name),
            "-name" => rows.OrderByDescending(r => r.Project.Name),
            "newest" => rows.OrderByDescending(r => r.Project.CreatedAt),
            "-dueDate" => rows.OrderByDescending(r => r.Project.DueDate),
            _ => rows.OrderBy(r => r.Project.DueDate == null).ThenBy(r => r.Project.DueDate).ThenBy(r => r.Project.Name)
        };

        var totalCount = await rows.CountAsync(cancellationToken);
        var items = await rows
            .Skip((page.Page - 1) * page.PageSize)
            .Take(page.PageSize)
            .Select(r => new ProjectDto(r.Project.Id, r.Project.Name, r.Project.Description, r.Project.Status.ToString(),
                r.Project.OwnerId, r.OwnerName, r.Project.StartDate, r.Project.DueDate, r.Project.CreatedAt))
            .ToListAsync(cancellationToken);

        return new PagedResult<ProjectDto>(items, page.Page, page.PageSize, totalCount);
    }
}