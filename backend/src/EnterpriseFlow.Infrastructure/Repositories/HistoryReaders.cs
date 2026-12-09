using System.Text.Json;
using EnterpriseFlow.Application.Audit;
using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class TaskHistoryReader(AppDbContext db) : ITaskHistoryReader
{
    public async Task<List<TaskActivityDto>> ListForTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var rows = await (
                from a in db.TaskActivities
                where a.TaskId == taskId
                join u in db.Users on a.UserId equals (Guid?)u.Id into users
                from u in users.DefaultIfEmpty()
                orderby a.CreatedAt descending, a.Field
                select new { Activity = a, UserName = u != null ? u.DisplayName : null })
            .ToListAsync(cancellationToken);

        // Assignee changes store user ids: show people's names instead.
        var userIds = rows.Where(r => r.Activity.Field == "Assignee")
            .SelectMany(r => new[] { r.Activity.OldValue, r.Activity.NewValue })
            .Select(v => Guid.TryParse(v, out var id) ? id : (Guid?)null)
            .OfType<Guid>().Distinct().ToList();
        var names = await db.Users.Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, cancellationToken);

        string? Readable(string? field, string? value) =>
            field == "Assignee" && Guid.TryParse(value, out var id) && names.TryGetValue(id, out var name) ? name : value;

        return rows.Select(r => new TaskActivityDto(
                r.Activity.Id, r.Activity.Kind, r.Activity.Field,
                Readable(r.Activity.Field, r.Activity.OldValue), Readable(r.Activity.Field, r.Activity.NewValue),
                r.Activity.UserId, r.UserName, r.Activity.CreatedAt))
            .ToList();
    }
}

public sealed class AuditLogReader(AppDbContext db) : IAuditLogReader
{
    public async Task<AuditLogPage> ListAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var total = await db.AuditLogs.CountAsync(cancellationToken);
        var rows = await (
                from a in db.AuditLogs
                join u in db.Users on a.UserId equals (Guid?)u.Id into users
                from u in users.DefaultIfEmpty()
                orderby a.CreatedAt descending
                select new { Entry = a, UserName = u != null ? u.DisplayName : null })
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => new AuditEntryDto(
                r.Entry.Id, r.Entry.Action, r.Entry.EntityType, r.Entry.EntityId,
                r.Entry.UserId, r.UserName, ParseJson(r.Entry.Changes), r.Entry.CreatedAt))
            .ToList();

        return new AuditLogPage(items, page, pageSize, total);
    }

    private static JsonElement ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}