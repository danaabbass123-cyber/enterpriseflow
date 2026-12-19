using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Auth;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Platform;
using EnterpriseFlow.Domain.Users;

namespace EnterpriseFlow.Application.Platform;

// Every platform action needs a reason: it is stored in the audit log.
public sealed record PlatformActionRequest(string? Reason);

// Numbers and statuses only: never a company's tasks, comments or requests.
public sealed record PlatformOrganizationDto(
    Guid Id, string Name, string Slug, bool IsSuspended, DateTime? SuspendedAt, string? SuspensionReason, DateTime CreatedAt,
    int MemberCount, int ProjectCount, int TaskCount, DateTime? LastActivityAt, string? OwnerEmail);

public sealed record PlatformUserDto(
    Guid Id, string Email, string DisplayName, string Status, bool IsLockedOut, DateTime? LockoutEndsAt,
    bool IsPlatformAdmin, int OrganizationCount, DateTime CreatedAt);

public sealed record PlatformHealthDto(
    string Database, string Cache, string Storage, int EmailsWaiting, int EmailsRetrying, int EmailsFailed, DateTime CheckedAt);

public sealed record PlatformAuditDto(
    Guid Id, string? ActorName, string Action, string TargetType, string TargetName, string Reason, DateTime CreatedAt);

public interface IPlatformReader
{
    Task<bool> IsPlatformAdminAsync(Guid userId, CancellationToken ct);
    Task<List<PlatformOrganizationDto>> ListOrganizationsAsync(string? search, CancellationToken ct);
    Task<List<PlatformUserDto>> SearchUsersAsync(string? search, CancellationToken ct);
    Task<PlatformHealthDto> GetHealthAsync(CancellationToken ct);
    Task<List<PlatformAuditDto>> ListAuditAsync(CancellationToken ct);
}

public interface IPlatformRepository
{
    Task<Organization?> GetOrganizationAsync(Guid id, CancellationToken ct);
    Task<User?> GetUserAsync(Guid id, CancellationToken ct);
    void AddAudit(PlatformAuditEntry entry);
}

// Asked by the tenant middleware and the realtime hub on EVERY company request.
public interface IOrganizationStatusReader
{
    Task<bool> IsSuspendedAsync(Guid organizationId, CancellationToken ct);
}

public sealed class PlatformHandlers(
    IPlatformRepository platform,
    IRefreshTokenRepository refreshTokens,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork)
{
    private static readonly Error OrganizationNotFound = new("organization_not_found", "Organization not found.", ErrorType.NotFound);
    private static readonly Error UserNotFound = new("user_not_found", "User not found.", ErrorType.NotFound);

    // ---------- companies ----------

    public Task<Error?> SuspendOrganizationAsync(Guid id, PlatformActionRequest request, CancellationToken ct) =>
        ChangeOrganizationAsync(id, request, suspend: true, ct);

    public Task<Error?> ReactivateOrganizationAsync(Guid id, PlatformActionRequest request, CancellationToken ct) =>
        ChangeOrganizationAsync(id, request, suspend: false, ct);

    private async Task<Error?> ChangeOrganizationAsync(Guid id, PlatformActionRequest request, bool suspend, CancellationToken ct)
    {
        if (CheckReason(request) is { } invalid)
            return invalid;

        var organization = await platform.GetOrganizationAsync(id, ct);
        if (organization is null)
            return OrganizationNotFound;
        if (organization.IsSuspended == suspend)
            return Conflict(suspend ? "This organization is already suspended." : "This organization is not suspended.");

        var now = DateTime.UtcNow;
        var reason = request.Reason!.Trim();
        if (suspend) organization.Suspend(reason, now);
        else organization.Reactivate();

        // Organization is IAuditable (Day 8): this change ALSO lands in the company's own audit log.
        platform.AddAudit(PlatformAuditEntry.Create(currentUser.UserId,
            suspend ? "Organization.Suspended" : "Organization.Reactivated", "Organization", id, organization.Name, reason, now));
        await unitOfWork.SaveChangesAsync(ct);
        return null;
    }

    // ---------- users ----------

    public async Task<Error?> DisableUserAsync(Guid id, PlatformActionRequest request, CancellationToken ct)
    {
        if (CheckReason(request) is { } invalid)
            return invalid;

        var user = await platform.GetUserAsync(id, ct);
        if (user is null)
            return UserNotFound;
        if (user.Id == currentUser.UserId)
            return new Error("cannot_change_self", "You cannot disable your own account.", ErrorType.Validation);
        if (user.IsPlatformAdmin)
            return new Error("platform_admin", "Platform administrators can only be changed on the server.", ErrorType.Validation);
        if (user.Status == UserStatus.Disabled)
            return Conflict("This user is already disabled.");

        var now = DateTime.UtcNow;
        user.Disable();
        // Sign them out everywhere: their refresh tokens stop working now.
        // (An access token already issued keeps working until it expires: 15 minutes at most.)
        foreach (var token in await refreshTokens.GetUnrevokedByUserAsync(user.Id, ct))
            token.Revoke(now);

        platform.AddAudit(PlatformAuditEntry.Create(currentUser.UserId, "User.Disabled", "User", user.Id, user.Email, request.Reason!.Trim(), now));
        await unitOfWork.SaveChangesAsync(ct);
        return null;
    }

    public async Task<Error?> EnableUserAsync(Guid id, PlatformActionRequest request, CancellationToken ct)
    {
        if (CheckReason(request) is { } invalid)
            return invalid;

        var user = await platform.GetUserAsync(id, ct);
        if (user is null)
            return UserNotFound;
        if (user.Status == UserStatus.Active)
            return Conflict("This user is not disabled.");

        user.Enable();
        platform.AddAudit(PlatformAuditEntry.Create(currentUser.UserId, "User.Enabled", "User", user.Id, user.Email, request.Reason!.Trim(), DateTime.UtcNow));
        await unitOfWork.SaveChangesAsync(ct);
        return null;
    }

    public async Task<Error?> UnlockUserAsync(Guid id, PlatformActionRequest request, CancellationToken ct)
    {
        if (CheckReason(request) is { } invalid)
            return invalid;

        var user = await platform.GetUserAsync(id, ct);
        if (user is null)
            return UserNotFound;

        var now = DateTime.UtcNow;
        if (!user.IsLockedOut(now))
            return Conflict("This account is not locked.");

        user.Unlock();
        platform.AddAudit(PlatformAuditEntry.Create(currentUser.UserId, "User.Unlocked", "User", user.Id, user.Email, request.Reason!.Trim(), now));
        await unitOfWork.SaveChangesAsync(ct);
        return null;
    }

    // ---------- helpers ----------

    private static Error? CheckReason(PlatformActionRequest request) =>
        string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > Organization.MaxReasonLength
            ? new Error("validation_failed", "One or more fields are invalid.", ErrorType.Validation,
                new Dictionary<string, string[]> { ["reason"] = [$"A reason is required (max {Organization.MaxReasonLength} characters)."] })
            : null;

    private static Error Conflict(string message) => new("no_change", message, ErrorType.Conflict);
}