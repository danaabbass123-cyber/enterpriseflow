using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Notifications;

namespace EnterpriseFlow.Api.Endpoints;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications");

        // MY notifications in the ACTIVE organization (US-28), newest first, with the unread count for the bell.
        group.MapGet("", (INotificationReader reader, ICurrentUser me, CancellationToken ct) => reader.ListMineAsync(me.UserId, ct))
            .RequireTenant();

        group.MapPost("/{id:guid}/read", async (Guid id, NotificationHandlers handlers, CancellationToken ct) =>
                await handlers.MarkReadAsync(id, ct)
                    ? Results.NoContent()
                    : Results.Problem(title: "Notification not found.", statusCode: StatusCodes.Status404NotFound))
            .RequireTenant();

        group.MapPost("/read-all", async (NotificationHandlers handlers, CancellationToken ct) =>
            {
                await handlers.MarkAllReadAsync(ct);
                return Results.NoContent();
            })
            .RequireTenant();

        return app;
    }
}