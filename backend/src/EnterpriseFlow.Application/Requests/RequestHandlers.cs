using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Requests;

namespace EnterpriseFlow.Application.Requests;

internal static class RequestRules
{
    public static readonly Error NotFound = new("request_not_found", "Request not found.", ErrorType.NotFound);
    public static readonly Error NotSubmitter = new("forbidden", "Only the person who created the request can do this.", ErrorType.Forbidden);
    public static readonly Error NotApprover = new("forbidden", "Only the assigned approver can decide on this request.", ErrorType.Forbidden);
    public static readonly Error Conflict = new("concurrency_conflict",
        "This request was changed by someone else. Reload to see the latest version.", ErrorType.Conflict);

    public static Error InvalidState(LeaveRequest request) =>
        new("invalid_state", $"This request is {request.State} and cannot be changed this way anymore.", ErrorType.Conflict);

    public static Error Invalid(string field, string message) =>
        new("validation_failed", "One or more fields are invalid.", ErrorType.Validation,
            new Dictionary<string, string[]> { [field] = [message] });

    public static Error? ParseVersion(string? value, out byte[] rowVersion)
    {
        try { rowVersion = Convert.FromBase64String(value ?? string.Empty); }
        catch (FormatException) { rowVersion = []; }
        return rowVersion.Length == 0 ? Invalid("rowVersion", "A valid rowVersion is required.") : null;
    }

    public static Error? ValidateDetails(string? type, DateOnly start, DateOnly end, string? reason, out LeaveType leaveType)
    {
        if (!Enum.TryParse(type, ignoreCase: true, out leaveType) || !Enum.IsDefined(leaveType))
            return Invalid("type", "Leave type must be Annual, Sick or Unpaid.");
        if (start == default)
            return Invalid("startDate", "A start date is required.");
        if (end < start)
            return Invalid("endDate", "The end date cannot be before the start date.");
        if (reason?.Trim().Length > LeaveRequest.MaxReasonLength)
            return Invalid("reason", $"The reason cannot be longer than {LeaveRequest.MaxReasonLength} characters.");
        return null;
    }
}

