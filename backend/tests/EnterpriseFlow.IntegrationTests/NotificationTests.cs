using System.Net.Http.Json;
using System.Text.Json;
using EnterpriseFlow.Application.Notifications;
using EnterpriseFlow.Domain.Notifications;
using EnterpriseFlow.Infrastructure.Messaging;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EnterpriseFlow.IntegrationTests;

[Collection("api")]
public class NotificationTests(ApiFixture fixture)
{
    // Own weeks in 2035, so these requests never overlap the ones from RequestWorkflowTests (2030).
    private static int _week;
    private static DateOnly NextStart() => new DateOnly(2035, 1, 1).AddDays(7 * Interlocked.Increment(ref _week));

    // ---------- who gets notified (US-28) ----------

    [Fact]
    public async Task Assignment_and_mention_notify_only_the_recipient_in_that_organization()
    {
        var mona = await fixture.GetAcmeMemberAsync();
        var title = UniqueName("Assigned to Mona");
        var task = await CreateTaskAsync(title, mona.UserId);
        (await fixture.SendAsync(HttpMethod.Post, $"/api/tasks/{task.Id}/comments", fixture.Acme.Token, fixture.Acme.OrganizationId,
            new { content = "@Mona have a look", mentionedUserIds = new[] { mona.UserId } })).EnsureSuccessStatusCode();

        var monas = await GetNotificationsAsync(mona.Company);
        Assert.Contains(monas.Items, n => n.Type == "TaskAssigned" && n.Subject == title && n.ActorName == "Dana");
        Assert.Contains(monas.Items, n => n.Type == "Mentioned" && n.Subject == title);

        Assert.DoesNotContain((await GetNotificationsAsync(fixture.Acme)).Items, n => n.Subject == title); // not Dana's
        Assert.DoesNotContain((await GetNotificationsAsync(fixture.Beta)).Items, n => n.Subject == title); // not another company
    }

    [Fact]
    public async Task Nobody_is_notified_about_their_own_action()
    {
        await fixture.EnsureInitializedAsync();
        var title = UniqueName("Dana's own task");

        await CreateTaskAsync(title, await GetUserIdAsync(fixture.Acme.Token));

        Assert.DoesNotContain((await GetNotificationsAsync(fixture.Acme)).Items, n => n.Subject == title);
    }

    // ---------- the transactional outbox (US-29) ----------

    [Fact]
    public async Task The_final_decision_notifies_the_employee_and_queues_exactly_one_email()
    {
        var mona = await MemberWithManagerAsync();
        var startedAt = DateTime.UtcNow;

        var request = await SubmitAsync(mona);
        var hrStep = await ReadAsync<RequestRow>(await ApproveAsync(request.Id, request.RowVersion));
        var approved = await ReadAsync<RequestRow>(await ApproveAsync(request.Id, hrStep.RowVersion));
        Assert.Equal("Approved", approved.State);

        Assert.Contains((await GetNotificationsAsync(mona.Company)).Items,
            n => n.Type == "RequestApproved" && n.Link == $"/requests/{request.Id}");

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var emails = await db.OutboxMessages
            .Where(m => m.CreatedAt >= startedAt && m.Payload.Contains(mona.Email))
            .ToListAsync();

        var email = Assert.Single(emails);              // one decision = one email
        Assert.Equal(OutboxStatus.Pending, email.Status); // saved, waiting for the worker
        Assert.Contains("was approved", email.Payload);
    }

    [Fact]
    public async Task The_worker_retries_with_growing_delays_and_never_sends_twice()
    {
        await fixture.EnsureInitializedAsync();
        var worker = fixture.Services.GetRequiredService<OutboxDispatcher>();
        var emails = fixture.Emails;

        emails.FailuresToSimulate = 0;
        await worker.DispatchDueAsync(CancellationToken.None); // first send whatever earlier tests left waiting

        var subject = UniqueName("Retry test");
        var id = await AddOutboxEmailAsync(subject);
        emails.FailuresToSimulate = 2; // the "email server" is down for the next 2 attempts

        await worker.DispatchDueAsync(CancellationToken.None);
        var first = await GetOutboxAsync(id);
        Assert.Equal(1, first.Attempts);
        Assert.Equal(OutboxStatus.Pending, first.Status);
        AssertWaits(first, TimeSpan.FromSeconds(10));

        await MakeDueNowAsync(id); // "time travel" instead of really waiting 10 seconds
        await worker.DispatchDueAsync(CancellationToken.None);
        var second = await GetOutboxAsync(id);
        Assert.Equal(2, second.Attempts);
        AssertWaits(second, TimeSpan.FromSeconds(30)); // longer than before

        await MakeDueNowAsync(id);
        await worker.DispatchDueAsync(CancellationToken.None); // the server is back
        var sent = await GetOutboxAsync(id);
        Assert.Equal(OutboxStatus.Processed, sent.Status);
        Assert.NotNull(sent.ProcessedAt);

        await worker.DispatchDueAsync(CancellationToken.None); // one more round: nothing is sent again
        Assert.Single(emails.Sent, e => e.Subject == subject);
    }

    // ---------- SignalR (US-28) ----------

