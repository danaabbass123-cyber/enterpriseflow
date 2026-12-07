using EnterpriseFlow.Application.Abstractions;

namespace EnterpriseFlow.Api.Tenancy;

public static class TenantEndpointFilters
{
    // The endpoint needs a verified organization.
    public static RouteHandlerBuilder RequireTenant(this RouteHandlerBuilder builder) =>
        builder.RequireAuthorization().AddEndpointFilter(async (context, next) =>
        {
            var tenant = context.HttpContext.RequestServices.GetRequiredService<ITenantContext>();
            if (tenant.OrganizationId is null) return OrganizationRequired();
            return await next(context);
        });

    // The endpoint needs a verified organization AND a permission in it.
    public static RouteHandlerBuilder RequirePermission(this RouteHandlerBuilder builder, string permission) =>
        builder.RequireAuthorization().AddEndpointFilter(async (context, next) =>
        {
            var tenant = context.HttpContext.RequestServices.GetRequiredService<ITenantContext>();
            if (tenant.OrganizationId is null) return OrganizationRequired();
            if (!tenant.HasPermission(permission))
                return Results.Problem(
                    title: "You do not have permission to do this.",
                    statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?> { ["code"] = "forbidden", ["permission"] = permission });
            return await next(context);
        });

    private static IResult OrganizationRequired() =>
        Results.Problem(
            title: $"Choose an organization with the {TenantResolutionMiddleware.HeaderName} header.",
            statusCode: StatusCodes.Status400BadRequest,
            extensions: new Dictionary<string, object?> { ["code"] = "organization_required" });
}