public sealed class LeaveRequestHandlers(
    ILeaveRequestRepository requests,
    ILeaveRequestReader reader,
    IWorkflowRepository workflows,
    IRequestPeople people,
    IMembershipReader memberships,
    ITenantContext tenant,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    private Guid OrganizationId => tenant.OrganizationId!.Value;
    private Guid Me => currentUser.UserId;

    // ---------- the employee ----------

    public async Task<Result<CreatedLeaveRequest>> CreateAsync(CreateLeaveRequest input, string? idempotencyKey, CancellationToken ct)
    {
        if (RequestRules.ValidateDetails(input.Type, input.StartDate, input.EndDate, input.Reason, out var type) is { } invalid)
            return Result<CreatedLeaveRequest>.Failure(invalid);

        var key = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (key?.Length > 100)
            return Result<CreatedLeaveRequest>.Failure(RequestRules.Invalid("idempotencyKey", "The Idempotency-Key is too long."));

        // Concept 6: the same key again = the request we already created. No duplicate.
        if (key is not null && await ReplayAsync(key, ct) is { } replay)
            return Result<CreatedLeaveRequest>.Success(replay);

        var request = LeaveRequest.CreateDraft(OrganizationId, Me, type, input.StartDate, input.EndDate, input.Reason, key, DateTime.UtcNow);
        if (input.Submit && await SubmitCoreAsync(request, ct) is { } submitError)
            return Result<CreatedLeaveRequest>.Failure(submitError);

        requests.Add(request);
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DuplicateKeyException) when (key is not null)
        {
            // Two identical calls at the SAME moment: the unique index let only one in. Return that one.
            if (await ReplayAsync(key, ct) is { } winner)
                return Result<CreatedLeaveRequest>.Success(winner);
            throw;
        }

        return Result<CreatedLeaveRequest>.Success(new CreatedLeaveRequest((await reader.GetAsync(request.Id, ct))!, IsReplay: false));
    }

    public async Task<Result<LeaveRequestDto>> UpdateAsync(Guid id, UpdateLeaveRequest input, CancellationToken ct)
    {
        if (RequestRules.ValidateDetails(input.Type, input.StartDate, input.EndDate, input.Reason, out var type) is { } invalid)
            return Result<LeaveRequestDto>.Failure(invalid);

        var (request, error) = await LoadAsync(id, input.RowVersion, asApprover: false, action: null, ct);
        if (request is null) return Result<LeaveRequestDto>.Failure(error!);

        request.UpdateDetails(type, input.StartDate, input.EndDate, input.Reason, DateTime.UtcNow);
        return await SaveAsync(request, ct);
    }

    public async Task<Result<LeaveRequestDto>> SubmitAsync(Guid id, VersionRequest input, CancellationToken ct)
    {
        var (request, error) = await LoadAsync(id, input.RowVersion, asApprover: false, RequestAction.Submit, ct);
        if (request is null) return Result<LeaveRequestDto>.Failure(error!);

        if (await SubmitCoreAsync(request, ct) is { } submitError)
            return Result<LeaveRequestDto>.Failure(submitError);
        return await SaveAsync(request, ct);
    }

    public async Task<Result<LeaveRequestDto>> CancelAsync(Guid id, VersionRequest input, CancellationToken ct)
    {
        var (request, error) = await LoadAsync(id, input.RowVersion, asApprover: false, RequestAction.Cancel, ct);
        if (request is null) return Result<LeaveRequestDto>.Failure(error!);

        request.Cancel(Me, DateTime.UtcNow);
        return await SaveAsync(request, ct);
    }

    // ---------- the approvers ----------

    public async Task<Result<LeaveRequestDto>> DecideAsync(Guid id, RequestAction action, DecisionRequest input, CancellationToken ct)
    {
        if (action is RequestAction.Reject or RequestAction.Return && string.IsNullOrWhiteSpace(input.Reason))
            return Result<LeaveRequestDto>.Failure(RequestRules.Invalid("reason", "A reason is required to reject or return a request."));
        if (input.Reason?.Trim().Length > LeaveRequest.MaxReasonLength)
            return Result<LeaveRequestDto>.Failure(RequestRules.Invalid("reason", "The reason is too long."));

        var (request, error) = await LoadAsync(id, input.RowVersion, asApprover: true, action, ct);
        if (request is null) return Result<LeaveRequestDto>.Failure(error!);

        var now = DateTime.UtcNow;
        switch (action)
        {
            case RequestAction.Approve:
                Guid? hrApprover = null;
                if (request.State == RequestState.ManagerReview)
                {
                    hrApprover = await FindHrApproverAsync(request, ct);
                    if (hrApprover is null || hrApprover == request.SubmitterId)
                        return Result<LeaveRequestDto>.Failure(new Error("no_hr_approver",
                            "There is no HR approver who can decide on this request. Ask an admin to check the workflow settings.",
                            ErrorType.Validation));
                }
                request.Approve(Me, hrApprover, now);
                break;
            case RequestAction.Reject:
                request.Reject(Me, input.Reason, now);
                break;
            case RequestAction.Return:
                request.Return(Me, input.Reason, now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, "Not a decision.");
        }

        return await SaveAsync(request, ct);
    }

    public async Task<Result<LeaveRequestDto>> DelegateAsync(Guid id, DelegateRequest input, CancellationToken ct)
    {
        var (request, error) = await LoadAsync(id, input.RowVersion, asApprover: true, RequestAction.Delegate, ct);
        if (request is null) return Result<LeaveRequestDto>.Failure(error!);

        if (input.NewApproverId == request.SubmitterId || input.NewApproverId == Me)
            return Result<LeaveRequestDto>.Failure(RequestRules.Invalid("newApproverId", "Choose another approver (not yourself and not the employee)."));
        if (!await CanApproveAsync(input.NewApproverId, ct))
            return Result<LeaveRequestDto>.Failure(RequestRules.Invalid("newApproverId", "The new approver must be a member who can approve requests."));

        request.Delegate(Me, input.NewApproverId, input.Reason, DateTime.UtcNow);
        return await SaveAsync(request, ct);
    }

    // ---------- the 4 checks, in ONE place, always in the same order ----------

    private async Task<(LeaveRequest? Request, Error? Error)> LoadAsync(
        Guid id, string? rowVersion, bool asApprover, RequestAction? action, CancellationToken ct)
    {
        if (RequestRules.ParseVersion(rowVersion, out var version) is { } badVersion)
            return (null, badVersion);

        // 1. Load. The tenant filter applies: another organization's request is not found (404).
        var request = await requests.GetAsync(id, ct);
        if (request is null) return (null, RequestRules.NotFound);

        // 2. Who (403): the submitter for employee actions, the CURRENT approver for decisions.
        if (asApprover ? !request.IsCurrentApprover(Me) : !request.IsSubmitter(Me))
            return (null, asApprover ? RequestRules.NotApprover : RequestRules.NotSubmitter);

        // 3. State (409): is this move on the list from the current state? (Edit = only in Draft or Returned.)
        if (action is { } move ? !request.CanDo(move) : !request.IsEditable)
            return (null, RequestRules.InvalidState(request));

        // 4. Version (409, Concept 6): two clicks at the same moment -> only one wins.
        if (!request.RowVersion.AsSpan().SequenceEqual(version))
            return (null, RequestRules.Conflict);
        requests.SetExpectedVersion(request, version);

        return (request, null);
    }

    private async Task<Result<LeaveRequestDto>> SaveAsync(LeaveRequest request, CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (ConcurrencyConflictException)
        {
            return Result<LeaveRequestDto>.Failure(RequestRules.Conflict);
        }
        return Result<LeaveRequestDto>.Success((await reader.GetAsync(request.Id, ct))!);
    }

    // ---------- helpers ----------

    private async Task<Error?> SubmitCoreAsync(LeaveRequest request, CancellationToken ct)
    {
        var managerId = await people.GetManagerIdAsync(request.SubmitterId, ct);
        if (managerId is null)
            return new Error("no_manager", "You have no manager yet. Ask an admin to set your manager on the Members page.", ErrorType.Validation);
        if (managerId == request.SubmitterId)
            return new Error("no_manager", "Nobody can approve their own request. Ask an admin to change your manager.", ErrorType.Validation);
        if (!await CanApproveAsync(managerId.Value, ct))
            return new Error("manager_cannot_approve", "Your manager cannot approve requests. Ask an admin to check their role.", ErrorType.Validation);

        if (await requests.HasOverlapAsync(request.SubmitterId, request.StartDate, request.EndDate, request.Id, ct))
            return RequestRules.Invalid("startDate", "These dates overlap another open or approved request.");

        // The first submit in an organization publishes version 1 (HR = the Owner) automatically.
        var workflow = await workflows.GetLatestAsync(WorkflowDefinition.LeaveKey, ct);
        if (workflow is null)
        {
            workflow = WorkflowDefinition.Publish(OrganizationId, WorkflowDefinition.LeaveKey, 1, null, Me, DateTime.UtcNow);
            workflows.Add(workflow);
        }

        request.Submit(Me, managerId.Value, workflow.Id, DateTime.UtcNow);
        return null;
    }

    private async Task<CreatedLeaveRequest?> ReplayAsync(string key, CancellationToken ct) =>
        await requests.FindIdByIdempotencyKeyAsync(Me, key, ct) is { } existingId
            ? new CreatedLeaveRequest((await reader.GetAsync(existingId, ct))!, IsReplay: true)
            : null;

    // The HR approver comes from the workflow VERSION this request started with (US-27). Fallback: the Owner.
    private async Task<Guid?> FindHrApproverAsync(LeaveRequest request, CancellationToken ct)
    {
        var workflow = request.WorkflowDefinitionId is { } workflowId ? await workflows.GetAsync(workflowId, ct) : null;
        if (workflow?.HrApproverId is { } configured && await CanApproveAsync(configured, ct))
            return configured;
        return await people.GetOwnerIdAsync(ct);
    }

    private async Task<bool> CanApproveAsync(Guid userId, CancellationToken ct) =>
        (await memberships.GetActiveMembershipAsync(userId, OrganizationId, ct))?.Permissions.Contains(Permissions.RequestsApprove) == true;
}