using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Application.Requests;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Requests;
using Microsoft.AspNetCore.Mvc;

namespace EnterpriseFlow.Api.Endpoints;

public static class RequestEndpoints
{
    public static IEndpointRouteBuilder MapRequestEndpoints(this IEndpointRouteBuilder app)
    {
        var requests = app.MapGroup("/api/requests");

        // ---------- reading (US-26) ----------
        requests.MapGet("/mine", (ILeaveRequestReader reader, ICurrentUser me, CancellationToken ct) =>
                reader.ListMineAsync(me.UserId, ct))
            .RequireTenant();

        requests.MapGet("/inbox", (ILeaveRequestReader reader, ICurrentUser me, CancellationToken ct) =>
                reader.ListInboxAsync(me.UserId, ct))
            .RequirePermission(Permissions.RequestsApprove);

        requests.MapGet("/{id:guid}", async (Guid id, ILeaveRequestReader reader, ICurrentUser me, ITenantContext tenant, CancellationToken ct) =>
                await reader.GetVisibleAsync(id, me.UserId, tenant.HasPermission(Permissions.AuditView), ct) is { } request
                    ? Results.Ok(request)
                    : Results.Problem(title: "Request not found.", statusCode: StatusCodes.Status404NotFound))
            .RequireTenant();

        // ---------- the employee (US-21, US-25) ----------
        // 201 Created for a new request; 200 OK with the SAME request when the Idempotency-Key was already used.
        requests.MapPost("", async (CreateLeaveRequest body, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                LeaveRequestHandlers handlers, CancellationToken ct) =>
            {
                var result = await handlers.CreateAsync(body, idempotencyKey, ct);
                if (!result.IsSuccess) return result.Error!.ToProblem();
                var created = result.Value!;
                return created.IsReplay
                    ? Results.Ok(created.Request)
                    : Results.Created($"/api/requests/{created.Request.Id}", created.Request);
            })
            .RequirePermission(Permissions.RequestsSubmit);

        requests.MapPatch("/{id:guid}", async (Guid id, UpdateLeaveRequest body, LeaveRequestHandlers handlers, CancellationToken ct) =>
                ToHttp(await handlers.UpdateAsync(id, body, ct)))
            .RequirePermission(Permissions.RequestsSubmit);

        requests.MapPost("/{id:guid}/submit", async (Guid id, VersionRequest body, LeaveRequestHandlers handlers, CancellationToken ct) =>
                ToHttp(await handlers.SubmitAsync(id, body, ct)))
            .RequirePermission(Permissions.RequestsSubmit);

        requests.MapPost("/{id:guid}/cancel", async (Guid id, VersionRequest body, LeaveRequestHandlers handlers, CancellationToken ct) =>
                ToHttp(await handlers.CancelAsync(id, body, ct)))
            .RequirePermission(Permissions.RequestsSubmit);

        // ---------- the approvers (US-22, US-23, US-24) ----------
        requests.MapPost("/{id:guid}/approve", async (Guid id, DecisionRequest body, LeaveRequestHandlers handlers, CancellationToken ct) =>
                ToHttp(await handlers.DecideAsync(id, RequestAction.Approve, body, ct)))
            .RequirePermission(Permissions.RequestsApprove);

        requests.MapPost("/{id:guid}/reject", async (Guid id, DecisionRequest body, LeaveRequestHandlers handlers, CancellationToken ct) =>
                ToHttp(await handlers.DecideAsync(id, RequestAction.Reject, body, ct)))
            .RequirePermission(Permissions.RequestsApprove);

        requests.MapPost("/{id:guid}/return", async (Guid id, DecisionRequest body, LeaveRequestHandlers handlers, CancellationToken ct) =>
                ToHttp(await handlers.DecideAsync(id, RequestAction.Return, body, ct)))
            .RequirePermission(Permissions.RequestsApprove);

        requests.MapPost("/{id:guid}/delegate", async (Guid id, DelegateRequest body, LeaveRequestHandlers handlers, CancellationToken ct) =>
                ToHttp(await handlers.DelegateAsync(id, body, ct)))
            .RequirePermission(Permissions.RequestsApprove);

        // ---------- settings: managers and the workflow (US-27) ----------
        app.MapGet("/api/members/managers", (IRequestPeople people, CancellationToken ct) => people.ListManagersAsync(ct))
            .RequireTenant();

        app.MapPatch("/api/members/{id:guid}/manager", async (Guid id, SetManagerRequest body, SetManagerHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, body, ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.MembersManage);

        app.MapGet("/api/workflows/leave", (ILeaveRequestReader reader, CancellationToken ct) => reader.GetCurrentWorkflowAsync(ct))
            .RequireTenant();

        app.MapPost("/api/workflows/leave/versions", async (PublishWorkflowRequest body, PublishWorkflowHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(body, ct);
                return result.IsSuccess
                    ? Results.Created("/api/workflows/leave", result.Value)
                    : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.WorkflowsManage);

        return app;
    }

    private static IResult ToHttp(Result<LeaveRequestDto> result) =>
        result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
}