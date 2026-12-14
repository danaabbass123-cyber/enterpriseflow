using System.Diagnostics;
using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Reports;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.Api.Endpoints;

public static class ReportEndpoints
{
    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/reports");

        // US-30, US-31, spec 4.6. Query: ?from=2026-10-01&to=2026-12-14&departmentId=...&memberId=...
        group.MapGet("/overview", async ([AsParameters] ReportQuery query, ReportHandlers handlers, HttpContext http, CancellationToken ct) =>
            {
                var watch = Stopwatch.StartNew();
                var result = await handlers.GetOverviewAsync(query, ct);

                // "Server-Timing": how long the server spent. Browsers show it in DevTools; Part 3 measures with it.
                http.Response.Headers["Server-Timing"] = $"report;dur={watch.Elapsed.TotalMilliseconds:0}";
                return result.IsSuccess ? Results.Ok(result.Value) : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.ReportsView);

        // Same filters + ?format=csv|xlsx|pdf. Returns a file download.
        group.MapGet("/overview/export", async ([AsParameters] ReportQuery query, string? format, ReportHandlers handlers, CancellationToken ct) =>
            {
                var result = await handlers.ExportAsync(query, format, ct);
                return result.IsSuccess
                    ? Results.File(result.Value!.Content, result.Value.ContentType, result.Value.FileName)
                    : result.Error!.ToProblem();
            })
            .RequirePermission(Permissions.ReportsView);

        return app;
    }
}