    [Fact]
    public async Task A_connected_member_gets_a_push_and_a_non_member_hears_nothing()
    {
        var mona = await fixture.GetAcmeMemberAsync();
        var pushed = new TaskCompletionSource<ChangedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var outsiderHeard = new List<ChangedEvent>();

        await using var monaConnection = Connect(mona.Company.Token, fixture.Acme.OrganizationId);
        monaConnection.On<ChangedEvent>("changed", e =>
        {
            if (e.Kind == "notification") pushed.TrySetResult(e);
        });
        await monaConnection.StartAsync();

        // Ali is NOT a member of Acme: he asks to join Acme's groups anyway.
        await using var outsider = Connect(fixture.Beta.Token, fixture.Acme.OrganizationId);
        outsider.On<ChangedEvent>("changed", e =>
        {
            lock (outsiderHeard) outsiderHeard.Add(e);
        });
        try { await outsider.StartAsync(); }
        catch (Exception) { /* being refused straight away is fine too */ }

        await Task.Delay(TimeSpan.FromSeconds(1)); // let the hub finish putting connections into their groups
        await CreateTaskAsync(UniqueName("Live push"), mona.UserId);

        var received = await pushed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("notification", received.Kind);

        await Task.Delay(TimeSpan.FromSeconds(1));
        lock (outsiderHeard) Assert.Empty(outsiderHeard); // Acme's events never reached Ali
    }

    // ---------- helpers ----------

    private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}";

    // A real SignalR client, talking to the in-memory test server.
    private HubConnection Connect(string token, Guid organizationId) =>
        new HubConnectionBuilder()
            .WithUrl($"{fixture.Server.BaseAddress}hubs/notifications?organizationId={organizationId}", options =>
            {
                options.HttpMessageHandlerFactory = _ => fixture.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling; // the in-memory server has no real sockets
                options.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();

    private async Task<IdRow> CreateTaskAsync(string title, Guid assigneeId)
    {
        var project = await ReadAsync<IdRow>(await fixture.SendAsync(HttpMethod.Post, "/api/projects",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { name = UniqueName("Notify") }));
        return await ReadAsync<IdRow>(await fixture.SendAsync(HttpMethod.Post, "/api/tasks",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { projectId = project.Id, title, assigneeId }));
    }

    private async Task<NotificationList> GetNotificationsAsync(TestCompany company) =>
        await ReadAsync<NotificationList>(await fixture.SendAsync(HttpMethod.Get, "/api/notifications", company.Token, company.OrganizationId));

    private async Task<TestMember> MemberWithManagerAsync()
    {
        var member = await fixture.GetAcmeMemberAsync();
        var members = await ReadAsync<List<MemberRow>>(await fixture.SendAsync(HttpMethod.Get, "/api/members",
            fixture.Acme.Token, fixture.Acme.OrganizationId));
        var memberId = members.Single(m => m.UserId == member.UserId).MemberId;
        (await fixture.SendAsync(HttpMethod.Patch, $"/api/members/{memberId}/manager", fixture.Acme.Token, fixture.Acme.OrganizationId,
            new { managerUserId = await GetUserIdAsync(fixture.Acme.Token) })).EnsureSuccessStatusCode();
        return member;
    }

    private async Task<RequestRow> SubmitAsync(TestMember member)
    {
        var start = NextStart();
        return await ReadAsync<RequestRow>(await fixture.SendAsync(HttpMethod.Post, "/api/requests",
            member.Company.Token, member.Company.OrganizationId,
            new { type = "Annual", startDate = start, endDate = start.AddDays(2), reason = "Holiday", submit = true }));
    }

    private Task<HttpResponseMessage> ApproveAsync(Guid id, string rowVersion) =>
        fixture.SendAsync(HttpMethod.Post, $"/api/requests/{id}/approve", fixture.Acme.Token, fixture.Acme.OrganizationId, new { rowVersion });

    private async Task<Guid> AddOutboxEmailAsync(string subject)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var payload = JsonSerializer.Serialize(new EmailMessage("someone@acme.test", subject, "Hello"),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var message = OutboxMessage.Create(fixture.Acme.OrganizationId, OutboxMessage.EmailType, payload, DateTime.UtcNow);
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync();
        return message.Id;
    }

    private async Task<OutboxMessage> GetOutboxAsync(Guid id)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == id);
    }

    private async Task MakeDueNowAsync(Guid id)
    {
        using var scope = fixture.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().OutboxMessages
            .Where(m => m.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.NextAttemptAt, DateTime.UtcNow.AddSeconds(-1)));
    }

    // The next try must be about "delay" from now (a few seconds of slack for the test itself).
    private static void AssertWaits(OutboxMessage message, TimeSpan delay)
    {
        var remaining = message.NextAttemptAt - DateTime.UtcNow;
        Assert.InRange(remaining, delay - TimeSpan.FromSeconds(5), delay);
    }

    private async Task<Guid> GetUserIdAsync(string token) =>
        (await ReadAsync<IdRow>(await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null))).Id;

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<T>())!;

    private sealed record IdRow(Guid Id);
    private sealed record MemberRow(Guid MemberId, Guid UserId);
    private sealed record RequestRow(Guid Id, string State, string RowVersion);
    private sealed record NotificationRow(Guid Id, string Type, string Subject, string Link, string? ActorName);
    private sealed record NotificationList(int UnreadCount, List<NotificationRow> Items);
    private sealed record ChangedEvent(string Kind, Guid Id, Guid? ParentId);
}