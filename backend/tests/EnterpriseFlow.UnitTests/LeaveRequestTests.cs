using EnterpriseFlow.Domain.Common;
using EnterpriseFlow.Domain.Requests;

namespace EnterpriseFlow.UnitTests;

// Unit tests: the state machine alone. No database, no HTTP: each test runs in about a millisecond.
public class LeaveRequestTests
{
    private static readonly Guid Org = Guid.NewGuid();
    private static readonly Guid Employee = Guid.NewGuid();
    private static readonly Guid Manager = Guid.NewGuid();
    private static readonly Guid Hr = Guid.NewGuid();
    private static readonly Guid Workflow = Guid.NewGuid();
    private static readonly DateTime Now = new(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);

    private static LeaveRequest Draft() =>
        LeaveRequest.CreateDraft(Org, Employee, LeaveType.Annual,
            new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 24), "Family visit", null, Now);

    private static LeaveRequest Submitted()
    {
        var request = Draft();
        request.Submit(Employee, Manager, Workflow, Now);
        return request;
    }

    [Fact]
    public void Happy_path_goes_through_manager_then_HR_and_records_every_step()
    {
        var request = Submitted();
        Assert.Equal(RequestState.ManagerReview, request.State);
        Assert.Equal(Manager, request.CurrentApproverId);

        request.Approve(Manager, Hr, Now);
        Assert.Equal(RequestState.HrReview, request.State);
        Assert.Equal(Hr, request.CurrentApproverId);

        request.Approve(Hr, null, Now);
        Assert.Equal(RequestState.Approved, request.State);
        Assert.Null(request.CurrentApproverId);
        Assert.NotNull(request.ClosedAt);

        Assert.Equal([RequestAction.Submit, RequestAction.Approve, RequestAction.Approve],
            request.Actions.Select(a => a.Action));
    }

    [Fact]
    public void Final_states_allow_no_move_at_all()
    {
        var approved = Submitted();
        approved.Approve(Manager, Hr, Now);
        approved.Approve(Hr, null, Now);

        var rejected = Submitted();
        rejected.Reject(Manager, "No cover that week", Now);

        var cancelled = Submitted();
        cancelled.Cancel(Employee, Now);

        foreach (var request in new[] { approved, rejected, cancelled })
        foreach (var action in Enum.GetValues<RequestAction>())
            Assert.False(request.CanDo(action), $"{request.State} must not allow {action}");
    }

    [Fact]
    public void Approving_a_rejected_request_is_refused_even_by_its_former_approver()
    {
        var request = Submitted();
        request.Reject(Manager, "No cover that week", Now);

        Assert.Throws<DomainException>(() => request.Approve(Manager, Hr, Now));
        Assert.Equal(RequestState.Rejected, request.State);
    }

    [Fact]
    public void Reject_and_return_need_a_reason()
    {
        Assert.Throws<DomainException>(() => Submitted().Reject(Manager, "  ", Now));
        Assert.Throws<DomainException>(() => Submitted().Return(Manager, null, Now));
    }

    [Fact]
    public void A_returned_request_can_be_edited_and_submitted_again()
    {
        var request = Submitted();
        request.Return(Manager, "Please add the return date", Now);
        Assert.Equal(RequestState.Returned, request.State);
        Assert.True(request.IsEditable);

        request.UpdateDetails(LeaveType.Annual, new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 26), "Family visit", Now);
        request.Submit(Employee, Manager, Workflow, Now);

        Assert.Equal(RequestState.ManagerReview, request.State);
        Assert.Contains("2026-12-26", request.Snapshot); // the NEW snapshot has the new end date
    }

    [Fact]
    public void A_submitted_request_cannot_be_edited()
    {
        var request = Submitted();
        Assert.Throws<DomainException>(() =>
            request.UpdateDetails(LeaveType.Annual, new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 30), null, Now));
        Assert.Equal(new DateOnly(2026, 12, 24), request.EndDate);
    }

    [Fact]
    public void Nobody_approves_their_own_request_and_only_the_assigned_approver_decides()
    {
        Assert.Throws<DomainException>(() => Draft().Submit(Employee, Employee, Workflow, Now)); // own manager
        Assert.Throws<DomainException>(() => Submitted().Approve(Employee, Hr, Now));             // not the approver
        Assert.Throws<DomainException>(() => Submitted().Approve(Manager, Employee, Now));         // HR = the employee
        Assert.Throws<DomainException>(() => Submitted().Cancel(Manager, Now));                   // not the submitter
    }

    [Fact]
    public void Delegating_changes_the_approver_but_not_the_state()
    {
        var request = Submitted();
        var deputy = Guid.NewGuid();

        request.Delegate(Manager, deputy, "On holiday", Now);

        Assert.Equal(RequestState.ManagerReview, request.State);
        Assert.Equal(deputy, request.CurrentApproverId);
        Assert.Equal(RequestAction.Delegate, request.Actions.Last().Action);
    }

    [Fact]
    public void End_date_before_start_date_is_refused()
    {
        Assert.Throws<DomainException>(() => LeaveRequest.CreateDraft(Org, Employee, LeaveType.Sick,
            new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 21), null, null, Now));
    }
}