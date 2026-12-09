using System.Text.Json;

namespace EnterpriseFlow.Application.Audit;

public sealed record AuditEntryDto(
    Guid Id, string Action, string EntityType, Guid EntityId,
    Guid? UserId, string? UserName, JsonElement Changes, DateTime CreatedAt);

public sealed record AuditLogPage(List<AuditEntryDto> Items, int Page, int PageSize, int TotalCount);

// Read-only on purpose: nothing in the application can edit or delete an audit entry.
public interface IAuditLogReader
{
    Task<AuditLogPage> ListAsync(int page, int pageSize, CancellationToken cancellationToken);
}