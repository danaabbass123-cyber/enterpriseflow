using System.Text.Json;
using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Requests;

public enum LeaveType { Annual, Sick, Unpaid }

public enum RequestState { Draft, ManagerReview, HrReview, Returned, Approved, Rejected, Cancelled }

public enum RequestAction { Submit, Approve, Reject, Return, Cancel, Delegate }

public class LeaveRequest : ITenantOwned, IAuditable
{
    public const int MaxReasonLength = 1000;

    // Concept 7: THE table of allowed moves: (from state, action) -> to state.
    // Anything that is not listed here is refused. Final states (Approved, Rejected, Cancelled) have no entries.
    private static readonly Dictionary<(RequestState From, RequestAction Action), RequestState> Moves = new()
    {
        [(RequestState.Draft, RequestAction.Submit)] = RequestState.ManagerReview,
        [(RequestState.Returned, RequestAction.Submit)] = RequestState.ManagerReview,
        [(RequestState.ManagerReview, RequestAction.Approve)] = RequestState.HrReview,
        [(RequestState.ManagerReview, RequestAction.Reject)] = RequestState.Rejected,
        [(RequestState.ManagerReview, RequestAction.Return)] = RequestState.Returned,
        [(RequestState.HrReview, RequestAction.Approve)] = RequestState.Approved,
        [(RequestState.HrReview, RequestAction.Reject)] = RequestState.Rejected,
        [(RequestState.Draft, RequestAction.Cancel)] = RequestState.Cancelled,
        [(RequestState.Returned, RequestAction.Cancel)] = RequestState.Cancelled,
        [(RequestState.ManagerReview, RequestAction.Cancel)] = RequestState.Cancelled,
        [(RequestState.HrReview, RequestAction.Cancel)] = RequestState.Cancelled,
        // Delegate hands the decision to another approver: the state stays the same (US-24).
        [(RequestState.ManagerReview, RequestAction.Delegate)] = RequestState.ManagerReview,
        [(RequestState.HrReview, RequestAction.Delegate)] = RequestState.HrReview,
    };

