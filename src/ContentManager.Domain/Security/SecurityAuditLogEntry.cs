namespace ContentManager.Domain.Security;

public sealed record SecurityAuditLogEntry(
    Guid Id,
    string Action,
    string Description,
    DateTimeOffset CreatedAtUtc);
