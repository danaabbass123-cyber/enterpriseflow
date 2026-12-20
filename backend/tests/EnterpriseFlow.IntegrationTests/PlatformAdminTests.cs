using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EnterpriseFlow.IntegrationTests;

[Collection("api")]
public class PlatformAdminTests(ApiFixture fixture)
{
    private const string Reason = "Integration test";

    // ---------- the platform world: only platform admins ----------

    [Fact]
    public async Task Every_platform_address_is_403_for_a_normal_user_even_a_company_owner()
    {
        await fixture.EnsureInitializedAsync();
        var owner = fixture.Beta; // Ali: Owner of Beta, but NOT a platform admin

        var responses = new[]
        {
            await fixture.SendAsync(HttpMethod.Get, "/api/platform/me", owner.Token, null),
            await fixture.SendAsync(HttpMethod.Get, "/api/platform/organizations", owner.Token, null),
            await fixture.SendAsync(HttpMethod.Get, "/api/platform/users", owner.Token, null),
            await fixture.SendAsync(HttpMethod.Get, "/api/platform/health", owner.Token, null),
            await fixture.SendAsync(HttpMethod.Get, "/api/platform/audit", owner.Token, null),
            await fixture.SendAsync(HttpMethod.Post, $"/api/platform/organizations/{fixture.Acme.OrganizationId}/suspend",
                owner.Token, null, new { reason = Reason }),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
    }

    [Fact]
    public async Task A_platform_admin_sees_companies_as_numbers_but_cannot_open_their_data()
    {
        var admin = await PlatformAdminAsync();
        var secretName = UniqueName("Beta secret project");
        (await fixture.SendAsync(HttpMethod.Post, "/api/projects", fixture.Beta.Token, fixture.Beta.OrganizationId,
            new { name = secretName })).EnsureSuccessStatusCode();

        var list = await fixture.SendAsync(HttpMethod.Get, "/api/platform/organizations", admin.Token, null);
        var text = await list.EnsureSuccessStatusCode().Content.ReadAsStringAsync();
        var organizations = (await list.Content.ReadFromJsonAsync<List<PlatformOrganizationRow>>())!;

        var beta = Assert.Single(organizations, o => o.Id == fixture.Beta.OrganizationId);
        Assert.True(beta.ProjectCount >= 1);         // numbers: yes
        Assert.DoesNotContain(secretName, text);      // content: never

        // The two worlds: the platform flag opens /api/platform, NOT a company's data.
        var projects = await fixture.SendAsync(HttpMethod.Get, "/api/projects", admin.Token, fixture.Beta.OrganizationId);
        Assert.Equal(HttpStatusCode.NotFound, projects.StatusCode);
    }

    // ---------- suspension: blocked everywhere, restored completely ----------

    [Fact]
    public async Task Suspending_a_company_blocks_every_company_request_and_reactivating_restores_it()
    {
        var admin = await PlatformAdminAsync();
        var beta = fixture.Beta;
        var attachmentId = await UploadAttachmentAsync(beta);

        var withoutReason = await fixture.SendAsync(HttpMethod.Post, SuspendUrl(beta), admin.Token, null, new { reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, withoutReason.StatusCode);

        try
        {
            (await fixture.SendAsync(HttpMethod.Post, SuspendUrl(beta), admin.Token, null, new { reason = Reason }))
                .EnsureSuccessStatusCode();

            var projects = await fixture.SendAsync(HttpMethod.Get, "/api/projects", beta.Token, beta.OrganizationId);
            var report = await fixture.SendAsync(HttpMethod.Get, "/api/reports/overview", beta.Token, beta.OrganizationId);
            var download = await fixture.SendAsync(HttpMethod.Get, $"/api/attachments/{attachmentId}/download", beta.Token, beta.OrganizationId);
            var acme = await fixture.SendAsync(HttpMethod.Get, "/api/projects", fixture.Acme.Token, fixture.Acme.OrganizationId);

            Assert.Equal(HttpStatusCode.Forbidden, projects.StatusCode);
            Assert.Equal("organization_suspended", (await projects.Content.ReadFromJsonAsync<Problem>())!.Code);
            Assert.Equal(HttpStatusCode.Forbidden, report.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, download.StatusCode); // files too
            Assert.Equal(HttpStatusCode.OK, acme.StatusCode);              // only Beta is suspended
        }
        finally
        {
            // ALWAYS put Beta back: every other test shares this database.
            await fixture.SendAsync(HttpMethod.Post, $"/api/platform/organizations/{beta.OrganizationId}/reactivate",
                admin.Token, null, new { reason = Reason });
        }

        var after = await fixture.SendAsync(HttpMethod.Get, $"/api/attachments/{attachmentId}/download", beta.Token, beta.OrganizationId);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode); // nothing was deleted

        // Audited twice: in the platform log (with the reason) AND in Beta's own audit log.
        var platformLog = (await (await fixture.SendAsync(HttpMethod.Get, "/api/platform/audit", admin.Token, null))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<List<PlatformAuditRow>>())!;
        Assert.Contains(platformLog, a => a.Action == "Organization.Suspended" && a.Reason == Reason);

        var betaLog = (await (await fixture.SendAsync(HttpMethod.Get, "/api/audit-logs?pageSize=100", beta.Token, beta.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<AuditPage>())!;
        Assert.Contains(betaLog.Items, a => a.EntityType == "Organization" && a.Action == "Organization.Updated");
    }

    // ---------- users ----------

    [Fact]
    public async Task Disabling_a_user_revokes_their_sessions_and_blocks_login()
    {
        var admin = await PlatformAdminAsync();
        var mona = await fixture.GetAcmeMemberAsync();

        var self = await fixture.SendAsync(HttpMethod.Post, $"/api/platform/users/{await GetUserIdAsync(admin.Token)}/disable",
            admin.Token, null, new { reason = Reason });
        Assert.Equal(HttpStatusCode.BadRequest, self.StatusCode); // you cannot disable yourself

        try
        {
            (await fixture.SendAsync(HttpMethod.Post, $"/api/platform/users/{mona.UserId}/disable", admin.Token, null, new { reason = Reason }))
                .EnsureSuccessStatusCode();

            using (var scope = fixture.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var tokens = await db.RefreshTokens.Where(t => t.UserId == mona.UserId).ToListAsync();
                Assert.DoesNotContain(tokens, t => t.IsActive(DateTime.UtcNow)); // signed out everywhere
            }

            var login = await fixture.Client.PostAsJsonAsync("/api/auth/login", new { email = mona.Email, password = "Secret12345" });
            Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
        }
        finally
        {
            await fixture.SendAsync(HttpMethod.Post, $"/api/platform/users/{mona.UserId}/enable", admin.Token, null, new { reason = Reason });
        }
    }

    [Fact]
    public async Task Unlock_ends_a_lockout_and_unlocking_twice_is_a_conflict()
    {
        var admin = await PlatformAdminAsync();
        var mona = await fixture.GetAcmeMemberAsync();

        // Lock Mona directly (5 failures): 5 real logins would use up the shared login rate limit.
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == mona.UserId);
            for (var i = 0; i < 5; i++) user.RecordFailedLogin(DateTime.UtcNow);
            await db.SaveChangesAsync();
        }

        var unlock = await fixture.SendAsync(HttpMethod.Post, $"/api/platform/users/{mona.UserId}/unlock", admin.Token, null, new { reason = Reason });
        var again = await fixture.SendAsync(HttpMethod.Post, $"/api/platform/users/{mona.UserId}/unlock", admin.Token, null, new { reason = Reason });

        Assert.Equal(HttpStatusCode.NoContent, unlock.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == mona.UserId);
            Assert.False(user.IsLockedOut(DateTime.UtcNow));
        }
    }