    private readonly List<ApprovalAction> _actions = [];

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid SubmitterId { get; private set; }
    public LeaveType Type { get; private set; }
    public DateOnly StartDate { get; private set; }
    public DateOnly EndDate { get; private set; }
    public string? Reason { get; private set; }
    public RequestState State { get; private set; }
    public Guid? CurrentApproverId { get; private set; }     // whose turn it is (null in Draft, Returned and final states)
    public Guid? WorkflowDefinitionId { get; private set; }  // the workflow VERSION this request keeps until the end (US-27)
    public string? Snapshot { get; private set; }            // frozen copy of the form at submit (JSON)
    public string? IdempotencyKey { get; private set; }      // Concept 6: the same key twice = one request
    public DateTime CreatedAt { get; private set; }
    public DateTime? SubmittedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    public DateTime? ClosedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];     // Concept 6: two clicks at once -> one wins
    public IReadOnlyCollection<ApprovalAction> Actions => _actions;

    private LeaveRequest() { } // used by EF Core only

    // ---------- questions the Application asks BEFORE acting (to answer 403 / 409 cleanly) ----------

    public bool IsEditable => State is RequestState.Draft or RequestState.Returned;
    public bool IsFinal => State is RequestState.Approved or RequestState.Rejected or RequestState.Cancelled;
    public bool CanDo(RequestAction action) => Moves.ContainsKey((State, action));
    public bool IsSubmitter(Guid userId) => SubmitterId == userId;
    public bool IsCurrentApprover(Guid userId) => CurrentApproverId == userId;

    // ---------- the employee ----------

    public static LeaveRequest CreateDraft(Guid organizationId, Guid submitterId, LeaveType type,
        DateOnly startDate, DateOnly endDate, string? reason, string? idempotencyKey, DateTime now)
    {
        var request = new LeaveRequest
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            SubmitterId = submitterId,
            State = RequestState.Draft,
            IdempotencyKey = idempotencyKey,
            CreatedAt = now
        };
        request.SetDetails(type, startDate, endDate, reason);
        return request;
    }

    public void UpdateDetails(LeaveType type, DateOnly startDate, DateOnly endDate, string? reason, DateTime now)
    {
        if (!IsEditable)
            throw new DomainException("Only a draft or returned request can be edited.");
        SetDetails(type, startDate, endDate, reason);
        UpdatedAt = now;
    }

    public void Submit(Guid actorId, Guid managerId, Guid workflowDefinitionId, DateTime now)
    {
        EnsureCan(RequestAction.Submit);
        EnsureSubmitter(actorId);
        if (managerId == SubmitterId)
            throw new DomainException("Nobody can approve their own request.");

        // Rule 3: freeze what the approvers will see. Nobody can change these dates afterwards.
        Snapshot = JsonSerializer.Serialize(new { Type = Type.ToString(), StartDate, EndDate, Reason });
        WorkflowDefinitionId = workflowDefinitionId;
        SubmittedAt = now;
        Move(RequestAction.Submit, actorId, managerId, null, now);
    }

    public void Cancel(Guid actorId, DateTime now)
    {
        EnsureCan(RequestAction.Cancel);
        EnsureSubmitter(actorId);
        Move(RequestAction.Cancel, actorId, null, null, now);
    }

    // ---------- the approvers ----------

    // From Manager review, hrApproverId says who decides next. From HR review, it is the final approval.
    public void Approve(Guid actorId, Guid? hrApproverId, DateTime now)
    {
        EnsureCan(RequestAction.Approve);
        EnsureCurrentApprover(actorId);

        Guid? next = null;
        if (State == RequestState.ManagerReview)
        {
            next = hrApproverId ?? throw new DomainException("The HR step needs an approver.");
            if (next == SubmitterId)
                throw new DomainException("Nobody can approve their own request.");
        }
        Move(RequestAction.Approve, actorId, next, null, now);
    }

    public void Reject(Guid actorId, string? reason, DateTime now)
    {
        EnsureCan(RequestAction.Reject);
        EnsureCurrentApprover(actorId);
        Move(RequestAction.Reject, actorId, null, RequireReason(reason), now);
    }

    public void Return(Guid actorId, string? reason, DateTime now)
    {
        EnsureCan(RequestAction.Return);
        EnsureCurrentApprover(actorId);
        Move(RequestAction.Return, actorId, null, RequireReason(reason), now);
    }

    public void Delegate(Guid actorId, Guid newApproverId, string? reason, DateTime now)
    {
        EnsureCan(RequestAction.Delegate);
        EnsureCurrentApprover(actorId);
        if (newApproverId == SubmitterId)
            throw new DomainException("Nobody can approve their own request.");
        if (newApproverId == CurrentApproverId)
            throw new DomainException("This person is already the approver.");
        Move(RequestAction.Delegate, actorId, newApproverId, reason, now);
    }

    // ---------- private helpers ----------

    // The ONLY place the state changes. Every move is recorded as an ApprovalAction (the timeline, US-26).
    private void Move(RequestAction action, Guid actorId, Guid? nextApproverId, string? reason, DateTime now)
    {
        var from = State;
        State = Moves[(from, action)];
        CurrentApproverId = IsFinal || State == RequestState.Returned ? null : nextApproverId;
        if (IsFinal) ClosedAt = now;
        UpdatedAt = now;
        _actions.Add(ApprovalAction.Create(OrganizationId, Id, actorId, action, from, State, reason, now));
    }

    private void EnsureCan(RequestAction action)
    {
        if (!CanDo(action))
            throw new DomainException($"A request that is {State} cannot be changed with '{action}'.");
    }

    private void EnsureSubmitter(Guid actorId)
    {
        if (!IsSubmitter(actorId))
            throw new DomainException("Only the person who created the request can do this.");
    }

    private void EnsureCurrentApprover(Guid actorId)
    {
        if (!IsCurrentApprover(actorId))
            throw new DomainException("Only the assigned approver can decide on this request.");
    }

    private static string RequireReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new DomainException("A reason is required.");
        if (reason.Trim().Length > MaxReasonLength)
            throw new DomainException($"The reason cannot be longer than {MaxReasonLength} characters.");
        return reason.Trim();
    }

    private void SetDetails(LeaveType type, DateOnly startDate, DateOnly endDate, string? reason)
    {
        if (endDate < startDate)
            throw new DomainException("The end date cannot be before the start date.");
        if (reason is not null && reason.Trim().Length > MaxReasonLength)
            throw new DomainException($"The reason cannot be longer than {MaxReasonLength} characters.");

        Type = type;
        StartDate = startDate;
        EndDate = endDate;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }
}

// One step of a request's timeline: who did what, from which state to which, why, and when. Append-only.
public class ApprovalAction : ITenantOwned
{
    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid ActorId { get; private set; }
    public RequestAction Action { get; private set; }
    public RequestState FromState { get; private set; }
    public RequestState ToState { get; private set; }
    public string? Reason { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private ApprovalAction() { } // used by EF Core only

    internal static ApprovalAction Create(Guid organizationId, Guid requestId, Guid actorId, RequestAction action,
        RequestState fromState, RequestState toState, string? reason, DateTime now) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            RequestId = requestId,
            ActorId = actorId,
            Action = action,
            FromState = fromState,
            ToState = toState,
            Reason = reason,
            CreatedAt = now
        };
}