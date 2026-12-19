namespace EnterpriseFlow.Domain.Users;

public enum UserStatus
{
    Active,
    Disabled
}

public class User
{
    public const int MaxFailedLogins = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public Guid Id { get; private set; }
    public string Email { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public UserStatus Status { get; private set; }
    public int FailedLoginCount { get; private set; }
    public DateTime? LockoutEndsAt { get; private set; }
    public DateTime CreatedAt { get; private set; }

    // Day 13: set ONLY by the server command (make-platform-admin). No API endpoint can change it.
    public bool IsPlatformAdmin { get; private set; }

    private User() { } // used by EF Core only

    public static User Create(string email, string displayName, string passwordHash, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email is required.", nameof(email));
        if (string.IsNullOrWhiteSpace(displayName))
            throw new ArgumentException("Display name is required.", nameof(displayName));
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("Password hash is required.", nameof(passwordHash));

        return new User
        {
            Id = Guid.NewGuid(),
            Email = NormalizeEmail(email),
            DisplayName = displayName.Trim(),
            PasswordHash = passwordHash,
            Status = UserStatus.Active,
            CreatedAt = now
        };
    }

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    public bool IsLockedOut(DateTime now) => LockoutEndsAt is not null && LockoutEndsAt > now;

    public void RecordFailedLogin(DateTime now)
    {
        FailedLoginCount++;
        if (FailedLoginCount >= MaxFailedLogins)
        {
            LockoutEndsAt = now.Add(LockoutDuration);
            FailedLoginCount = 0;
        }
    }

    public void RecordSuccessfulLogin()
    {
        FailedLoginCount = 0;
        LockoutEndsAt = null;
    }

    // ---------- Day 13: platform administration ----------

    // Login and refresh already refuse a non-active user (Day 4), so this is all "disable" needs.
    public void Disable() => Status = UserStatus.Disabled;

    public void Enable() => Status = UserStatus.Active;

    // "I typed my password wrong 5 times": end the 15-minute lockout now.
    public void Unlock()
    {
        FailedLoginCount = 0;
        LockoutEndsAt = null;
    }

    public void MakePlatformAdmin() => IsPlatformAdmin = true;

    public void RemovePlatformAdmin() => IsPlatformAdmin = false;
}