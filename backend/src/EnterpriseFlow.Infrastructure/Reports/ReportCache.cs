using System.Text.Json;
using EnterpriseFlow.Application.Reports;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Projects;
using EnterpriseFlow.Domain.Requests;
using EnterpriseFlow.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;

namespace EnterpriseFlow.Infrastructure.Reports;

// Finished reports, kept 60 seconds. Every organization has a "version" in the cache;
// a change gives it a new version, so all its old reports stop matching (= invalidated).
public sealed class ReportCache(IDistributedCache cache, ILogger<ReportCache> logger) : IReportCache
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // A tiny "circuit breaker": after a failure, skip the cache for 30 s instead of waiting on a dead Redis every time.
    private long _pausedUntilTicks;
    private bool Paused => DateTime.UtcNow.Ticks < Volatile.Read(ref _pausedUntilTicks);

    public async Task<ReportOverview?> GetAsync(Guid organizationId, string key, CancellationToken ct)
    {
        if (Paused) return null;
        try
        {
            var json = await cache.GetStringAsync(await EntryKeyAsync(organizationId, key, ct), ct);
            return json is null ? null : JsonSerializer.Deserialize<ReportOverview>(json, Json);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Pause(ex, "read");
            return null; // no cache = the database answers, exactly as before
        }
    }

    public async Task SetAsync(Guid organizationId, string key, ReportOverview report, CancellationToken ct)
    {
        if (Paused) return;
        try
        {
            await cache.SetStringAsync(await EntryKeyAsync(organizationId, key, ct), JsonSerializer.Serialize(report, Json),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = Lifetime }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Pause(ex, "write");
        }
    }

    public async Task InvalidateAsync(Guid organizationId, CancellationToken ct)
    {
        if (Paused) return; // worst case: a report up to 60 s old (Lifetime)
        try
        {
            await cache.SetStringAsync(VersionKey(organizationId), Guid.NewGuid().ToString("N"),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(1) }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Pause(ex, "invalidate");
        }
    }

    // The organization is ALWAYS part of the key (Concept 1), plus its current version.
    private async Task<string> EntryKeyAsync(Guid organizationId, string key, CancellationToken ct)
    {
        var version = await cache.GetStringAsync(VersionKey(organizationId), ct) ?? "0";
        return $"report:{organizationId}:{version}:{key}";
    }

    private static string VersionKey(Guid organizationId) => $"report-version:{organizationId}";

    private void Pause(Exception ex, string action)
    {
        Volatile.Write(ref _pausedUntilTicks, DateTime.UtcNow.AddSeconds(30).Ticks);
        logger.LogWarning(ex, "Report cache {Action} failed; using the database only for 30 seconds.", action);
    }
}

// Which organizations' reports does this save make out of date? Used by AppDbContext, BEFORE saving.
internal static class ReportChanges
{
    public static HashSet<Guid> Collect(ChangeTracker changeTracker) =>
        changeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(e => e.Entity switch
            {
                TaskItem task => task.OrganizationId,
                LeaveRequest request => request.OrganizationId,
                Project project => project.OrganizationId,
                Department department => department.OrganizationId,
                OrganizationMember member => member.OrganizationId,
                _ => (Guid?)null
            })
            .OfType<Guid>()
            .ToHashSet();
}