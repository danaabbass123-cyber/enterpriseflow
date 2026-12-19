using System.Security.Claims;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Platform;

namespace EnterpriseFlow.Api.Tenancy;

public sealed class TenantResolutionMiddleware(RequestDelegate next)
{
    public const string HeaderName = "X-Organization-Id";

    public async Task InvokeAsync(HttpContext http, TenantContext tenant, IMembershipReader memberships,
        IOrganizationStatusReader organizations)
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

            // Day 13: a suspended organization is blocked HERE, once, for EVERY company request:
            // projects, tasks, reports, exports, files... including endpoints added in the future.
            // (403 is fine here: this person IS a member, so they already know the company exists.)
            if (await organizations.IsSuspendedAsync(organizationId, http.RequestAborted))
            {
                await Results.Problem(
                        title: "This organization is suspended. Please contact support.",
                        statusCode: StatusCodes.Status403Forbidden,
                        extensions: new Dictionary<string, object?> { ["code"] = "organization_suspended" })
                    .ExecuteAsync(http);
                return;
            }

            tenant.Set(membership);
        }

        await next(http);
    }
}