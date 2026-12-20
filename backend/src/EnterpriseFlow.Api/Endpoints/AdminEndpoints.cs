using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Organizations;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Api.Endpoints;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        // The organization admin's summary (company world): Owner and Admin only.
        app.MapGet("/api/admin/overview", (IAdminOverviewReader reader, CancellationToken ct) => reader.GetAsync(ct))
            .RequirePermission(Permissions.OrgManage);

        return app;
    }
}