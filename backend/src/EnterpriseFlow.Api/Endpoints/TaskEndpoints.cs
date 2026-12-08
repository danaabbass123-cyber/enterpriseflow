using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Projects;
using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Api.Endpoints;

public static class TaskEndpoints
{
    public static IEndpointRouteBuilder MapTaskEndpoints(this IEndpointRouteBuilder app)
    {
        // The Kanban board (US-15): all tasks of one project, sorted by column and position.
        // Another organization's project is "not found" (the tenant filter, Concept 1).
        app.MapGet("/api/projects/{projectId:guid}/tasks",
                async (Guid projectId, IProjectReader projects, ITaskReader tasks, CancellationToken ct) =>
                    await projects.GetAsync(projectId, ct) is null
                        ? Results.Problem(title: "Project not found.", statusCode: StatusCodes.Status404NotFound)
                        : Results.Ok(await tasks.ListForProjectAsync(projectId, ct)))
            .RequireTenant();

        // My Work (US-17): my open tasks in the active organization.
        app.MapGet("/api/me/tasks", (ITaskReader tasks, ICurrentUser currentUser, CancellationToken ct) =>
                tasks.ListOpenAssignedToAsync(currentUser.UserId, ct))
            .RequireTenant();

        var group = app.MapGroup("/api/tasks");

        group.MapGet("/{id:guid}", async (Guid id, ITaskReader tasks, CancellationToken ct) =>
                await tasks.GetAsync(id, ct) is { } task
                    ? Results.Ok(task)
                    : Results.Problem(title: "Task not found.", statusCode: StatusCodes.Status404NotFound))
            .RequireTenant();

        group.MapPost("", async (CreateTaskRequest request, CreateTaskHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(request, ct);
                return result.IsSuccess
                    ? Results.Created($"/api/tasks/{result.Value!.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.TasksCreate);

        // Edit, assign or move a card. The resource rule (403) and the RowVersion check (409) live in the handler.
        group.MapPatch("/{id:guid}", async (Guid id, UpdateTaskRequest request, UpdateTaskHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, request, ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.TasksUpdate);

        return app;
    }
}