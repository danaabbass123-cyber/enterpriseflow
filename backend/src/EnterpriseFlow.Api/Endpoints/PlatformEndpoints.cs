using System.Security.Claims;
using EnterpriseFlow.Api.Common;
using EnterpriseFlow.Application.Platform;

namespace EnterpriseFlow.Api.Endpoints;

public static class PlatformEndpoints
{
    public static IEndpointRouteBuilder MapPlatformEndpoints(this IEndpointRouteBuilder app)
    {
        // The platform world: /api/platform ONLY. No X-Organization-Id here.
        var group = app.MapGroup("/api/platform").RequireAuthorization();
        group.AddEndpointFilter(RequirePlatformAdmin);

        // A simple "am I a platform admin?" for the React app: 200 = yes, 403 = no.
        group.MapGet("/me", () => Results.Ok(new { isPlatformAdmin = true }));

        group.MapGet("/organizations", (string? search, IPlatformReader reader, CancellationToken ct) =>
            reader.ListOrganizationsAsync(search, ct));

        group.MapPost("/organizations/{id:guid}/suspend",
            async (Guid id, PlatformActionRequest body, PlatformHandlers handlers, CancellationToken ct) =>
                await handlers.SuspendOrganizationAsync(id, body, ct) is { } error ? error.ToProblem() : Results.NoContent());

        group.MapPost("/organizations/{id:guid}/reactivate",
            async (Guid id, PlatformActionRequest body, PlatformHandlers handlers, CancellationToken ct) =>
                await handlers.ReactivateOrganizationAsync(id, body, ct) is { } error ? error.ToProblem() : Results.NoContent());

        group.MapGet("/users", (string? search, IPlatformReader reader, CancellationToken ct) =>
            reader.SearchUsersAsync(search, ct));

        group.MapPost("/users/{id:guid}/disable",
            async (Guid id, PlatformActionRequest body, PlatformHandlers handlers, CancellationToken ct) =>
                await handlers.DisableUserAsync(id, body, ct) is { } error ? error.ToProblem() : Results.NoContent());

        group.MapPost("/users/{id:guid}/enable",
            async (Guid id, PlatformActionRequest body, PlatformHandlers handlers, CancellationToken ct) =>
                await handlers.EnableUserAsync(id, body, ct) is { } error ? error.ToProblem() : Results.NoContent());

        group.MapPost("/users/{id:guid}/unlock",
            async (Guid id, PlatformActionRequest body, PlatformHandlers handlers, CancellationToken ct) =>
                await handlers.UnlockUserAsync(id, body, ct) is { } error ? error.ToProblem() : Results.NoContent());

        group.MapGet("/health", (IPlatformReader reader, CancellationToken ct) => reader.GetHealthAsync(ct));

        group.MapGet("/audit", (IPlatformReader reader, CancellationToken ct) => reader.ListAuditAsync(ct));

        return app;
    }

    // Runs before EVERY /api/platform endpoint. The flag is read from the DATABASE, not from the token.
    private static async ValueTask<object?> RequirePlatformAdmin(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (!Guid.TryParse(http.User.FindFirstValue("sub"), out var userId))
            return Results.Problem(title: "Please sign in.", statusCode: StatusCodes.Status401Unauthorized);

        var platform = http.RequestServices.GetRequiredService<IPlatformReader>();
        if (!await platform.IsPlatformAdminAsync(userId, http.RequestAborted))
            return Results.Problem(
                title: "Only platform administrators can do this.",
                statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["code"] = "platform_admin_required" });

        return await next(context);
    }
}