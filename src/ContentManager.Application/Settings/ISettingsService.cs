using System.Security;

namespace ContentManager.Application.Settings;

public interface ISettingsService
{
    Task InitializeRuntimeSettingsAsync(CancellationToken cancellationToken = default);

    Task RefreshRuntimeSettingsAsync(CancellationToken cancellationToken = default);

    Task<UserSettings> GetUserSettingsAsync(CancellationToken cancellationToken = default);

    Task SaveGeneralAsync(GeneralSettings settings, CancellationToken cancellationToken = default);

    Task SaveAppearanceAsync(AppearanceSettings settings, CancellationToken cancellationToken = default);

    Task SaveLogsAsync(LogSettings settings, CancellationToken cancellationToken = default);

    Task<BusinessSettings> GetBusinessSettingsAsync(CancellationToken cancellationToken = default);

    Task<string> GetCloudflareD1AccountIdAsync(CancellationToken cancellationToken = default);

    Task SaveCloudflareD1AccountIdAsync(string accountId, CancellationToken cancellationToken = default);

    Task SaveAiProviderAsync(AiProviderSettings settings, CancellationToken cancellationToken = default);

    Task SavePublishProviderAsync(PublishProviderSettings settings, CancellationToken cancellationToken = default);

    Task SaveStorageAsync(StorageProviderSettings settings, CancellationToken cancellationToken = default);

    Task SaveSecurityAsync(SecuritySettings settings, CancellationToken cancellationToken = default);

    Task SaveWebsiteAsync(WebsiteSettings settings, CancellationToken cancellationToken = default);

    Task TestWebsiteDatabaseConnectionAsync(
        WebsiteDatabaseConnectionSettings settings,
        SecureString password,
        CancellationToken cancellationToken = default);

    Task<string> ExportAsync(CancellationToken cancellationToken = default);

    Task ImportAsync(string json, CancellationToken cancellationToken = default);

    Task TestDatabaseConnectionAsync(CancellationToken cancellationToken = default);

    Task BackupDatabaseAsync(string path, CancellationToken cancellationToken = default);

    Task RestoreDatabaseAsync(string path, CancellationToken cancellationToken = default);

    bool HasCredential(string target);

    SecureString? ReadCredential(string target);

    void SaveCredential(string target, SecureString secret);

    void DeleteCredential(string target);
}
