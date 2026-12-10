using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EnterpriseFlow.IntegrationTests;

[Collection("api")]
public class CommentAndHistoryTests(ApiFixture fixture)
{
    // ---------- Comments (US-18, US-33) ----------

    [Fact]
    public async Task Beta_cannot_comment_on_or_read_the_comments_of_an_Acme_task()
    {
        await fixture.EnsureInitializedAsync();
        var task = await CreateTaskAsync("Acme only");

        var comment = await fixture.SendAsync(HttpMethod.Post, $"/api/tasks/{task.Id}/comments",
            fixture.Beta.Token, fixture.Beta.OrganizationId, new { content = "Hello from Beta" });
        var read = await fixture.SendAsync(HttpMethod.Get, $"/api/tasks/{task.Id}/comments",
            fixture.Beta.Token, fixture.Beta.OrganizationId);

        Assert.Equal(HttpStatusCode.NotFound, comment.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
    }

    [Fact]
    public async Task Only_the_author_can_edit_a_comment_even_the_Owner_cannot()
    {
        var member = await fixture.GetAcmeMemberAsync();
        var task = await CreateTaskAsync("Discuss");
        var comment = await AddCommentAsync(member.Company, task.Id, "Done by Friday");

        var byOwner = await fixture.SendAsync(HttpMethod.Patch, $"/api/comments/{comment.Id}",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { content = "Done by Monday" });
        var byAuthor = await fixture.SendAsync(HttpMethod.Patch, $"/api/comments/{comment.Id}",
            member.Company.Token, member.Company.OrganizationId, new { content = "Done by Thursday" });

        Assert.Equal(HttpStatusCode.Forbidden, byOwner.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byAuthor.StatusCode);
        var edited = (await byAuthor.Content.ReadFromJsonAsync<CommentRow>())!;
        Assert.Equal("Done by Thursday", edited.Content);
        Assert.NotNull(edited.EditedAt); // the UI shows "(edited)"
    }

    [Fact]
    public async Task Mentions_must_be_members_of_the_same_organization()
    {
        var member = await fixture.GetAcmeMemberAsync();
        var task = await CreateTaskAsync("Mentions");
        var aliInBeta = await GetUserIdAsync(fixture.Beta.Token);

        var stranger = await fixture.SendAsync(HttpMethod.Post, $"/api/tasks/{task.Id}/comments",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { content = "@Ali look", mentionedUserIds = new[] { aliInBeta } });
        var colleague = await fixture.SendAsync(HttpMethod.Post, $"/api/tasks/{task.Id}/comments",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { content = "@Mona look", mentionedUserIds = new[] { member.UserId } });

        Assert.Equal(HttpStatusCode.BadRequest, stranger.StatusCode);
        Assert.True((await stranger.Content.ReadFromJsonAsync<Problem>())!.Errors!.ContainsKey("mentionedUserIds"));

        Assert.Equal(HttpStatusCode.Created, colleague.StatusCode);
        var saved = (await colleague.Content.ReadFromJsonAsync<CommentRow>())!;
        Assert.Contains(saved.Mentions, m => m.UserId == member.UserId);
    }

    // ---------- Task history (US-20) ----------

    [Fact]
    public async Task Every_task_change_is_recorded_with_who_field_old_and_new_value()
    {
        await fixture.EnsureInitializedAsync();
        var task = await CreateTaskAsync("Write the guide");

        (await fixture.SendAsync(HttpMethod.Patch, $"/api/tasks/{task.Id}", fixture.Acme.Token, fixture.Acme.OrganizationId,
            new { rowVersion = task.RowVersion, title = task.Title, status = "InProgress", priority = "High" }))
            .EnsureSuccessStatusCode();

        var history = await GetHistoryAsync(task.Id);

        Assert.Contains(history, h => h.Kind == "Created" && h.NewValue == "Write the guide");
        Assert.Contains(history, h => h.Field == "Priority" && h.OldValue == "Medium" && h.NewValue == "High");
        Assert.Contains(history, h => h.Field == "Status" && h.OldValue == "Todo" && h.NewValue == "InProgress");
        Assert.All(history, h => Assert.Equal("Dana", h.UserName)); // WHO did it
    }

    [Fact]
    public async Task Editing_a_comment_keeps_the_old_text_in_the_history()
    {
        await fixture.EnsureInitializedAsync();
        var task = await CreateTaskAsync("Deadline");
        var comment = await AddCommentAsync(fixture.Acme, task.Id, "Deadline is Friday");

        (await fixture.SendAsync(HttpMethod.Patch, $"/api/comments/{comment.Id}", fixture.Acme.Token, fixture.Acme.OrganizationId,
            new { content = "Deadline is Thursday" })).EnsureSuccessStatusCode();

        var history = await GetHistoryAsync(task.Id);
        Assert.Contains(history, h => h.Kind == "CommentEdited" && h.OldValue == "Deadline is Friday" && h.NewValue == "Deadline is Thursday");
    }

    // ---------- Audit log (US-32) ----------

    [Fact]
    public async Task Invitations_are_audited_without_secrets_and_only_audit_view_can_read_the_log()
    {
        var member = await fixture.GetAcmeMemberAsync();

        var invite = await (await fixture.SendAsync(HttpMethod.Post, $"/api/organizations/{fixture.Acme.OrganizationId}/invites",
                fixture.Acme.Token, fixture.Acme.OrganizationId,
                new { email = $"new-{Guid.NewGuid():N}@acme.test", roleId = BuiltInRoles.MemberId }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<InviteRow>();

        var log = await (await fixture.SendAsync(HttpMethod.Get, "/api/audit-logs?pageSize=100",
                fixture.Acme.Token, fixture.Acme.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<AuditPage>();

        var entry = Assert.Single(log!.Items, a => a.EntityId == invite!.InvitationId);
        Assert.Equal("Invitation.Created", entry.Action);
        Assert.Equal("Dana", entry.UserName);
        Assert.DoesNotContain("hash", entry.Changes.GetRawText(), StringComparison.OrdinalIgnoreCase); // no secrets

        var asMember = await fixture.SendAsync(HttpMethod.Get, "/api/audit-logs", member.Company.Token, member.Company.OrganizationId);
        Assert.Equal(HttpStatusCode.Forbidden, asMember.StatusCode);
    }

    [Fact]
    public async Task Audit_entries_cannot_be_changed_or_deleted_even_directly_in_the_database()
    {
        await fixture.EnsureInitializedAsync();

        // Try to CHANGE an audit entry.
        using (var scope = CreateAcmeScope(out var db))
        {
            var entry = await db.AuditLogs.FirstAsync();
            db.Entry(entry).State = EntityState.Modified;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        // Try to DELETE an audit entry, then check it is still there.
        Guid entryId;
        using (var scope = CreateAcmeScope(out var db))
        {
            var entry = await db.AuditLogs.FirstAsync();
            entryId = entry.Id;
            db.AuditLogs.Remove(entry);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        using (var scope = CreateAcmeScope(out var db))
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Id == entryId));
    }

    // ---------- helpers ----------

    private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    // A database scope "inside Acme", like the tenant middleware would set it up.
    private IServiceScope CreateAcmeScope(out AppDbContext db)
    {
        var scope = fixture.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<TenantContext>()
            .Set(new MembershipInfo(fixture.Acme.OrganizationId, BuiltInRoles.OwnerId, []));
        db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return scope;
    }

    private async Task<TaskRow> CreateTaskAsync(string title)
    {
        var project = await (await fixture.SendAsync(HttpMethod.Post, "/api/projects", fixture.Acme.Token, fixture.Acme.OrganizationId,
                new { name = UniqueName("History") }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>();
        return (await (await fixture.SendAsync(HttpMethod.Post, "/api/tasks", fixture.Acme.Token, fixture.Acme.OrganizationId,
                new { projectId = project!.Id, title }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<TaskRow>())!;
    }

    private async Task<CommentRow> AddCommentAsync(TestCompany company, Guid taskId, string content) =>
        (await (await fixture.SendAsync(HttpMethod.Post, $"/api/tasks/{taskId}/comments", company.Token, company.OrganizationId,
                new { content }))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<CommentRow>())!;

    private async Task<List<HistoryRow>> GetHistoryAsync(Guid taskId) =>
        (await (await fixture.SendAsync(HttpMethod.Get, $"/api/tasks/{taskId}/history", fixture.Acme.Token, fixture.Acme.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<List<HistoryRow>>())!;

    private async Task<Guid> GetUserIdAsync(string token) =>
        (await (await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

    private sealed record IdRow(Guid Id);
    private sealed record TaskRow(Guid Id, string Title, string RowVersion);
    private sealed record MentionRow(Guid UserId, string DisplayName);
    private sealed record CommentRow(Guid Id, string Content, DateTime? EditedAt, List<MentionRow> Mentions);
    private sealed record HistoryRow(string Kind, string? Field, string? OldValue, string? NewValue, string? UserName);
    private sealed record InviteRow(Guid InvitationId);
    private sealed record AuditRow(Guid Id, string Action, Guid EntityId, string? UserName, JsonElement Changes);
    private sealed record AuditPage(List<AuditRow> Items, int TotalCount);
    private sealed record Problem(string? Code, Dictionary<string, string[]>? Errors);
}