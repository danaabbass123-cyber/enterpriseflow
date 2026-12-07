using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Organizations;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Api.Endpoints;

public static class MemberEndpoints
{
    public static IEndpointRouteBuilder MapMemberEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/organizations/{id:guid}/invites",
            async (Guid id, InviteMemberRequest request, InviteMemberHandler handler, ITenantContext tenant, CancellationToken ct) =>
            {
                // The URL names an organization: it must be the VERIFIED one from the header.
                if (id != tenant.OrganizationId)
                    return Results.Problem(title: "Organization not found.", statusCode: StatusCodes.Status404NotFound);

                var result = await handler.HandleAsync(request, ct);
                return result.IsSuccess
                    ? Results.Created($"/api/invites/{result.Value!.InvitationId}", result.Value)
                    : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.MembersInvite);

        app.MapPost("/api/invites/{token}/accept",
            async (string token, AcceptInvitationHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(token, ct);
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .RequireAuthorization();

        app.MapGet("/api/members", (IMemberRepository members, CancellationToken ct) => members.ListActiveAsync(ct))
            .RequireTenant();

        app.MapPatch("/api/members/{id:guid}",
            async (Guid id, ChangeMemberRoleRequest request, ChangeMemberRoleHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, request, ct);
                return result.IsSuccess ? Results.NoContent() : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.MembersManage);

        app.MapDelete("/api/members/{id:guid}",
            async (Guid id, RemoveMemberHandler handler, CancellationToken ct) =>
            {
                var result = await handler.HandleAsync(id, ct);
                return result.IsSuccess ? Results.NoContent() : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.MembersManage);

        return app;
    }
}