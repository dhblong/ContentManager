using System.Security;
using ContentManager.Application.Settings;

namespace ContentManager.Controllers;

public sealed class SettingsController(
    ISettingsService settingsService,
    ISettingsBackupFileStore backupFileStore,
    ILogMaintenanceService logMaintenanceService)
{
    public Task<UserSettings> GetUserSettingsAsync(CancellationToken cancellationToken = default) =>
        settingsService.GetUserSettingsAsync(cancellationToken);

    public Task SaveGeneralAsync(GeneralSettings settings, CancellationToken cancellationToken = default) =>
        settingsService.SaveGeneralAsync(settings, cancellationToken);

    public Task SaveAppearanceAsync(
        AppearanceSettings settings,
        CancellationToken cancellationToken = default) =>
        settingsService.SaveAppearanceAsync(settings, cancellationToken);

    public Task SaveLogsAsync(LogSettings settings, CancellationToken cancellationToken = default) =>
        settingsService.SaveLogsAsync(settings, cancellationToken);

    public Task<BusinessSettings> GetBusinessSettingsAsync(CancellationToken cancellationToken = default) =>
        settingsService.GetBusinessSettingsAsync(cancellationToken);

    public Task<string> GetCloudflareD1AccountIdAsync(CancellationToken cancellationToken = default) =>
        settingsService.GetCloudflareD1AccountIdAsync(cancellationToken);

    public Task SaveCloudflareD1AccountIdAsync(
        string accountId,
        CancellationToken cancellationToken = default) =>
        settingsService.SaveCloudflareD1AccountIdAsync(accountId, cancellationToken);

    public Task SaveAiProviderAsync(
        AiProviderSettings settings,
        CancellationToken cancellationToken = default) =>
        settingsService.SaveAiProviderAsync(settings, cancellationToken);

    public Task SavePublishProviderAsync(
        PublishProviderSettings settings,
        CancellationToken cancellationToken = default) =>
        settingsService.SavePublishProviderAsync(settings, cancellationToken);

    public Task SaveStorageAsync(
        StorageProviderSettings settings,
        CancellationToken cancellationToken = default) =>
        settingsService.SaveStorageAsync(settings, cancellationToken);

    public Task SaveSecurityAsync(
        SecuritySettings settings,
        CancellationToken cancellationToken = default) =>
        settingsService.SaveSecurityAsync(settings, cancellationToken);

    public Task SaveWebsiteAsync(
        WebsiteSettings settings,
        CancellationToken cancellationToken = default) =>
        settingsService.SaveWebsiteAsync(settings, cancellationToken);

    public Task TestWebsiteDatabaseConnectionAsync(
        WebsiteDatabaseConnectionSettings settings,
        SecureString password,
        CancellationToken cancellationToken = default) =>
        settingsService.TestWebsiteDatabaseConnectionAsync(settings, password, cancellationToken);

    public Task<string> ExportAsync(CancellationToken cancellationToken = default) =>
        settingsService.ExportAsync(cancellationToken);

    public Task ImportAsync(string json, CancellationToken cancellationToken = default) =>
        settingsService.ImportAsync(json, cancellationToken);

    public async Task ExportToFileAsync(string path, CancellationToken cancellationToken = default)
    {
        var json = await settingsService.ExportAsync(cancellationToken);
        await backupFileStore.WriteAsync(path, json, cancellationToken);
    }

    public async Task ImportFromFileAsync(string path, CancellationToken cancellationToken = default)
    {
        var json = await backupFileStore.ReadAsync(path, cancellationToken);
        await settingsService.ImportAsync(json, cancellationToken);
    }

    public Task TestDatabaseConnectionAsync(CancellationToken cancellationToken = default) =>
        settingsService.TestDatabaseConnectionAsync(cancellationToken);

    public Task BackupDatabaseAsync(string path, CancellationToken cancellationToken = default) =>
        settingsService.BackupDatabaseAsync(path, cancellationToken);

    public Task RestoreDatabaseAsync(string path, CancellationToken cancellationToken = default) =>
        settingsService.RestoreDatabaseAsync(path, cancellationToken);

    public bool HasCredential(string target) => settingsService.HasCredential(target);

    public SecureString? ReadCredential(string target) => settingsService.ReadCredential(target);

    public void SaveCredential(string target, SecureString secret) =>
        settingsService.SaveCredential(target, secret);

    public void DeleteCredential(string target) => settingsService.DeleteCredential(target);

    public string LogFolderPath => logMaintenanceService.LogFolderPath;

    public void OpenLogFolder() => logMaintenanceService.OpenFolder();

    public int ClearArchivedLogs() => logMaintenanceService.ClearArchivedLogs();
}
