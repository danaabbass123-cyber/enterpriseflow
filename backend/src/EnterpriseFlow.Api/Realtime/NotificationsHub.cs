using EnterpriseFlow.Application.Platform;
using System.Security.Claims;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace EnterpriseFlow.Api.Realtime;

// Browsers connect to /hubs/notifications?organizationId=... and stay connected (WebSocket).
// [Authorize] = a valid JWT is required (401 otherwise), like every other API call.
[Authorize]
public sealed class NotificationsHub(IMembershipReader memberships, IOrganizationStatusReader organizations) : Hub
{
    public static string OrganizationGroup(Guid organizationId) => $"org:{organizationId}";
    public static string UserGroup(Guid organizationId, Guid userId) => $"org:{organizationId}:user:{userId}";

    public override async Task OnConnectedAsync()
    {
        var organizationText = Context.GetHttpContext()?.Request.Query["organizationId"].ToString();

        // Concept 1 for WebSockets: the organization in the URL is a CLAIM; check the membership like the middleware does.
        if (!Guid.TryParse(Context.User?.FindFirstValue("sub"), out var userId) ||
            !Guid.TryParse(organizationText, out var organizationId) ||
            await memberships.GetActiveMembershipAsync(userId, organizationId, Context.ConnectionAborted) is null ||
            await organizations.IsSuspendedAsync(organizationId, Context.ConnectionAborted))
        {
            Context.Abort(); // not a member: no groups, no events, connection closed
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, OrganizationGroup(organizationId));
        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(organizationId, userId));
        await base.OnConnectedAsync();
    }
}

// The "plug" for IRealtimeNotifier: sends each event to the right group as a "changed" message.
public sealed class SignalRNotifier(IHubContext<NotificationsHub> hub, ILogger<SignalRNotifier> logger) : IRealtimeNotifier
{
    public async Task PublishAsync(IReadOnlyCollection<RealtimeEvent> events, CancellationToken cancellationToken)
    {
        foreach (var e in events)
        {
            var group = e.UserId is { } userId
                ? NotificationsHub.UserGroup(e.OrganizationId, userId)
                : NotificationsHub.OrganizationGroup(e.OrganizationId);
            try
            {
                await hub.Clients.Group(group).SendAsync("changed", new { kind = e.Kind, id = e.EntityId, parentId = e.ParentId }, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Realtime push failed for {Kind} {Id}.", e.Kind, e.EntityId);
            }
        }
    }
}