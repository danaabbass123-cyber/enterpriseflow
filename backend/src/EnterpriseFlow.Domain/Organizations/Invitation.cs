using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Organizations;

public class Invitation : ITenantOwned, IAuditable
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public Guid Id { get; private set; }
    public Guid OrganizationId { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public Guid RoleId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public Guid InvitedById { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public DateTime? AcceptedAt { get; private set; }

    private Invitation() { } // used by EF Core only

    public static Invitation Create(Guid organizationId, string normalizedEmail, Guid roleId,
        string tokenHash, Guid invitedById, DateTime now) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            Email = normalizedEmail,
            RoleId = roleId,
            TokenHash = tokenHash,
            InvitedById = invitedById,
            CreatedAt = now,
            ExpiresAt = now.Add(Lifetime)
        };

    public bool IsUsable(DateTime now) => AcceptedAt is null && ExpiresAt > now;

    public void Accept(DateTime now) => AcceptedAt = now;
}