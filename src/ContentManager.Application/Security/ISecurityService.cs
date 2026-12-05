using System.Security;
using ContentManager.Domain.Security;

namespace ContentManager.Application.Security;

public interface ISecurityService
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task<SecurityProfile?> GetProfileAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SecurityAuditLogEntry>> GetAuditEntriesAsync(CancellationToken cancellationToken = default);

    Task CreateMasterPasswordAsync(
        SecureString password,
        SecureString confirmation,
        string passwordHint,
        CancellationToken cancellationToken = default);

    Task<bool> LoginAsync(
        SecureString password,
        CancellationToken cancellationToken = default);

    Task<bool> UnlockAsync(SecureString password, CancellationToken cancellationToken = default);

    Task ChangePasswordAsync(
        SecureString currentPassword,
        SecureString newPassword,
        SecureString confirmation,
        string passwordHint,
        CancellationToken cancellationToken = default);

    Task LockAsync(CancellationToken cancellationToken = default);

    Task LogoutAsync(CancellationToken cancellationToken = default);

    Task RecordSecretUpdatedAsync(string provider, CancellationToken cancellationToken = default);
}
