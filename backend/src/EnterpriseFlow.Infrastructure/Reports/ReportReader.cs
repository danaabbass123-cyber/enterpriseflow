using EnterpriseFlow.Application.Reports;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Projects;
using EnterpriseFlow.Domain.Requests;
using EnterpriseFlow.Domain.Tasks;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Reports;

// Every number is computed by SQL Server (COUNT, SUM, GROUP BY, TOP); only small results come back.
// The tenant filter applies to every query: only the active organization is ever counted.
public sealed class ReportReader(AppDbContext db) : IReportReader
{
    private static readonly RequestState[] OpenStates = [RequestState.ManagerReview, RequestState.HrReview, RequestState.Returned];
    private static readonly RequestState[] AwaitingDecision = [RequestState.ManagerReview, RequestState.HrReview];

    public async Task<ReportOverview> GetOverviewAsync(DateOnly from, DateOnly to, Guid? departmentId, Guid? memberId,
        Guid currentUserId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var people = await PeopleAsync(departmentId, memberId, ct); // null = everyone in the organization

        // Weeks start on Monday. Week 0 = the Monday on or before "from".
        var firstWeek = WeekStart(from);
        var weeks = new List<DateOnly>();
        for (var week = firstWeek; week <= to; week = week.AddDays(7)) weeks.Add(week);

        var weekZero = firstWeek.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc); // exclusive: includes the whole "to" day

