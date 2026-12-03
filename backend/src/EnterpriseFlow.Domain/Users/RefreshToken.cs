namespace EnterpriseFlow.Domain.Users;

public class RefreshToken
{
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string TokenHash { get; private set; } = string.Empty;
    public Guid FamilyId { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime ExpiresAt { get; private set; }
    public DateTime? UsedAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }

    private RefreshToken() { } // used by EF Core only

    public static RefreshToken Issue(Guid userId, string tokenHash, Guid familyId, DateTime now, TimeSpan lifetime) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = tokenHash,
            FamilyId = familyId,
            CreatedAt = now,
            ExpiresAt = now.Add(lifetime)
        };

    public bool WasUsed => UsedAt is not null;

    public bool IsActive(DateTime now) => UsedAt is null && RevokedAt is null && ExpiresAt > now;

    public void MarkUsed(DateTime now) => UsedAt = now;

    public void Revoke(DateTime now) => RevokedAt ??= now;
}