using System.Security;
using ContentManager.Application.Security;
using ContentManager.Domain.Security;

namespace ContentManager.Controllers;

public sealed class SecurityController(ISecurityService securityService)
{
    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        securityService.InitializeAsync(cancellationToken);

    public Task<SecurityProfile?> GetProfileAsync(CancellationToken cancellationToken = default) =>
        securityService.GetProfileAsync(cancellationToken);

    public Task<IReadOnlyList<SecurityAuditLogEntry>> GetAuditEntriesAsync(
        CancellationToken cancellationToken = default) =>
        securityService.GetAuditEntriesAsync(cancellationToken);

    public Task CreateMasterPasswordAsync(
        SecureString password,
        SecureString confirmation,
        string passwordHint,
        CancellationToken cancellationToken = default) =>
        securityService.CreateMasterPasswordAsync(
            password,
            confirmation,
            passwordHint,
            cancellationToken);

    public Task<bool> LoginAsync(
        SecureString password,
        CancellationToken cancellationToken = default) =>
        securityService.LoginAsync(password, cancellationToken);

    public Task<bool> UnlockAsync(SecureString password, CancellationToken cancellationToken = default) =>
        securityService.UnlockAsync(password, cancellationToken);

    public Task ChangePasswordAsync(
        SecureString currentPassword,
        SecureString newPassword,
        SecureString confirmation,
        string passwordHint,
        CancellationToken cancellationToken = default) =>
        securityService.ChangePasswordAsync(
            currentPassword,
            newPassword,
            confirmation,
            passwordHint,
            cancellationToken);

    public Task LockAsync(CancellationToken cancellationToken = default) =>
        securityService.LockAsync(cancellationToken);

    public Task LogoutAsync(CancellationToken cancellationToken = default) =>
        securityService.LogoutAsync(cancellationToken);

    public Task RecordSecretUpdatedAsync(string provider, CancellationToken cancellationToken = default) =>
        securityService.RecordSecretUpdatedAsync(provider, cancellationToken);
}
