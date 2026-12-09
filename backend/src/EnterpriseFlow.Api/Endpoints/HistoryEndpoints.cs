using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Audit;
using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Api.Endpoints;

public static class HistoryEndpoints
{
    public static IEndpointRouteBuilder MapHistoryEndpoints(this IEndpointRouteBuilder app)
    {
        // US-20: the History tab of a task, newest first. Another organization's task = 404.
        app.MapGet("/api/tasks/{taskId:guid}/history",
                async (Guid taskId, ITaskReader tasks, ITaskHistoryReader history, CancellationToken ct) =>
                    await tasks.GetAsync(taskId, ct) is null
                        ? Results.Problem(title: "Task not found.", statusCode: StatusCodes.Status404NotFound)
                        : Results.Ok(await history.ListForTaskAsync(taskId, ct)))
            .RequireTenant();

        // US-32: admins only. There is deliberately NO endpoint to edit or delete an audit entry.
        app.MapGet("/api/audit-logs",
                (int? page, int? pageSize, IAuditLogReader reader, CancellationToken ct) =>
                    reader.ListAsync(page ?? 1, pageSize ?? 25, ct))
            .RequirePermission(Permissions.AuditView);

        return app;
    }
}