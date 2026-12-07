using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Organizations;

namespace EnterpriseFlow.Api.Endpoints;

public static class OrganizationEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/organizations", async (CreateOrganizationRequest request, CreateOrganizationHandler handler, CancellationToken ct) =>
        {
            var result = await handler.HandleAsync(request, ct);
            return result.IsSuccess
                ? Results.Created($"/api/organizations/{result.Value!.Id}", result.Value)
                : result.Error!.ToProblem();
        }).RequireAuthorization();

        app.MapGet("/api/me/organizations", (IMembershipReader memberships, ICurrentUser currentUser, CancellationToken ct) =>
            memberships.GetOrganizationsForUserAsync(currentUser.UserId, ct))
            .RequireAuthorization();

        app.MapGet("/api/me/permissions", (ITenantContext tenant) => Results.Ok(new
        {
            organizationId = tenant.OrganizationId,
            permissions = tenant.Permissions.OrderBy(p => p)
        })).RequireTenant();

        return app;
    }
}