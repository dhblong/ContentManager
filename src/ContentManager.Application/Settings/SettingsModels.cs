using System.Text.Json.Serialization;

namespace ContentManager.Application.Settings;

public sealed record GeneralSettings(
    string Language,
    bool AutoSave,
    bool AutoUpdate,
    string StartupPage,
    Guid? DefaultWebsiteId,
    bool CheckUpdatesOnStartup)
{
    public static GeneralSettings Default { get; } =
        new("vi-VN", true, true, "Home", null, true);
}

public sealed record AppearanceSettings(
    string Theme,
    double FontSize,
    bool SidebarExpanded,
    bool RememberOpenTabs,
    bool CompactMode)
{
    public static AppearanceSettings Default { get; } =
        new("Light", 14, true, true, false);
}

public sealed record AiProviderSettings(
    string Provider,
    string Model,
    double Temperature,
    int MaxTokens,
    bool Enabled)
{
    public static AiProviderSettings Default { get; } =
        new("OpenAI", string.Empty, 0.7, 2048, false);
}

public sealed record PublishProviderSettings(
    string Provider,
    string Endpoint,
    string Username,
    bool Enabled)
{
    public static PublishProviderSettings Default { get; } =
        new("WordPress", string.Empty, string.Empty, false);
}

public sealed record StorageProviderSettings(
    string Provider,
    string Bucket,
    string Region,
    bool Enabled)
{
    public string Endpoint { get; init; } = string.Empty;

    public static StorageProviderSettings Default { get; } =
        new("Local Storage", string.Empty, string.Empty, true);
}

public sealed record SecuritySettings(
    bool LockAfterInactivity,
    int SessionTimeoutMinutes,
    bool RememberLogin,
    bool EncryptLocalData,
    int CredentialExpirationDays)
{
    public static SecuritySettings Default { get; } =
        new(false, 30, false, true, 90);
}

public sealed record WebsiteSettings(
    Guid Id,
    string Name,
    string BaseUrl,
    string PublishProvider,
    string DefaultLanguage,
    string DefaultCategory)
{
    public WebsiteDatabaseConnectionSettings? DatabaseConnection { get; init; }

    public static WebsiteSettings Default { get; } =
        new(Guid.Empty, string.Empty, string.Empty, "WordPress", "vi-VN", string.Empty);
}

public sealed record WebsiteDatabaseConnectionSettings(
    string Host,
    int Port,
    string Database,
    string Username,
    bool UseSsl)
{
    public static WebsiteDatabaseConnectionSettings Default { get; } =
        new(string.Empty, 3306, string.Empty, string.Empty, true);
}

public sealed record LogSettings(string Level, bool EnableDebugMode)
{
    public static LogSettings Default { get; } = new("Information", false);
}

public sealed record UserSettings(
    GeneralSettings General,
    AppearanceSettings Appearance,
    LogSettings Logs)
{
    public static UserSettings Default { get; } =
        new(GeneralSettings.Default, AppearanceSettings.Default, LogSettings.Default);
}

public sealed record BusinessSettings(
    IReadOnlyList<AiProviderSettings> AiProviders,
    IReadOnlyList<PublishProviderSettings> PublishProviders,
    IReadOnlyList<StorageProviderSettings> Storages,
    SecuritySettings Security,
    WebsiteSettings Website,
    IReadOnlyList<WebsiteSettings>? WebsiteProfiles = null)
{
    [JsonIgnore]
    public IReadOnlyList<WebsiteSettings> Websites =>
        WebsiteProfiles ?? Array.AsReadOnly(new[] { Website });

    public static BusinessSettings Default { get; } =
        new(
            [
                AiProviderSettings.Default,
                new("Claude", string.Empty, 0.7, 2048, false),
                new("Gemini", string.Empty, 0.7, 2048, false),
                new("DeepSeek", string.Empty, 0.7, 2048, false)
            ],
            [
                PublishProviderSettings.Default,
                new("Ghost", string.Empty, string.Empty, false),
                new("Nuxt", string.Empty, string.Empty, false),
                new("Static Website", string.Empty, string.Empty, false),
                new("Custom API", string.Empty, string.Empty, false)
            ],
            [
                StorageProviderSettings.Default,
                new("Cloudflare R2", string.Empty, string.Empty, false),
                new("AWS S3", string.Empty, string.Empty, false),
                new("Azure Blob", string.Empty, string.Empty, false)
            ],
            SecuritySettings.Default,
            WebsiteSettings.Default,
            Array.AsReadOnly(new[] { WebsiteSettings.Default }));
}

public sealed record SettingsBackup(
    int Version,
    UserSettings User,
    BusinessSettings Business);

public sealed record LocalSettingsBackup(
    string? CloudflareD1AccountId,
    IReadOnlyList<StorageProviderSettings>? StorageProviders,
    AppearanceSettings? Appearance,
    LogSettings? Logs);

public sealed record D1SettingsBackup(
    GeneralSettings? General,
    IReadOnlyList<AiProviderSettings>? AiProviders,
    IReadOnlyList<PublishProviderSettings>? PublishProviders,
    SecuritySettings? Security,
    IReadOnlyList<WebsiteSettings>? Websites);

public sealed record SettingsBackupV2(
    int Version,
    LocalSettingsBackup? Local,
    D1SettingsBackup? D1);

public sealed record LocalSettingsBackupV3(string? CloudflareD1AccountId);

public sealed record D1SettingsBackupV3(
    GeneralSettings? General,
    AppearanceSettings? Appearance,
    LogSettings? Logs,
    IReadOnlyList<AiProviderSettings>? AiProviders,
    IReadOnlyList<PublishProviderSettings>? PublishProviders,
    IReadOnlyList<StorageProviderSettings>? StorageProviders,
    SecuritySettings? Security,
    IReadOnlyList<WebsiteSettings>? Websites);

public sealed record SettingsBackupV3(
    int Version,
    LocalSettingsBackupV3? Local,
    D1SettingsBackupV3? D1);
