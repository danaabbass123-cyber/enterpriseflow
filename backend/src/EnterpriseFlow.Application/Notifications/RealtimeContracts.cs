namespace EnterpriseFlow.Application.Notifications;

// "Something changed": kind = task | comment | request | notification; ids only, never data.
// UserId null = everyone in the organization; a value = only that person (in that organization).
public sealed record RealtimeEvent(Guid OrganizationId, Guid? UserId, string Kind, Guid EntityId, Guid? ParentId);

// Concept 4 again: Infrastructure says WHAT to announce; the Api layer knows HOW (SignalR).
public interface IRealtimeNotifier
{
    Task PublishAsync(IReadOnlyCollection<RealtimeEvent> events, CancellationToken cancellationToken);
}