        var filter = new ReportFilter(from, to,
            departmentId, departmentId is { } d ? await db.Departments.Where(x => x.Id == d).Select(x => x.Name).FirstOrDefaultAsync(ct) : null,
            memberId, memberId is { } m ? await db.Users.Where(u => u.Id == m).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) : null);

        return new ReportOverview(
            filter,
            await CardsAsync(people, today, currentUserId, ct),
            await CompletionsAsync(people, weekZero, start, end, weeks, ct),
            await ResponseTimesAsync(people, weekZero, start, end, weeks, ct),
            await WorkloadAsync(people, today, ct),
            await DeadlinesAsync(people, today, ct),
            await ActivityAsync(people, ct),
            DateTime.UtcNow);
    }

    // ---------- the 4 cards (US-30): "right now" ----------

    private async Task<OverviewCards> CardsAsync(List<Guid>? people, DateOnly today, Guid me, CancellationToken ct)
    {
        var projects = db.Projects.Where(p => !p.IsDeleted && p.Status == ProjectStatus.Active);
        var overdue = db.Tasks.Where(t => !t.IsDeleted && t.Status != TaskItemStatus.Done && t.DueDate < today);
        var open = db.LeaveRequests.Where(r => OpenStates.Contains(r.State));
        var pending = db.LeaveRequests.Where(r => AwaitingDecision.Contains(r.State));

        if (people is not null)
        {
            projects = projects.Where(p => people.Contains(p.OwnerId));
            overdue = overdue.Where(t => t.AssigneeId != null && people.Contains(t.AssigneeId.Value));
            open = open.Where(r => people.Contains(r.SubmitterId));
            pending = pending.Where(r => r.CurrentApproverId != null && people.Contains(r.CurrentApproverId.Value));
        }

        return new OverviewCards(
            await projects.CountAsync(ct),
            await overdue.CountAsync(ct),
            await open.CountAsync(ct),
            await pending.CountAsync(ct),
            await db.LeaveRequests.CountAsync(r => AwaitingDecision.Contains(r.State) && r.CurrentApproverId == me, ct));
    }

    // ---------- trend 1: tasks completed per week (from the Day 8 history) ----------

    private async Task<List<WeeklyCount>> CompletionsAsync(List<Guid>? people, DateTime weekZero, DateTime start, DateTime end,
        List<DateOnly> weeks, CancellationToken ct)
    {
        var done = db.TaskActivities.Where(a => a.Kind == "Changed" && a.Field == "Status" && a.NewValue == "Done"
                                                && a.CreatedAt >= start && a.CreatedAt < end);
        if (people is not null)
            done = done.Where(a => a.UserId != null && people.Contains(a.UserId.Value));

        // GROUP BY week number, computed IN SQL: DATEDIFF(day, weekZero, CreatedAt) / 7.
        var perWeek = await done
            .GroupBy(a => EF.Functions.DateDiffDay(weekZero, a.CreatedAt) / 7)
            .Select(g => new { Week = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return weeks.Select((week, i) => new WeeklyCount(week, perWeek.FirstOrDefault(x => x.Week == i)?.Count ?? 0)).ToList();
    }

    // ---------- trend 2: request response time (submitted -> final decision) ----------

    private async Task<List<WeeklyAverage>> ResponseTimesAsync(List<Guid>? people, DateTime weekZero, DateTime start, DateTime end,
        List<DateOnly> weeks, CancellationToken ct)
    {
        var decided = db.LeaveRequests.Where(r =>
            (r.State == RequestState.Approved || r.State == RequestState.Rejected) &&
            r.SubmittedAt != null && r.ClosedAt != null && r.ClosedAt >= start && r.ClosedAt < end);
        if (people is not null)
            decided = decided.Where(r => people.Contains(r.SubmitterId));

        var perWeek = await decided
            .GroupBy(r => EF.Functions.DateDiffDay(weekZero, r.ClosedAt!.Value) / 7)
            .Select(g => new
            {
                Week = g.Key,
                Minutes = g.Sum(r => EF.Functions.DateDiffMinute(r.SubmittedAt!.Value, r.ClosedAt!.Value)),
                Count = g.Count()
            })
            .ToListAsync(ct);

        return weeks.Select((week, i) =>
        {
            var row = perWeek.FirstOrDefault(x => x.Week == i);
            return new WeeklyAverage(week, row is null ? null : Math.Round(row.Minutes / 60.0 / row.Count, 1), row?.Count ?? 0);
        }).ToList();
    }

    // ---------- trend 3: workload by team (open tasks per department) ----------

    private async Task<List<TeamWorkload>> WorkloadAsync(List<Guid>? people, DateOnly today, CancellationToken ct)
    {
        var open = db.Tasks.Where(t => !t.IsDeleted && t.Status != TaskItemStatus.Done);
        if (people is not null)
            open = open.Where(t => t.AssigneeId != null && people.Contains(t.AssigneeId.Value));

        var activeMembers = db.OrganizationMembers.Where(m => m.Status == MemberStatus.Active);
        var rows = await (
                from t in open
                join m in activeMembers on t.AssigneeId equals (Guid?)m.UserId into assignees
                from m in assignees.DefaultIfEmpty()
                select new { Assigned = t.AssigneeId != null, DepartmentId = m == null ? null : m.DepartmentId, t.DueDate })
            .GroupBy(x => new { x.Assigned, x.DepartmentId })
            .Select(g => new { g.Key.Assigned, g.Key.DepartmentId, Open = g.Count(), Overdue = g.Count(x => x.DueDate < today) })
            .ToListAsync(ct);

        var names = await db.Departments.ToDictionaryAsync(d => d.Id, d => d.Name, ct);

        return rows
            .Select(r => new TeamWorkload(r.DepartmentId,
                !r.Assigned ? "Unassigned"
                : r.DepartmentId is { } id && names.TryGetValue(id, out var name) ? name
                : "No department",
                r.Open, r.Overdue))
            .OrderByDescending(w => w.OpenTasks)
            .ToList();
    }

    // ---------- upcoming deadlines: the next 14 days ----------

    private async Task<List<DeadlineItem>> DeadlinesAsync(List<Guid>? people, DateOnly today, CancellationToken ct)
    {
        var horizon = today.AddDays(14);
        var due = db.Tasks.Where(t => !t.IsDeleted && t.Status != TaskItemStatus.Done
                                      && t.DueDate != null && t.DueDate >= today && t.DueDate <= horizon);
        if (people is not null)
            due = due.Where(t => t.AssigneeId != null && people.Contains(t.AssigneeId.Value));

        var rows = await (
                from t in due
                join p in db.Projects on t.ProjectId equals p.Id
                join u in db.Users on t.AssigneeId equals (Guid?)u.Id into assignees
                from u in assignees.DefaultIfEmpty()
                orderby t.DueDate, t.Title
                select new { t.Id, t.ProjectId, t.Title, ProjectName = p.Name, AssigneeName = u == null ? null : u.DisplayName, t.DueDate })
            .Take(10)
            .ToListAsync(ct);

        return rows.Select(r => new DeadlineItem(r.Id, r.ProjectId, r.Title, r.ProjectName, r.AssigneeName, r.DueDate!.Value)).ToList();
    }

    // ---------- activity feed: the latest task changes (leave requests stay private) ----------

    private async Task<List<ActivityItem>> ActivityAsync(List<Guid>? people, CancellationToken ct)
    {
        var activities = db.TaskActivities.AsQueryable();
        if (people is not null)
            activities = activities.Where(a => a.UserId != null && people.Contains(a.UserId.Value));

        return await (
                from a in activities
                join t in db.Tasks on a.TaskId equals t.Id
                join u in db.Users on a.UserId equals (Guid?)u.Id into users
                from u in users.DefaultIfEmpty()
                orderby a.CreatedAt descending
                select new ActivityItem(a.CreatedAt, u == null ? null : u.DisplayName, t.Title, t.ProjectId, a.Kind, a.Field,
                    a.Field == "Assignee" ? null : a.OldValue, a.Field == "Assignee" ? null : a.NewValue))
            .Take(15)
            .ToListAsync(ct);
    }

    // ---------- filters: which people do we count? ----------

    private async Task<List<Guid>?> PeopleAsync(Guid? departmentId, Guid? memberId, CancellationToken ct)
    {
        if (departmentId is null && memberId is null) return null;
        if (departmentId is null) return [memberId!.Value];

        // The department AND all its sub-departments (Engineering includes Frontend).
        var all = await db.Departments.Select(d => new { d.Id, d.ParentDepartmentId }).ToListAsync(ct);
        var tree = new HashSet<Guid> { departmentId.Value };
        for (var added = true; added;)
        {
            added = false;
            foreach (var d in all)
                if (d.ParentDepartmentId is { } parent && tree.Contains(parent) && tree.Add(d.Id))
                    added = true;
        }

        var ids = tree.ToList();
        var members = await db.OrganizationMembers
            .Where(m => m.Status == MemberStatus.Active && m.DepartmentId != null && ids.Contains(m.DepartmentId.Value))
            .Select(m => m.UserId)
            .ToListAsync(ct);

        // Both filters: the member, but only if they are in that department.
        return memberId is { } member ? members.Where(id => id == member).ToList() : members;
    }

    private static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}