    // ---------- the organization admin overview (company world) ----------

    [Fact]
    public async Task Admin_overview_shows_only_the_own_company_counts_invitations_and_needs_org_manage()
    {
        var mona = await fixture.GetAcmeMemberAsync();
        var before = await GetOverviewAsync(fixture.Acme);

        (await fixture.SendAsync(HttpMethod.Post, $"/api/organizations/{fixture.Acme.OrganizationId}/invites",
                fixture.Acme.Token, fixture.Acme.OrganizationId,
                new { email = $"new-{Guid.NewGuid():N}@acme.test", roleId = BuiltInRoles.MemberId }))
            .EnsureSuccessStatusCode();

        var after = await GetOverviewAsync(fixture.Acme);
        var beta = await GetOverviewAsync(fixture.Beta);
        var asMember = await fixture.SendAsync(HttpMethod.Get, "/api/admin/overview", mona.Company.Token, mona.Company.OrganizationId);

        Assert.Equal("Acme Corp", after.OrganizationName);
        Assert.Equal(before.PendingInvitations + 1, after.PendingInvitations);
        Assert.True(after.ActiveMembers >= 2);
        Assert.Equal("Beta Ltd", beta.OrganizationName);              // Beta's numbers, never Acme's
        Assert.Equal(HttpStatusCode.Forbidden, asMember.StatusCode);  // a Member has no org.manage
    }

    // ---------- helpers ----------

    private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    private static string SuspendUrl(TestCompany company) => $"/api/platform/organizations/{company.OrganizationId}/suspend";

    // Like the server command: there is no endpoint for this, on purpose. Dana (Owner of Acme) becomes platform admin.
    private async Task<TestCompany> PlatformAdminAsync()
    {
        await fixture.EnsureInitializedAsync();
        var userId = await GetUserIdAsync(fixture.Acme.Token);
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        if (!user.IsPlatformAdmin)
        {
            user.MakePlatformAdmin();
            await db.SaveChangesAsync();
        }
        return fixture.Acme;
    }

    private async Task<Guid> UploadAttachmentAsync(TestCompany company)
    {
        var project = (await (await fixture.SendAsync(HttpMethod.Post, "/api/projects", company.Token, company.OrganizationId,
            new { name = UniqueName("Files") })).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!;
        var task = (await (await fixture.SendAsync(HttpMethod.Post, "/api/tasks", company.Token, company.OrganizationId,
            new { projectId = project.Id, title = "With a file" })).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!;

        var file = new ByteArrayContent("%PDF-1.4\n%%EOF\n"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        using var form = new MultipartFormDataContent { { file, "file", "plan.pdf" } };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/tasks/{task.Id}/attachments") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", company.Token);
        request.Headers.Add("X-Organization-Id", company.OrganizationId.ToString());

        return (await (await fixture.Client.SendAsync(request)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;
    }

    private async Task<OverviewRow> GetOverviewAsync(TestCompany company) =>
        (await (await fixture.SendAsync(HttpMethod.Get, "/api/admin/overview", company.Token, company.OrganizationId))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<OverviewRow>())!;

    private async Task<Guid> GetUserIdAsync(string token) =>
        (await (await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<IdRow>())!.Id;

    private sealed record IdRow(Guid Id);
    private sealed record PlatformOrganizationRow(Guid Id, string Name, int MemberCount, int ProjectCount, bool IsSuspended);
    private sealed record PlatformAuditRow(string Action, string TargetName, string Reason);
    private sealed record AuditRow(string Action, string EntityType);
    private sealed record AuditPage(List<AuditRow> Items);
    private sealed record OverviewRow(string OrganizationName, int ActiveMembers, int PendingInvitations);
    private sealed record Problem(string? Code);
}