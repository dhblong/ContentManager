using ContentManager.Domain.Security;

namespace ContentManager.Application.Security;

public abstract class SecurityEvent(string description) : EventArgs
{
    public DateTimeOffset CreatedAtUtc { get; } = DateTimeOffset.UtcNow;

    public string Description { get; } = description;
}

public sealed class LoginSucceededEvent() : SecurityEvent("Đăng nhập thành công");

public sealed class LoginFailedEvent() : SecurityEvent("Đăng nhập thất bại");

public sealed class PasswordChangedEvent() : SecurityEvent("Đã đổi mật khẩu chính");

public sealed class ApplicationLockedEvent() : SecurityEvent("Đã khóa ứng dụng");

public sealed class ApplicationUnlockedEvent() : SecurityEvent("Đã mở khóa ứng dụng");

public sealed class LogoutEvent() : SecurityEvent("Chủ sở hữu đã đăng xuất");

public sealed class SecretUpdatedEvent(string provider) : SecurityEvent($"Đã cập nhật thông tin xác thực cho {provider}");

public sealed class SecurityEventPublisher : ISecurityEventPublisher
{
    public event EventHandler<SecurityEvent>? EventPublished;

    public void Publish(SecurityEvent securityEvent) =>
        EventPublished?.Invoke(this, securityEvent);
}

public static class SecurityAuditActions
{
    public static SecurityAuditLogEntry Create(SecurityEvent securityEvent) =>
        new(Guid.NewGuid(), securityEvent.GetType().Name, securityEvent.Description, securityEvent.CreatedAtUtc);
}
