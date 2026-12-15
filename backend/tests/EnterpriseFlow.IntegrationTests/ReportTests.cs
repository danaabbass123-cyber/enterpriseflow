using System.Net;
using System.Net.Http.Json;
using System.Text;

namespace EnterpriseFlow.IntegrationTests;

[Collection("api")]
public class ReportTests(ApiFixture fixture)
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    // ---------- the numbers (US-30) + the cache (spec 4.6) ----------

    [Fact]
    public async Task New_work_is_counted_correctly_and_the_cache_never_shows_old_numbers()
    {
        await fixture.EnsureInitializedAsync();
        var before = await GetOverviewAsync(fixture.Acme); // this call also FILLS the cache

        var projectId = await CreateProjectAsync(fixture.Acme);
        await CreateTaskAsync(fixture.Acme, projectId, UniqueName("Late"), Today.AddDays(-2));
        var finished = await CreateTaskAsync(fixture.Acme, projectId, UniqueName("Late but done"), Today.AddDays(-5));
        var soon = await CreateTaskAsync(fixture.Acme, projectId, UniqueName("Soon"), Today.AddDays(3));
        await MarkDoneAsync(fixture.Acme, finished);

        // Same cache key as "before": this is only correct if the changes cleared the cache.
        var after = await GetOverviewAsync(fixture.Acme);

        Assert.Equal(before.Cards.OverdueTasks + 1, after.Cards.OverdueTasks);       // the done task is not overdue
        Assert.Equal(before.Completions[^1].Count + 1, after.Completions[^1].Count); // this week's bar in the chart
        Assert.Contains(after.Deadlines, d => d.TaskId == soon.Id && d.DueDate == Today.AddDays(3));
        Assert.Contains(after.Activity, a => a.TaskTitle == finished.Title && a.Field == "Status" && a.NewValue == "Done");
    }

    // ---------- isolation (Concept 1) ----------

    [Fact]
    public async Task Beta_never_sees_Acme_numbers_in_the_report_or_the_exports()
    {
        await fixture.EnsureInitializedAsync();
        var betaBefore = await GetOverviewAsync(fixture.Beta);
        var acmeBefore = await GetOverviewAsync(fixture.Acme);

        var projectId = await CreateProjectAsync(fixture.Acme);
        var secret = await CreateTaskAsync(fixture.Acme, projectId, UniqueName("Acme secret"), Today.AddDays(-1));
        var plan = await CreateTaskAsync(fixture.Acme, projectId, UniqueName("Acme plan"), Today.AddDays(1));

        var acmeAfter = await GetOverviewAsync(fixture.Acme);
        var betaAfter = await GetOverviewAsync(fixture.Beta);

        Assert.Equal(acmeBefore.Cards.OverdueTasks + 1, acmeAfter.Cards.OverdueTasks); // Acme counts it...
        Assert.Equal(betaBefore.Cards.OverdueTasks, betaAfter.Cards.OverdueTasks);     // ...Beta does not
        Assert.DoesNotContain(betaAfter.Deadlines, d => d.TaskId == plan.Id);
        Assert.DoesNotContain(betaAfter.Activity, a => a.TaskTitle == secret.Title || a.TaskTitle == plan.Title);

        var betaCsv = Encoding.UTF8.GetString((await ExportAsync(fixture.Beta, "csv")).Bytes);
        Assert.DoesNotContain(plan.Title, betaCsv);
    }

    // ---------- filters (US-31) ----------

    [Fact]
    public async Task Department_filter_includes_sub_departments_and_matches_the_member_filter()
    {
        var mona = await fixture.GetAcmeMemberAsync();
        var parentName = UniqueName("Engineering");
        var childName = UniqueName("Web");
        var parent = await CreateDepartmentAsync(fixture.Acme, parentName, null);
        var child = await CreateDepartmentAsync(fixture.Acme, childName, parent);
        (await AssignDepartmentAsync(mona, child)).EnsureSuccessStatusCode();

        var projectId = await CreateProjectAsync(fixture.Acme);
        await CreateTaskAsync(fixture.Acme, projectId, UniqueName("Mona late"), Today.AddDays(-1), mona.UserId);

        var byMember = await GetOverviewAsync(fixture.Acme, $"?memberId={mona.UserId}");
        var byChild = await GetOverviewAsync(fixture.Acme, $"?departmentId={child}");
        var byParent = await GetOverviewAsync(fixture.Acme, $"?departmentId={parent}");
        var everyone = await GetOverviewAsync(fixture.Acme);

        Assert.True(byMember.Cards.OverdueTasks >= 1);
        Assert.Equal(byMember.Cards.OverdueTasks, byChild.Cards.OverdueTasks);
        Assert.Equal(byMember.Cards.OverdueTasks, byParent.Cards.OverdueTasks); // Engineering includes Web's people
        Assert.Contains(byParent.Workload, w => w.Team == childName && w.OverdueTasks >= 1);
        Assert.Equal(parentName, byParent.Filter.DepartmentName);
        Assert.True(everyone.Cards.OverdueTasks >= byParent.Cards.OverdueTasks);
    }

    [Fact]
    public async Task Bad_filters_return_400_and_a_Member_gets_403()
    {
        var mona = await fixture.GetAcmeMemberAsync();
        var betaUserId = await GetUserIdAsync(fixture.Beta.Token);
        var betaDepartment = await CreateDepartmentAsync(fixture.Beta, UniqueName("Beta team"), null);

        await AssertFieldErrorAsync("?from=2026-12-10&to=2026-12-01", "from");             // start after end
        await AssertFieldErrorAsync("?from=2025-01-01&to=2026-12-01", "to");               // more than a year
        await AssertFieldErrorAsync($"?memberId={betaUserId}", "memberId");                // not a member of Acme
        await AssertFieldErrorAsync($"?departmentId={betaDepartment}", "departmentId");    // another company's department

        var report = await fixture.SendAsync(HttpMethod.Get, "/api/reports/overview", mona.Company.Token, mona.Company.OrganizationId);
        var export = await fixture.SendAsync(HttpMethod.Get, "/api/reports/overview/export?format=pdf", mona.Company.Token, mona.Company.OrganizationId);
        Assert.Equal(HttpStatusCode.Forbidden, report.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, export.StatusCode);
    }

    // ---------- exports (spec 4.6) ----------

    [Fact]
    public async Task Exports_are_real_csv_xlsx_and_pdf_files_and_csv_cells_cannot_run_formulas()
    {
        await fixture.EnsureInitializedAsync();
        var projectId = await CreateProjectAsync(fixture.Acme);
        await CreateTaskAsync(fixture.Acme, projectId, "=SUM(1+1)", Today); // a title a user typed: due today = in "Upcoming deadlines"

        var csv = await ExportAsync(fixture.Acme, "csv");
        var xlsx = await ExportAsync(fixture.Acme, "xlsx");
        var pdf = await ExportAsync(fixture.Acme, "pdf");

        Assert.Equal("text/csv", csv.ContentType);
        Assert.EndsWith(".csv", csv.FileName);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, csv.Bytes[..3]); // the UTF-8 BOM, for Excel
        var text = Encoding.UTF8.GetString(csv.Bytes);
        Assert.Contains("Overdue tasks", text);
        Assert.Contains("'=SUM(1+1)", text);                              // neutralized: Excel shows it as text

        Assert.EndsWith(".xlsx", xlsx.FileName);
        Assert.Equal("PK", Encoding.ASCII.GetString(xlsx.Bytes, 0, 2));   // an .xlsx is a ZIP file
        Assert.EndsWith(".pdf", pdf.FileName);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf.Bytes, 0, 4));

        var unknown = await fixture.SendAsync(HttpMethod.Get, "/api/reports/overview/export?format=docx",
            fixture.Acme.Token, fixture.Acme.OrganizationId);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    // ---------- helpers ----------

    private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    private async Task<OverviewRow> GetOverviewAsync(TestCompany company, string query = "") =>
        (await (await fixture.SendAsync(HttpMethod.Get, $"/api/reports/overview{query}", company.Token, company.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<OverviewRow>())!;

    private async Task AssertFieldErrorAsync(string query, string field)
    {
        var response = await fixture.SendAsync(HttpMethod.Get, $"/api/reports/overview{query}", fixture.Acme.Token, fixture.Acme.OrganizationId);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<Problem>())!.Errors!.ContainsKey(field), $"Expected an error for '{field}'.");
    }

    private async Task<ExportedFile> ExportAsync(TestCompany company, string format)
    {
        var response = (await fixture.SendAsync(HttpMethod.Get, $"/api/reports/overview/export?format={format}",
            company.Token, company.OrganizationId)).EnsureSuccessStatusCode();
        var disposition = response.Content.Headers.ContentDisposition!;
        return new ExportedFile(
            await response.Content.ReadAsByteArrayAsync(),
            response.Content.Headers.ContentType!.MediaType!,
            (disposition.FileNameStar ?? disposition.FileName)!.Trim('"'));
    }

    private async Task<Guid> CreateProjectAsync(TestCompany company) =>
        (await (await fixture.SendAsync(HttpMethod.Post, "/api/projects", company.Token, company.OrganizationId,
                new { name = UniqueName("Reports") }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

    private async Task<TaskRow> CreateTaskAsync(TestCompany company, Guid projectId, string title, DateOnly? dueDate, Guid? assigneeId = null) =>
        (await (await fixture.SendAsync(HttpMethod.Post, "/api/tasks", company.Token, company.OrganizationId,
                new { projectId, title, dueDate, assigneeId }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TaskRow>())!;

    private async Task MarkDoneAsync(TestCompany company, TaskRow t)
    {
        var response = await fixture.SendAsync(HttpMethod.Patch, $"/api/tasks/{t.Id}", company.Token, company.OrganizationId,
            new { rowVersion = t.RowVersion, title = t.Title, status = "Done", priority = t.Priority, assigneeId = t.AssigneeId, dueDate = t.DueDate });
        response.EnsureSuccessStatusCode();
    }

    private async Task<Guid> CreateDepartmentAsync(TestCompany company, string name, Guid? parentDepartmentId) =>
        (await (await fixture.SendAsync(HttpMethod.Post, "/api/departments", company.Token, company.OrganizationId,
                new { name, parentDepartmentId }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

    private async Task<HttpResponseMessage> AssignDepartmentAsync(TestMember member, Guid? departmentId)
    {
        var members = await (await fixture.SendAsync(HttpMethod.Get, "/api/members", fixture.Acme.Token, fixture.Acme.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<List<MemberRow>>();
        var memberId = members!.Single(m => string.Equals(m.Email, member.Email, StringComparison.OrdinalIgnoreCase)).MemberId;
        return await fixture.SendAsync(HttpMethod.Patch, $"/api/members/{memberId}/department",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { departmentId });
    }

    private async Task<Guid> GetUserIdAsync(string token) =>
        (await (await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

    private sealed record IdRow(Guid Id);
    private sealed record MemberRow(Guid MemberId, string Email);
    private sealed record TaskRow(Guid Id, string Title, string Status, string Priority, Guid? AssigneeId, DateOnly? DueDate, string RowVersion);
    private sealed record FilterRow(string? DepartmentName, string? MemberName);
    private sealed record CardsRow(int ActiveProjects, int OverdueTasks, int OpenRequests, int PendingApprovals, int PendingForMe);
    private sealed record WeekRow(DateOnly WeekStart, int Count);
    private sealed record TeamRow(Guid? DepartmentId, string Team, int OpenTasks, int OverdueTasks);
    private sealed record DeadlineRow(Guid TaskId, string Title, DateOnly DueDate);
    private sealed record ActivityRow(string TaskTitle, string Kind, string? Field, string? NewValue);
    private sealed record OverviewRow(FilterRow Filter, CardsRow Cards, List<WeekRow> Completions, List<TeamRow> Workload,
        List<DeadlineRow> Deadlines, List<ActivityRow> Activity);
    private sealed record ExportedFile(byte[] Bytes, string ContentType, string FileName);
    private sealed record Problem(string? Code, Dictionary<string, string[]>? Errors);
}