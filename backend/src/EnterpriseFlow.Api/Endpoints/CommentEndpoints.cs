using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Api.Endpoints;

public static class CommentEndpoints
{
    public static IEndpointRouteBuilder MapCommentEndpoints(this IEndpointRouteBuilder app)
    {
        // The conversation on one task, oldest first. Another organization's task = 404.
        app.MapGet("/api/tasks/{taskId:guid}/comments",
                async (Guid taskId, ITaskReader tasks, ICommentReader comments, CancellationToken ct) =>
                    await tasks.GetAsync(taskId, ct) is null
                        ? Results.Problem(title: "Task not found.", statusCode: StatusCodes.Status404NotFound)
                        : Results.Ok(await comments.ListForTaskAsync(taskId, ct)))
            .RequireTenant();

        app.MapPost("/api/tasks/{taskId:guid}/comments",
                async (Guid taskId, AddCommentRequest request, AddCommentHandler handler, CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(taskId, request, ct);
                    return result.IsSuccess
                        ? Results.Created($"/api/comments/{result.Value!.Id}", result.Value)
                        : result.Error!.ToProblem();
                })
            .RequirePermission(Permissions.CommentsCreate);

        // Edit: the permission says "you may comment"; the handler adds "only your OWN comment" (403).
        app.MapPatch("/api/comments/{id:guid}",
                async (Guid id, EditCommentRequest request, EditCommentHandler handler, CancellationToken ct) =>
                {
                    var result = await handler.HandleAsync(id, request, ct);
                    return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
                })
            .RequirePermission(Permissions.CommentsCreate);

        return app;
    }
}