using System.Security.Claims;
using EnterpriseFlow.Application.Abstractions;

namespace EnterpriseFlow.Api.Tenancy;

public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Organization-Id";

    public async Task InvokeAsync(HttpContext http, TenantContext tenant, IMembershipReader memberships)
    {
        var header = http.Request.Headers[HeaderName].ToString();

        if (http.User.Identity?.IsAuthenticated == true && header.Length > 0)
        {
            if (!Guid.TryParse(header, out var organizationId) ||
                !Guid.TryParse(http.User.FindFirstValue("sub"), out var userId))
            {
                await Results.Problem(title: "Invalid organization id.", statusCode: StatusCodes.Status400BadRequest)
                    .ExecuteAsync(http);
                return;
            }

            var membership = await memberships.GetActiveMembershipAsync(userId, organizationId, http.RequestAborted);
            if (membership is null)
            {
                // 404, not 403: we never confirm that another organization exists (Concept 1).
                await Results.Problem(
                        title: "Organization not found.",
                        statusCode: StatusCodes.Status404NotFound,
                        extensions: new Dictionary<string, object?> { ["code"] = "organization_not_found" })
                    .ExecuteAsync(http);
                return;
            }

            tenant.Set(membership);
        }

        await next(http);
    }
}