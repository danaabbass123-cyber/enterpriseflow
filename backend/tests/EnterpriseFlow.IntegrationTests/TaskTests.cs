using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseFlow.Domain.Organizations;

namespace EnterpriseFlow.IntegrationTests;

[Collection("api")]
public class TaskTests(ApiFixture fixture)
{
    // One Member in Acme, created once and shared by the tests that need it
    // (a new user per test would quickly hit the 10-per-minute limit on /api/auth).
    private static TestMember? _acmeMember;
    private static readonly SemaphoreSlim MemberLock = new(1, 1);

    // ---------- Concept 6: optimistic concurrency ----------

    [Fact]
    public async Task Second_save_with_the_same_version_returns_409_and_overwrites_nothing()
    {
        await fixture.EnsureInitializedAsync();
        var projectId = await CreateProjectAsync(fixture.Acme);
        var task = await CreateTaskAsync(fixture.Acme, projectId, "Original title");

        // Two people opened the task: both hold the SAME version ("task").
        var first = await UpdateAsync(fixture.Acme, task with { Title = "First save" });
        var second = await UpdateAsync(fixture.Acme, task with { Title = "Second save" });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("concurrency_conflict", (await second.Content.ReadFromJsonAsync<Problem>())!.Code);

        // The first save was NOT overwritten.
        Assert.Equal("First save", (await GetTaskAsync(fixture.Acme, task.Id)).Title);
    }

