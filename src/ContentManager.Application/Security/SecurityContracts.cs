using System.Security;
using ContentManager.Domain.Security;

namespace ContentManager.Application.Security;

public sealed record SecurityVaultData(
    SecurityProfile? Profile,
    IReadOnlyList<SecurityAuditLogEntry> AuditEntries)
{
    public static SecurityVaultData Empty { get; } = new(null, []);
}

public interface ISecurityRepository
{
    Task<SecurityVaultData> LoadAsync(CancellationToken cancellationToken = default);

    Task SaveAsync(SecurityVaultData data, CancellationToken cancellationToken = default);
}

public interface IEncryptionService
{
    byte[] Protect(byte[] plaintext);

    byte[] Unprotect(byte[] ciphertext);
}

public sealed record PasswordDigest(string Salt, string Hash);

public interface IPasswordHasher
{
    PasswordDigest Hash(SecureString password);

    bool Verify(SecureString password, string salt, string hash);

    bool AreEqual(SecureString left, SecureString right);
}

public interface ISecuritySession
{
    bool IsAuthenticated { get; }

    bool IsLocked { get; }

    DateTimeOffset? LoginTimeUtc { get; }

    event EventHandler<SecuritySessionChangedEventArgs>? Changed;

    void Establish();

    void Lock();

    void Unlock();

    void Clear();

}

public interface ISecurityEventPublisher
{
    event EventHandler<SecurityEvent>? EventPublished;

    void Publish(SecurityEvent securityEvent);
}
