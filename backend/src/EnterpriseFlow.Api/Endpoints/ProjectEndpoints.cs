using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Application.Projects;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Api.Endpoints;

public static class ProjectEndpoints
{
    public static IEndpointRouteBuilder MapProjectEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/projects");

        // Any member of the organization can view projects.
        group.MapGet("", ([AsParameters] ProjectListQuery query, IProjectReader reader, CancellationToken ct) =>
                reader.ListAsync(query, PageRequest.Normalize(query.Page, query.PageSize), ct))
            .RequireTenant();

        group.MapGet("/{id:guid}", async (Guid id, IProjectReader reader, CancellationToken ct) =>
                await reader.GetAsync(id, ct) is { } project
                    ? Results.Ok(project)
                    : Results.Problem(title: "Project not found.", statusCode: StatusCodes.Status404NotFound))
            .RequireTenant();

        // Changing projects needs a permission (Concept 3).
        group.MapPost("", async (CreateProjectRequest request, CreateProjectHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(request, ct);
                return result.IsSuccess
                    ? Results.Created($"/api/projects/{result.Value!.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.ProjectsCreate);

        group.MapPatch("/{id:guid}", async (Guid id, UpdateProjectRequest request, UpdateProjectHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, request, ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.ProjectsUpdate);

        group.MapDelete("/{id:guid}", async (Guid id, DeleteProjectHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, ct);
                return result.IsSuccess ? Results.NoContent() : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.ProjectsDelete);

        return app;
    }
}