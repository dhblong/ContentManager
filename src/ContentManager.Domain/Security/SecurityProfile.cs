namespace ContentManager.Domain.Security;

public sealed record SecurityProfile(
    Guid Id,
    string PasswordHash,
    string PasswordSalt,
    string PasswordHint,
    int AutoLockMinutes,
    bool IsLocked,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? LastLoginAtUtc,
    DateTimeOffset? LastPasswordChangedAtUtc,
    int FailedAttempts,
    DateTimeOffset? LockoutUntilUtc = null);
