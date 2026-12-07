using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Projects;

namespace EnterpriseFlow.Application.Projects;

internal static class ProjectRules
{
    public static readonly Error NotFound = new("project_not_found", "Project not found.", ErrorType.NotFound);

    public static Error? Validate(string? name, DateOnly? startDate, DateOnly? dueDate)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 200)
            errors["name"] = ["Project name is required (max 200 characters)."];
        if (startDate is not null && dueDate is not null && dueDate < startDate)
            errors["dueDate"] = ["The due date cannot be before the start date."];

        return errors.Count == 0
            ? null
            : new Error("validation_failed", "One or more fields are invalid.", ErrorType.Validation, errors);
    }

    public static bool TryParseStatus(string? value, out ProjectStatus status) =>
        Enum.TryParse(value, ignoreCase: true, out status) && Enum.IsDefined(status);
}

public sealed class CreateProjectHandler(
    IProjectRepository projects,
    IProjectReader reader,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<ProjectDto>> HandleAsync(CreateProjectRequest request, CancellationToken cancellationToken)
    {
        if (ProjectRules.Validate(request.Name, request.StartDate, request.DueDate) is { } error)
            return Result<ProjectDto>.Failure(error);

        var project = Project.Create(
            tenant.OrganizationId!.Value, request.Name, request.Description, currentUser.UserId,
            request.StartDate, request.DueDate, DateTime.UtcNow);

        projects.Add(project);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<ProjectDto>.Success((await reader.GetAsync(project.Id, cancellationToken))!);
    }
}

public sealed class UpdateProjectHandler(IProjectRepository projects, IProjectReader reader, IUnitOfWork unitOfWork)
{
    public async Task<Result<ProjectDto>> HandleAsync(Guid id, UpdateProjectRequest request, CancellationToken cancellationToken)
    {
        if (ProjectRules.Validate(request.Name, request.StartDate, request.DueDate) is { } error)
            return Result<ProjectDto>.Failure(error);
        if (!ProjectRules.TryParseStatus(request.Status, out var status))
            return Result<ProjectDto>.Failure(new Error("validation_failed", "One or more fields are invalid.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["status"] = ["Status must be Active, OnHold or Completed."] }));

        // Tenant filter: another organization's project is simply not found (404).
        var project = await projects.GetAsync(id, cancellationToken);
        if (project is null)
            return Result<ProjectDto>.Failure(ProjectRules.NotFound);

        project.Update(request.Name, request.Description, request.StartDate, request.DueDate, status, DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<ProjectDto>.Success((await reader.GetAsync(id, cancellationToken))!);
    }
}

public sealed class DeleteProjectHandler(IProjectRepository projects, IUnitOfWork unitOfWork)
{
    public async Task<Result<bool>> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var project = await projects.GetAsync(id, cancellationToken);
        if (project is null)
            return Result<bool>.Failure(ProjectRules.NotFound);

        project.Delete(DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<bool>.Success(true);
    }
}