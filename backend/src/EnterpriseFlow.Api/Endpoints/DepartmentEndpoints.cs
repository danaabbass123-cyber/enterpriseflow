using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Organizations;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Api.Endpoints;

public static class DepartmentEndpoints
{
    public static IEndpointRouteBuilder MapDepartmentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/departments");

        // Everyone in the organization may see its departments (they are used as filters and labels).
        group.MapGet("", (IDepartmentReader reader, CancellationToken ct) => reader.ListAsync(ct))
            .RequireTenant();

        // Changing them needs org.manage (US-10: "As an organization admin").
        group.MapPost("", async (SaveDepartmentRequest body, DepartmentHandlers handlers, CancellationToken ct) =>
            {
                var result = await handlers.CreateAsync(body, ct);
                return result.IsSuccess
                    ? Results.Created($"/api/departments/{result.Value!.Id}", result.Value)
                    : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.OrgManage);

        group.MapPatch("/{id:guid}", async (Guid id, SaveDepartmentRequest body, DepartmentHandlers handlers, CancellationToken ct) =>
            {
                var result = await handlers.UpdateAsync(id, body, ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.OrgManage);

        group.MapDelete("/{id:guid}", async (Guid id, DepartmentHandlers handlers, CancellationToken ct) =>
                await handlers.DeleteAsync(id, ct) is { } error ? error.ToProblem() : Results.NoContent())
            .RequirePermission(Permissions.OrgManage);

        // Which member is in which department.
        app.MapGet("/api/members/departments", (IDepartmentReader reader, CancellationToken ct) => reader.ListAssignmentsAsync(ct))
            .RequireTenant();

        app.MapPatch("/api/members/{id:guid}/department",
                async (Guid id, AssignDepartmentRequest body, DepartmentHandlers handlers, CancellationToken ct) =>
                {
                    var result = await handlers.AssignAsync(id, body, ct);
                    return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
                })
            .RequirePermission(Permissions.MembersManage);

        return app;
    }
}