    [Fact]
    public async Task After_reloading_the_retry_succeeds_and_both_changes_are_kept()
    {
        await fixture.EnsureInitializedAsync();
        var projectId = await CreateProjectAsync(fixture.Acme);
        var task = await CreateTaskAsync(fixture.Acme, projectId, "Write the login page");

        (await UpdateAsync(fixture.Acme, task with { Status = "InProgress" })).EnsureSuccessStatusCode();
        var stale = await UpdateAsync(fixture.Acme, task with { Title = "Write the sign-in page" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        // Reload = get the latest version, then retry the same change.
        var latest = await GetTaskAsync(fixture.Acme, task.Id);
        var retry = await UpdateAsync(fixture.Acme, latest with { Title = "Write the sign-in page" });

        var saved = (await retry.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TaskRow>())!;
        Assert.Equal("Write the sign-in page", saved.Title);   // the retry's change
        Assert.Equal("InProgress", saved.Status);              // the first person's change survived
        Assert.NotEqual(task.RowVersion, saved.RowVersion);    // SQL Server stamped new versions
    }

    // ---------- Concept 3: the resource rule ----------

    [Fact]
    public async Task Member_cannot_update_a_task_that_is_not_assigned_to_them()
    {
        await fixture.EnsureInitializedAsync();
        var member = await GetAcmeMemberAsync();
        var projectId = await CreateProjectAsync(fixture.Acme);
        var task = await CreateTaskAsync(fixture.Acme, projectId, "Not yours");

        var response = await UpdateAsync(member.Company, task with { Status = "Done" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("Todo", (await GetTaskAsync(fixture.Acme, task.Id)).Status);
    }

    [Fact]
    public async Task Member_can_move_their_own_task_but_cannot_reassign_it()
    {
        await fixture.EnsureInitializedAsync();
        var member = await GetAcmeMemberAsync();
        var projectId = await CreateProjectAsync(fixture.Acme);
        var task = await CreateTaskAsync(fixture.Acme, projectId, "Yours", member.UserId);

        var move = await UpdateAsync(member.Company, task with { Status = "InProgress" });
        Assert.Equal(HttpStatusCode.OK, move.StatusCode);

        var moved = (await move.Content.ReadFromJsonAsync<TaskRow>())!;
        var reassign = await UpdateAsync(member.Company, moved with { AssigneeId = null });
        Assert.Equal(HttpStatusCode.Forbidden, reassign.StatusCode);
        Assert.Equal(member.UserId, (await GetTaskAsync(fixture.Acme, task.Id)).AssigneeId);
    }

    // ---------- Concept 1: tenant isolation ----------

    [Fact]
    public async Task Beta_cannot_read_or_update_an_Acme_task_and_nothing_changes()
    {
        await fixture.EnsureInitializedAsync();
        var projectId = await CreateProjectAsync(fixture.Acme);
        var task = await CreateTaskAsync(fixture.Acme, projectId, "Acme secret task");

        var read = await fixture.SendAsync(HttpMethod.Get, $"/api/tasks/{task.Id}", fixture.Beta.Token, fixture.Beta.OrganizationId);
        var update = await UpdateAsync(fixture.Beta, task with { Title = "Hacked" });

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal("Acme secret task", (await GetTaskAsync(fixture.Acme, task.Id)).Title);
    }

    [Fact]
    public async Task Board_of_another_organizations_project_returns_404()
    {
        await fixture.EnsureInitializedAsync();
        var projectId = await CreateProjectAsync(fixture.Acme);
        var task = await CreateTaskAsync(fixture.Acme, projectId, "On the board");

        var asBeta = await fixture.SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/tasks", fixture.Beta.Token, fixture.Beta.OrganizationId);
        var asAcme = await fixture.SendAsync(HttpMethod.Get, $"/api/projects/{projectId}/tasks", fixture.Acme.Token, fixture.Acme.OrganizationId);

        Assert.Equal(HttpStatusCode.NotFound, asBeta.StatusCode);
        var board = (await asAcme.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<List<TaskRow>>())!;
        Assert.Contains(board, t => t.Id == task.Id);
    }

    [Fact]
    public async Task Assignee_from_another_organization_returns_400_with_a_field_error()
    {
        await fixture.EnsureInitializedAsync();
        var projectId = await CreateProjectAsync(fixture.Acme);
        var aliInBeta = await GetUserIdAsync(fixture.Beta.Token);

        var response = await fixture.SendAsync(HttpMethod.Post, "/api/tasks", fixture.Acme.Token, fixture.Acme.OrganizationId,
            new { projectId, title = "Give it to a stranger", assigneeId = aliInBeta });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<Problem>())!.Errors!.ContainsKey("assigneeId"));
    }

    // ---------- helpers ----------

    private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    private async Task<Guid> CreateProjectAsync(TestCompany company)
    {
        var response = await fixture.SendAsync(HttpMethod.Post, "/api/projects", company.Token, company.OrganizationId,
            new { name = UniqueName("Tasks") });
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;
    }

    private async Task<TaskRow> CreateTaskAsync(TestCompany company, Guid projectId, string title, Guid? assigneeId = null)
    {
        var response = await fixture.SendAsync(HttpMethod.Post, "/api/tasks", company.Token, company.OrganizationId,
            new { projectId, title, assigneeId });
        return (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TaskRow>())!;
    }

    private async Task<TaskRow> GetTaskAsync(TestCompany company, Guid id) =>
        (await (await fixture.SendAsync(HttpMethod.Get, $"/api/tasks/{id}", company.Token, company.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TaskRow>())!;

    // Sends the WHOLE task the person read (including its RowVersion), exactly like the board will.
    private Task<HttpResponseMessage> UpdateAsync(TestCompany company, TaskRow t) =>
        fixture.SendAsync(HttpMethod.Patch, $"/api/tasks/{t.Id}", company.Token, company.OrganizationId,
            new { rowVersion = t.RowVersion, title = t.Title, description = t.Description, status = t.Status,
                  priority = t.Priority, assigneeId = t.AssigneeId, dueDate = t.DueDate });

    private async Task<Guid> GetUserIdAsync(string token) =>
        (await (await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

    // Creates a Member in Acme through the REAL invite flow: invite -> register -> sign in -> accept.
    private async Task<TestMember> GetAcmeMemberAsync()
    {
        await MemberLock.WaitAsync();
        try
        {
            if (_acmeMember is not null) return _acmeMember;

            var email = $"member-{Guid.NewGuid():N}@acme.test";
            const string password = "Secret12345";

            var invite = await (await fixture.SendAsync(HttpMethod.Post, $"/api/organizations/{fixture.Acme.OrganizationId}/invites",
                    fixture.Acme.Token, fixture.Acme.OrganizationId, new { email, roleId = BuiltInRoles.MemberId }))
                .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<Dictionary<string, JsonElement>>();
            var inviteToken = invite!.First(p => p.Key.EndsWith("token", StringComparison.OrdinalIgnoreCase)).Value.GetString()!;

            (await fixture.Client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName = "Mona Member" }))
                .EnsureSuccessStatusCode();
            var login = await (await fixture.Client.PostAsJsonAsync("/api/auth/login", new { email, password }))
                .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TokenRow>();

            (await fixture.SendAsync(HttpMethod.Post, $"/api/invites/{Uri.EscapeDataString(inviteToken)}/accept", login!.AccessToken, null))
                .EnsureSuccessStatusCode();

            _acmeMember = new TestMember(new TestCompany(login.AccessToken, fixture.Acme.OrganizationId),
                await GetUserIdAsync(login.AccessToken));
            return _acmeMember;
        }
        finally
        {
            MemberLock.Release();
        }
    }

    private sealed record TestMember(TestCompany Company, Guid UserId);
    private sealed record IdRow(Guid Id);
    private sealed record TokenRow(string AccessToken);
    private sealed record TaskRow(Guid Id, Guid ProjectId, string Title, string? Description, string Status,
        string Priority, Guid? AssigneeId, DateOnly? DueDate, int SortOrder, string RowVersion);
    private sealed record Problem(string? Code, Dictionary<string, string[]>? Errors);
}