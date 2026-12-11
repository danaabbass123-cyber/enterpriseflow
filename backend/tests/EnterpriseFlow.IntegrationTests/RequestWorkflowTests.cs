using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace EnterpriseFlow.IntegrationTests;

[Collection("api")]
public class RequestWorkflowTests(ApiFixture fixture)
{
    // Every test gets its own week, so the "no overlapping dates" rule never trips between tests.
    private static int _week;
    private static DateOnly NextStart() => new DateOnly(2030, 1, 7).AddDays(7 * Interlocked.Increment(ref _week));

    // ---------- the whole flow (US-22, US-23, US-26, US-32) ----------

    [Fact]
    public async Task Full_approval_closes_the_request_records_the_timeline_and_is_audited()
    {
        var mona = await MemberWithManagerAsync();
        var request = await SubmitAsync(mona);
        Assert.Equal("ManagerReview", request.State);

        var hrStep = await ReadAsync<RequestRow>(await DecideAsync(fixture.Acme, request.Id, "approve", request.RowVersion));
        Assert.Equal("HrReview", hrStep.State);

        var approved = await ReadAsync<RequestRow>(await DecideAsync(fixture.Acme, request.Id, "approve", hrStep.RowVersion));
        Assert.Equal("Approved", approved.State);
        Assert.Null(approved.CurrentApproverId);
        Assert.NotNull(approved.ClosedAt);
        Assert.Equal(["Submit", "Approve", "Approve"], approved.Timeline.Select(t => t.Action));

        var audit = await ReadAsync<AuditPage>(await fixture.SendAsync(HttpMethod.Get, "/api/audit-logs?pageSize=100",
            fixture.Acme.Token, fixture.Acme.OrganizationId));
        Assert.Contains(audit.Items, a => a.EntityId == request.Id && a.Action == "LeaveRequest.Updated");
    }

    // ---------- Concept 6: two decisions at the SAME moment ----------

