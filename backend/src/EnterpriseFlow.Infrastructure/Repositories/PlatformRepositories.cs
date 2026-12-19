using EnterpriseFlow.Application.Platform;
using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Domain.Notifications;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Platform;
using EnterpriseFlow.Domain.Users;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace EnterpriseFlow.Infrastructure.Repositories;

// THE ONLY CLASS ALLOWED TO CALL IgnoreQueryFilters() (Part 3 adds a test that enforces it).
// Read-only, and it returns numbers and statuses only: never a company's tasks, comments or requests.
public sealed class PlatformReader(AppDbContext db, IDistributedCache cache, IFileStorage storage) : IPlatformReader
{
    // Checked in the DATABASE on every platform request: a removed admin loses access immediately.
    public Task<bool> IsPlatformAdminAsync(Guid userId, CancellationToken ct) =>
        db.Users.Where(u => u.Id == userId).Select(u => u.IsPlatformAdmin).FirstOrDefaultAsync(ct);

    public Task<List<PlatformOrganizationDto>> ListOrganizationsAsync(string? search, CancellationToken ct)
    {
        var organizations = db.Organizations.IgnoreQueryFilters();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            organizations = organizations.Where(o => o.Name.Contains(text));
        }

        // No X-Organization-Id here, so the tenant filter would match NOTHING: switched off on purpose.
        var members = db.OrganizationMembers.IgnoreQueryFilters();
        var projects = db.Projects.IgnoreQueryFilters();
        var tasks = db.Tasks.IgnoreQueryFilters();
        var activities = db.TaskActivities.IgnoreQueryFilters();

        return organizations
            .OrderBy(o => o.Name)
            .Select(o => new PlatformOrganizationDto(
                o.Id, o.Name, o.Slug, o.IsSuspended, o.SuspendedAt, o.SuspensionReason, o.CreatedAt,
                members.Count(m => m.OrganizationId == o.Id && m.Status == MemberStatus.Active),
                projects.Count(p => p.OrganizationId == o.Id && !p.IsDeleted),
                tasks.Count(t => t.OrganizationId == o.Id && !t.IsDeleted),
                activities.Where(a => a.OrganizationId == o.Id).Max(a => (DateTime?)a.CreatedAt),
                (from m in members
                 join u in db.Users on m.UserId equals u.Id
                 where m.OrganizationId == o.Id && m.RoleId == BuiltInRoles.OwnerId && m.Status == MemberStatus.Active
                 orderby m.JoinedAt
                 select u.Email).FirstOrDefault()))
            .ToListAsync(ct);
    }

    public Task<List<PlatformUserDto>> SearchUsersAsync(string? search, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var users = db.Users.AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            users = users.Where(u => u.Email.Contains(text) || u.DisplayName.Contains(text));
        }

        var members = db.OrganizationMembers.IgnoreQueryFilters();
        return users
            .OrderBy(u => u.Email)
            .Take(25)
            .Select(u => new PlatformUserDto(
                u.Id, u.Email, u.DisplayName, u.Status.ToString(),
                u.LockoutEndsAt != null && u.LockoutEndsAt > now, u.LockoutEndsAt, u.IsPlatformAdmin,
                members.Count(m => m.UserId == u.Id && m.Status == MemberStatus.Active), u.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<PlatformHealthDto> GetHealthAsync(CancellationToken ct)
    {
        var database = await ProbeAsync(async c =>
        {
            if (!await db.Database.CanConnectAsync(c)) throw new InvalidOperationException("No database.");
        }, ct);

        var cacheKind = cache.GetType().Name.Contains("Redis", StringComparison.OrdinalIgnoreCase) ? "Redis" : "in-memory";
        var cacheStatus = await ProbeAsync(c => cache.GetStringAsync("platform-health-check", c), ct);

        var storageKind = storage.GetType().Name.StartsWith("Blob", StringComparison.Ordinal) ? "Azure Blob" : "in-memory";
        var storageStatus = await ProbeAsync(async c =>
        {
            await using var stream = await storage.OpenReadAsync("platform-health-check/none", c); // "not found" = reachable
        }, ct);

        // The Day 11 outbox: emails waiting, being retried, or given up on (Failed after 10 attempts).
        int waiting = 0, retrying = 0, failed = 0;
        if (database == "up")
        {
            var outbox = db.OutboxMessages.IgnoreQueryFilters();
            waiting = await outbox.CountAsync(o => o.Status == OutboxStatus.Pending, ct);
            retrying = await outbox.CountAsync(o => o.Status == OutboxStatus.Pending && o.Attempts > 0, ct);
            failed = await outbox.CountAsync(o => o.Status == OutboxStatus.Failed, ct);
        }

        return new PlatformHealthDto(database, $"{cacheKind}: {cacheStatus}", $"{storageKind}: {storageStatus}",
            waiting, retrying, failed, DateTime.UtcNow);
    }

    public Task<List<PlatformAuditDto>> ListAuditAsync(CancellationToken ct) =>
        (from a in db.PlatformAuditLog
         join u in db.Users on a.ActorUserId equals u.Id into actors
         from u in actors.DefaultIfEmpty()
         orderby a.CreatedAt descending
         select new PlatformAuditDto(a.Id, u == null ? null : u.DisplayName, a.Action, a.TargetType, a.TargetName, a.Reason, a.CreatedAt))
        .Take(50)
        .ToListAsync(ct);

    // "up" if the check finishes within 3 seconds without an error, otherwise "down".
    private static async Task<string> ProbeAsync(Func<CancellationToken, Task> check, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            await check(timeout.Token);
            return "up";
        }
        catch when (!ct.IsCancellationRequested)
        {
            return "down";
        }
    }
}

public sealed class PlatformRepository(AppDbContext db) : IPlatformRepository
{
    public Task<Organization?> GetOrganizationAsync(Guid id, CancellationToken ct) =>
        db.Organizations.SingleOrDefaultAsync(o => o.Id == id, ct);

    public Task<User?> GetUserAsync(Guid id, CancellationToken ct) =>
        db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);

    public void AddAudit(PlatformAuditEntry entry) => db.PlatformAuditLog.Add(entry);
}

// One tiny query by primary key, on every company request.
public sealed class OrganizationStatusReader(AppDbContext db) : IOrganizationStatusReader
{
    public Task<bool> IsSuspendedAsync(Guid organizationId, CancellationToken ct) =>
        db.Organizations.Where(o => o.Id == organizationId).Select(o => o.IsSuspended).FirstOrDefaultAsync(ct);
}