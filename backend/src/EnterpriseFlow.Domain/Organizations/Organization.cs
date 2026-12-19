using EnterpriseFlow.Domain.Common;

namespace EnterpriseFlow.Domain.Organizations;

public class Organization : IAuditable
{
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }

    // Day 13: a platform admin can suspend a whole company (checked on EVERY request by the tenant middleware).
    public const int MaxReasonLength = 500;
    public bool IsSuspended { get; private set; }
    public DateTime? SuspendedAt { get; private set; }
    public string? SuspensionReason { get; private set; }

    private Organization() { } // used by EF Core only

    public static Organization Create(string name, string slug)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Organization name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(slug))
            throw new ArgumentException("Organization slug is required.", nameof(slug));

        return new Organization
        {
            Id = Guid.NewGuid(),
            Name = name.Trim(),
            Slug = slug.Trim().ToLowerInvariant(),
            CreatedAt = DateTime.UtcNow
        };
    }

    public void Suspend(string reason, DateTime now)
    {
        IsSuspended = true;
        SuspendedAt = now;
        SuspensionReason = reason.Trim();
    }

    public void Reactivate()
    {
        IsSuspended = false;
        SuspendedAt = null;
        SuspensionReason = null;
    }
}