    [Fact]
    public async Task Two_approvals_sent_at_the_same_moment_exactly_one_succeeds()
    {
        var mona = await MemberWithManagerAsync();
        var request = await SubmitAsync(mona);

        // Both calls leave at the same time, with the same version: a real race, not one after the other.
        var calls = await Task.WhenAll(
            DecideAsync(fixture.Acme, request.Id, "approve", request.RowVersion),
            DecideAsync(fixture.Acme, request.Id, "approve", request.RowVersion));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], calls.Select(c => c.StatusCode).OrderBy(s => (int)s));

        var after = await GetRequestAsync(fixture.Acme, request.Id);
        Assert.Equal("HrReview", after.State);                                   // moved ONE step, not two
        Assert.Single(after.Timeline, t => t.Action == "Approve");               // only one approval recorded
    }

    [Fact]
    public async Task The_same_idempotency_key_sent_at_the_same_moment_creates_one_request()
    {
        var mona = await MemberWithManagerAsync();
        var start = NextStart();
        var key = Guid.NewGuid().ToString();

        var calls = await Task.WhenAll(
            CreateAsync(mona.Company, start, submit: false, key),
            CreateAsync(mona.Company, start, submit: false, key));

        Assert.All(calls, c => Assert.True(c.IsSuccessStatusCode, $"Got {(int)c.StatusCode}"));
        var first = await ReadAsync<RequestRow>(calls[0]);
        var second = await ReadAsync<RequestRow>(calls[1]);
        Assert.Equal(first.Id, second.Id);

        var mine = await ReadAsync<List<SummaryRow>>(await fixture.SendAsync(HttpMethod.Get, "/api/requests/mine",
            mona.Company.Token, mona.Company.OrganizationId));
        Assert.Single(mine, r => r.StartDate == start);
    }

    // ---------- Concept 7: who (403) and state (409) ----------

    [Fact]
    public async Task Wrong_person_gets_403_and_moves_not_allowed_from_the_state_get_409()
    {
        var mona = await MemberWithManagerAsync();
        var request = await SubmitAsync(mona);

        // A Member has no requests.approve (and nobody approves their own request).
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(mona.Company, request.Id, "approve", request.RowVersion)).StatusCode);

        // After submit the form is frozen: editing = 409.
        var edit = await fixture.SendAsync(HttpMethod.Patch, $"/api/requests/{request.Id}", mona.Company.Token, mona.Company.OrganizationId,
            new { rowVersion = request.RowVersion, type = "Annual", startDate = request.StartDate, endDate = request.EndDate, reason = "Changed" });
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal("invalid_state", (await edit.Content.ReadFromJsonAsync<Problem>())!.Code);

        var hrStep = await ReadAsync<RequestRow>(await DecideAsync(fixture.Acme, request.Id, "approve", request.RowVersion));
        var approved = await ReadAsync<RequestRow>(await DecideAsync(fixture.Acme, request.Id, "approve", hrStep.RowVersion));

        // Approved is final.
        var cancel = await fixture.SendAsync(HttpMethod.Post, $"/api/requests/{request.Id}/cancel", mona.Company.Token, mona.Company.OrganizationId,
            new { rowVersion = approved.RowVersion });
        Assert.Equal(HttpStatusCode.Conflict, cancel.StatusCode);

        // Nobody is the current approver anymore: "who" refuses first.
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(fixture.Acme, request.Id, "approve", approved.RowVersion)).StatusCode);
    }

    [Fact]
    public async Task Reject_and_return_need_a_reason_and_a_returned_request_can_be_fixed_and_resubmitted()
    {
        var mona = await MemberWithManagerAsync();
        var request = await SubmitAsync(mona);

        foreach (var action in new[] { "reject", "return" })
        {
            var response = await DecideAsync(fixture.Acme, request.Id, action, request.RowVersion);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.True((await response.Content.ReadFromJsonAsync<Problem>())!.Errors!.ContainsKey("reason"));
        }

        var returned = await ReadAsync<RequestRow>(await DecideAsync(fixture.Acme, request.Id, "return", request.RowVersion, "Please add details"));
        Assert.Equal("Returned", returned.State);

        var edited = await ReadAsync<RequestRow>(await fixture.SendAsync(HttpMethod.Patch, $"/api/requests/{request.Id}",
            mona.Company.Token, mona.Company.OrganizationId,
            new { rowVersion = returned.RowVersion, type = "Annual", startDate = request.StartDate, endDate = request.EndDate, reason = "Family wedding" }));
        var resubmitted = await ReadAsync<RequestRow>(await fixture.SendAsync(HttpMethod.Post, $"/api/requests/{request.Id}/submit",
            mona.Company.Token, mona.Company.OrganizationId, new { rowVersion = edited.RowVersion }));

        Assert.Equal("ManagerReview", resubmitted.State);
        Assert.Contains(resubmitted.Timeline, t => t.Action == "Return" && t.Reason == "Please add details");
    }

    // ---------- isolation and privacy ----------

    [Fact]
    public async Task Another_company_and_an_uninvolved_colleague_cannot_see_a_request()
    {
        var mona = await MemberWithManagerAsync();
        var monasRequest = await SubmitAsync(mona);

        // Beta (Ali is Owner there, with requests.approve) cannot read or decide on Acme's request.
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.SendAsync(HttpMethod.Get, $"/api/requests/{monasRequest.Id}",
            fixture.Beta.Token, fixture.Beta.OrganizationId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DecideAsync(fixture.Beta, monasRequest.Id, "approve", monasRequest.RowVersion)).StatusCode);

        // Dana's private draft: Mona is in the same company but not involved -> 404.
        var danasDraft = await ReadAsync<RequestRow>(await CreateAsync(fixture.Acme, NextStart(), submit: false));
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.SendAsync(HttpMethod.Get, $"/api/requests/{danasDraft.Id}",
            mona.Company.Token, mona.Company.OrganizationId)).StatusCode);
    }

    // ---------- submit rules (US-21) ----------

    [Fact]
    public async Task Submit_needs_a_manager_and_dates_that_do_not_overlap()
    {
        await fixture.EnsureInitializedAsync();

        // Dana (Owner) has no manager.
        var noManager = await CreateAsync(fixture.Acme, NextStart(), submit: true);
        Assert.Equal(HttpStatusCode.BadRequest, noManager.StatusCode);
        Assert.Equal("no_manager", (await noManager.Content.ReadFromJsonAsync<Problem>())!.Code);

        var mona = await MemberWithManagerAsync();
        var start = NextStart();
        (await CreateAsync(mona.Company, start, submit: true)).EnsureSuccessStatusCode();

        var overlapping = await CreateAsync(mona.Company, start.AddDays(1), submit: true);
        Assert.Equal(HttpStatusCode.BadRequest, overlapping.StatusCode);
        Assert.True((await overlapping.Content.ReadFromJsonAsync<Problem>())!.Errors!.ContainsKey("startDate"));
    }

    // ---------- workflow versions (US-27) ----------

    [Fact]
    public async Task A_new_workflow_version_does_not_change_requests_already_in_progress()
    {
        var mona = await MemberWithManagerAsync();
        var request = await SubmitAsync(mona);
        var startedOn = request.WorkflowVersion!.Value;

        var asMember = await fixture.SendAsync(HttpMethod.Post, "/api/workflows/leave/versions",
            mona.Company.Token, mona.Company.OrganizationId, new { hrApproverId = (Guid?)null });
        Assert.Equal(HttpStatusCode.Forbidden, asMember.StatusCode); // no workflows.manage

        var published = await ReadAsync<WorkflowRow>(await fixture.SendAsync(HttpMethod.Post, "/api/workflows/leave/versions",
            fixture.Acme.Token, fixture.Acme.OrganizationId, new { hrApproverId = await GetUserIdAsync(fixture.Acme.Token) }));
        Assert.True(published.Version > startedOn);

        Assert.Equal(startedOn, (await GetRequestAsync(mona.Company, request.Id)).WorkflowVersion);
    }

    // ---------- helpers ----------

    // The shared Acme Member, with Dana (Owner) as manager.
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

    private async Task<RequestRow> SubmitAsync(TestMember member) =>
        await ReadAsync<RequestRow>(await CreateAsync(member.Company, NextStart(), submit: true));

    // Builds the request by hand so we can add the Idempotency-Key header.
    private Task<HttpResponseMessage> CreateAsync(TestCompany company, DateOnly start, bool submit, string? idempotencyKey = null)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/api/requests")
        {
            Content = JsonContent.Create(new { type = "Annual", startDate = start, endDate = start.AddDays(2), reason = "Holiday", submit })
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", company.Token);
        message.Headers.Add("X-Organization-Id", company.OrganizationId.ToString());
        if (idempotencyKey is not null) message.Headers.Add("Idempotency-Key", idempotencyKey);
        return fixture.Client.SendAsync(message);
    }

    private Task<HttpResponseMessage> DecideAsync(TestCompany company, Guid id, string action, string rowVersion, string? reason = null) =>
        fixture.SendAsync(HttpMethod.Post, $"/api/requests/{id}/{action}", company.Token, company.OrganizationId, new { rowVersion, reason });

    private async Task<RequestRow> GetRequestAsync(TestCompany company, Guid id) =>
        await ReadAsync<RequestRow>(await fixture.SendAsync(HttpMethod.Get, $"/api/requests/{id}", company.Token, company.OrganizationId));

    private async Task<Guid> GetUserIdAsync(string token) =>
        (await ReadAsync<IdRow>(await fixture.SendAsync(HttpMethod.Get, "/api/me", token, null))).Id;

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<T>())!;

    private sealed record IdRow(Guid Id);
    private sealed record MemberRow(Guid MemberId, Guid UserId);
    private sealed record ActionRow(string Action, string FromState, string ToState, string? Reason);
    private sealed record RequestRow(Guid Id, string State, DateOnly StartDate, DateOnly EndDate, Guid? CurrentApproverId,
        int? WorkflowVersion, DateTime? ClosedAt, string RowVersion, List<ActionRow> Timeline);
    private sealed record SummaryRow(Guid Id, DateOnly StartDate);
    private sealed record WorkflowRow(int Version);
    private sealed record AuditRow(Guid EntityId, string Action);
    private sealed record AuditPage(List<AuditRow> Items);
    private sealed record Problem(string? Code, Dictionary<string, string[]>? Errors);
}