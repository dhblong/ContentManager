using System.Runtime.InteropServices;
using System.Security;
using ContentManager.Domain.Security;

namespace ContentManager.Application.Security;

public sealed class SecurityService(
    ISecurityRepository repository,
    IPasswordHasher passwordHasher,
    ISecuritySession session,
    ISecurityEventPublisher eventPublisher) : ISecurityService
{
    private const int MasterPinLength = 6;
    private const int MaximumPasswordLength = 128;
    private const int MaximumHintLength = 120;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SecurityVaultData _data = SecurityVaultData.Empty;
    private bool _initialized;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_initialized)
            {
                return;
            }

            _data = await repository.LoadAsync(cancellationToken);
            if (_data.AuditEntries is null)
            {
                throw new SecurityStoreException("Nhật ký bảo mật đã lưu không hợp lệ.");
            }

            ValidateProfile(_data.Profile);
            _initialized = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<SecurityProfile?> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return _data.Profile;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<SecurityAuditLogEntry>> GetAuditEntriesAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return _data.AuditEntries
                .OrderByDescending(entry => entry.CreatedAtUtc)
                .ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task CreateMasterPasswordAsync(
        SecureString password,
        SecureString confirmation,
        string passwordHint,
        CancellationToken cancellationToken = default)
    {
        ValidatePassword(password);
        ValidateConfirmation(password, confirmation);
        ValidateHint(passwordHint);
        await EnsureInitializedAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_data.Profile is not null)
            {
                throw new SecurityValidationException("Mật khẩu chính đã được tạo.");
            }

            var digest = passwordHasher.Hash(password);
            var now = DateTimeOffset.UtcNow;
            var profile = new SecurityProfile(
                Guid.NewGuid(),
                digest.Hash,
                digest.Salt,
                passwordHint.Trim(),
                0,
                false,
                now,
                now,
                null,
                0,
                null);

            await CommitAsync(profile, new LoginSucceededEvent(), cancellationToken);
            session.Establish();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> LoginAsync(
        SecureString password,
        CancellationToken cancellationToken = default)
    {
        ValidatePasswordInput(password);
        await EnsureInitializedAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var profile = RequireProfile();
            EnsureNotLockedOut(profile);
            if (!passwordHasher.Verify(password, profile.PasswordSalt, profile.PasswordHash))
            {
                var failed = RecordFailedAttempt(profile);
                await CommitAsync(failed, new LoginFailedEvent(), cancellationToken);
                EnsureNotLockedOut(failed);
                return false;
            }

            return await CompleteLoginAsync(profile, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<bool> UnlockAsync(SecureString password, CancellationToken cancellationToken = default)
    {
        ValidatePasswordInput(password);
        await EnsureInitializedAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (session.IsAuthenticated && !session.IsLocked)
            {
                throw new SecurityValidationException("Ứng dụng hiện không bị khóa.");
            }

            var profile = RequireProfile();
            EnsureNotLockedOut(profile);
            if (!passwordHasher.Verify(password, profile.PasswordSalt, profile.PasswordHash))
            {
                var failed = RecordFailedAttempt(profile);
                await CommitAsync(failed, new LoginFailedEvent(), cancellationToken);
                EnsureNotLockedOut(failed);
                return false;
            }

            if (!session.IsAuthenticated)
            {
                return await CompleteLoginAsync(profile, cancellationToken);
            }

            var unlocked = profile with
            {
                FailedAttempts = 0,
                IsLocked = false,
                LastLoginAtUtc = DateTimeOffset.UtcNow,
                LockoutUntilUtc = null
            };
            await CommitAsync(unlocked, new ApplicationUnlockedEvent(), cancellationToken);
            session.Unlock();
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ChangePasswordAsync(
        SecureString currentPassword,
        SecureString newPassword,
        SecureString confirmation,
        string passwordHint,
        CancellationToken cancellationToken = default)
    {
        ValidatePasswordInput(currentPassword);
        ValidatePassword(newPassword);
        ValidateConfirmation(newPassword, confirmation);
        ValidateHint(passwordHint);
        await EnsureInitializedAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var profile = RequireProfile();
            EnsureNotLockedOut(profile);
            if (!passwordHasher.Verify(currentPassword, profile.PasswordSalt, profile.PasswordHash))
            {
                var failed = RecordFailedAttempt(profile);
                await CommitAsync(failed, new LoginFailedEvent(), cancellationToken);
                EnsureNotLockedOut(failed);
                throw new SecurityValidationException("Mật khẩu hiện tại không chính xác.");
            }

            var digest = passwordHasher.Hash(newPassword);
            var updated = profile with
            {
                PasswordHash = digest.Hash,
                PasswordSalt = digest.Salt,
                PasswordHint = passwordHint.Trim(),
                FailedAttempts = 0,
                LastPasswordChangedAtUtc = DateTimeOffset.UtcNow,
                LockoutUntilUtc = null
            };
            await CommitAsync(updated, new PasswordChangedEvent(), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task LockAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await LockCoreAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        await EnsureInitializedAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var profile = _data.Profile;
            if (profile is not null)
            {
                await CommitAsync(
                    profile with
                    {
                        IsLocked = true
                    },
                    new LogoutEvent(),
                    cancellationToken);
            }

            session.Clear();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task RecordSecretUpdatedAsync(string provider, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(provider))
        {
            throw new SecurityValidationException("Cần có tên nhà cung cấp để ghi nhật ký.");
        }

        await EnsureInitializedAsync(cancellationToken);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await CommitAsync(_data.Profile, new SecretUpdatedEvent(provider.Trim()), cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<bool> CompleteLoginAsync(
        SecurityProfile profile,
        CancellationToken cancellationToken)
    {
        var updated = profile with
        {
            FailedAttempts = 0,
            IsLocked = false,
            LastLoginAtUtc = DateTimeOffset.UtcNow,
            LockoutUntilUtc = null
        };
        await CommitAsync(updated, new LoginSucceededEvent(), cancellationToken);

        session.Establish();
        return true;
    }

    private async Task LockCoreAsync(CancellationToken cancellationToken)
    {
        if (!session.IsAuthenticated || session.IsLocked)
        {
            return;
        }

        var profile = RequireProfile() with
        {
            IsLocked = true
        };
        await CommitAsync(profile, new ApplicationLockedEvent(), cancellationToken);
        session.Lock();
    }

    private async Task CommitAsync(
        SecurityProfile? profile,
        SecurityEvent? securityEvent,
        CancellationToken cancellationToken)
    {
        var auditEntries = _data.AuditEntries;
        if (securityEvent is not null)
        {
            auditEntries = auditEntries
                .Prepend(SecurityAuditActions.Create(securityEvent))
                .Take(500)
                .ToArray();
        }

        var updated = new SecurityVaultData(profile, auditEntries);
        await repository.SaveAsync(updated, cancellationToken);
        _data = updated;
        if (securityEvent is not null)
        {
            eventPublisher.Publish(securityEvent);
        }
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (!_initialized)
        {
            await InitializeAsync(cancellationToken);
        }
    }

    private SecurityProfile RequireProfile() =>
        _data.Profile ?? throw new SecurityValidationException("Chưa cấu hình mật khẩu chính.");

    private static SecurityProfile RecordFailedAttempt(SecurityProfile profile)
    {
        var failedAttempts = profile.FailedAttempts == int.MaxValue
            ? int.MaxValue
            : profile.FailedAttempts + 1;
        DateTimeOffset? lockoutUntil = failedAttempts < 5
            ? null
            : DateTimeOffset.UtcNow.AddSeconds(
                Math.Min(300, 30 * Math.Pow(2, Math.Min(failedAttempts - 5, 4))));
        return profile with
        {
            FailedAttempts = failedAttempts,
            LockoutUntilUtc = lockoutUntil
        };
    }

    private static void EnsureNotLockedOut(SecurityProfile profile)
    {
        if (profile.LockoutUntilUtc is { } lockoutUntil && lockoutUntil > DateTimeOffset.UtcNow)
        {
            throw new SecurityValidationException(
                $"Bạn đã nhập sai quá nhiều lần. Hãy thử lại sau {lockoutUntil.ToLocalTime():HH:mm:ss}.");
        }
    }

    private static void ValidateProfile(SecurityProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        if (profile.Id == Guid.Empty
            || profile.FailedAttempts < 0
            || string.IsNullOrWhiteSpace(profile.PasswordHash)
            || string.IsNullOrWhiteSpace(profile.PasswordSalt)
            || profile.PasswordHint is null)
        {
            throw new SecurityStoreException("Hồ sơ bảo mật đã lưu không hợp lệ.");
        }
    }

    private static void ValidatePassword(SecureString password)
    {
        ValidatePasswordInput(password);
        if (password.Length != MasterPinLength)
        {
            throw new SecurityValidationException($"Mã PIN phải gồm đúng {MasterPinLength} chữ số.");
        }

        var passwordPointer = Marshal.SecureStringToGlobalAllocUnicode(password);
        try
        {
            for (var index = 0; index < password.Length; index++)
            {
                var character = (char)Marshal.ReadInt16(passwordPointer, index * sizeof(char));
                if (character is < '0' or > '9')
                {
                    throw new SecurityValidationException("Mã PIN chỉ được chứa các chữ số từ 0 đến 9.");
                }
            }
        }
        finally
        {
            Marshal.ZeroFreeGlobalAllocUnicode(passwordPointer);
        }
    }

    private static void ValidatePasswordInput(SecureString password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length > MaximumPasswordLength)
        {
            throw new SecurityValidationException($"Mật khẩu không được vượt quá {MaximumPasswordLength} ký tự.");
        }
    }

    private void ValidateConfirmation(SecureString password, SecureString confirmation)
    {
        ValidatePasswordInput(confirmation);
        if (!passwordHasher.AreEqual(password, confirmation))
        {
            throw new SecurityValidationException("Mật khẩu và phần xác nhận không khớp.");
        }
    }

    private static void ValidateHint(string passwordHint)
    {
        if (passwordHint is null || passwordHint.Length > MaximumHintLength)
        {
            throw new SecurityValidationException($"Gợi ý mật khẩu không được vượt quá {MaximumHintLength} ký tự.");
        }
    }

}
