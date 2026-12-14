using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Application.Organizations;

namespace EnterpriseFlow.Application.Reports;

// ---------- what the client asks ----------

// All optional. Default period = the last 12 weeks. departmentId includes its sub-departments.
public sealed record ReportQuery(DateOnly? From, DateOnly? To, Guid? DepartmentId, Guid? MemberId);

// ---------- what the API answers ----------

public sealed record ReportFilter(DateOnly From, DateOnly To, Guid? DepartmentId, string? DepartmentName, Guid? MemberId, string? MemberName);
public sealed record OverviewCards(int ActiveProjects, int OverdueTasks, int OpenRequests, int PendingApprovals, int PendingForMe);
public sealed record WeeklyCount(DateOnly WeekStart, int Count);
public sealed record WeeklyAverage(DateOnly WeekStart, double? AverageHours, int Decisions);
public sealed record TeamWorkload(Guid? DepartmentId, string Team, int OpenTasks, int OverdueTasks);
public sealed record DeadlineItem(Guid TaskId, Guid ProjectId, string Title, string ProjectName, string? AssigneeName, DateOnly DueDate);
public sealed record ActivityItem(DateTime At, string? UserName, string TaskTitle, Guid ProjectId, string Kind, string? Field, string? OldValue, string? NewValue);

public sealed record ReportOverview(
    ReportFilter Filter, OverviewCards Cards,
    List<WeeklyCount> Completions, List<WeeklyAverage> ResponseTimes, List<TeamWorkload> Workload,
    List<DeadlineItem> Deadlines, List<ActivityItem> Activity, DateTime GeneratedAt);

public sealed record ReportFile(byte[] Content, string ContentType, string FileName);

// ---------- what the Application needs from Infrastructure ----------

public interface IReportReader
{
    Task<ReportOverview> GetOverviewAsync(DateOnly from, DateOnly to, Guid? departmentId, Guid? memberId,
        Guid currentUserId, CancellationToken cancellationToken);
}

public interface IReportExporter
{
    byte[] ToCsv(ReportOverview report);
    byte[] ToExcel(ReportOverview report);
    byte[] ToPdf(ReportOverview report);
}

// ---------- the use case ----------

public sealed class ReportHandlers(
    IReportReader reader,
    IReportExporter exporter,
    IDepartmentRepository departments,
    IMembershipReader memberships,
    ITenantContext tenant,
    ICurrentUser currentUser)
{
    public const int MaxDays = 366;

    public async Task<Result<ReportOverview>> GetOverviewAsync(ReportQuery query, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var to = query.To ?? today;
        var from = query.From ?? to.AddDays(-83); // 12 weeks

        if (from > to)
            return Result<ReportOverview>.Failure(Invalid("from", "The start date must be on or before the end date."));
        if (to.DayNumber - from.DayNumber > MaxDays)
            return Result<ReportOverview>.Failure(Invalid("to", "Choose a period of one year or less."));

        // Every ID in a request is client input: both filters must belong to THIS organization.
        if (query.DepartmentId is { } departmentId && await departments.GetAsync(departmentId, ct) is null)
            return Result<ReportOverview>.Failure(Invalid("departmentId", "Choose a department of this organization."));
        if (query.MemberId is { } memberId &&
            await memberships.GetActiveMembershipAsync(memberId, tenant.OrganizationId!.Value, ct) is null)
            return Result<ReportOverview>.Failure(Invalid("memberId", "Choose a member of this organization."));

        return Result<ReportOverview>.Success(
            await reader.GetOverviewAsync(from, to, query.DepartmentId, query.MemberId, currentUser.UserId, ct));
    }

    // The SAME report, in another format: the export can never disagree with the screen.
    public async Task<Result<ReportFile>> ExportAsync(ReportQuery query, string? format, CancellationToken ct)
    {
        var overview = await GetOverviewAsync(query, ct);
        if (!overview.IsSuccess)
            return Result<ReportFile>.Failure(overview.Error!);

        var report = overview.Value!;
        var name = $"enterpriseflow-overview-{report.Filter.From:yyyy-MM-dd}-to-{report.Filter.To:yyyy-MM-dd}";

        return (format ?? "csv").ToLowerInvariant() switch
        {
            "csv" => Result<ReportFile>.Success(new ReportFile(exporter.ToCsv(report), "text/csv", $"{name}.csv")),
            "xlsx" => Result<ReportFile>.Success(new ReportFile(exporter.ToExcel(report),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{name}.xlsx")),
            "pdf" => Result<ReportFile>.Success(new ReportFile(exporter.ToPdf(report), "application/pdf", $"{name}.pdf")),
            _ => Result<ReportFile>.Failure(Invalid("format", "Format must be csv, xlsx or pdf."))
        };
    }

    private static Error Invalid(string field, string message) =>
        new("validation_failed", "One or more fields are invalid.", ErrorType.Validation,
            new Dictionary<string, string[]> { [field] = [message] });
}