namespace ContentManager.Domain.Settings;

public sealed record SystemSetting(
    Guid Id,
    string Category,
    string Key,
    string Value,
    DateTime UpdatedAtUtc);
