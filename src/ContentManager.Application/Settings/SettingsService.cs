using System.Security;
using System.Text.Json;
using ContentManager.Domain.Settings;

namespace ContentManager.Application.Settings;

public sealed class SettingsService(
    IUserSettingsStore userSettingsStore,
    ISystemSettingsRepository systemSettingsRepository,
    ISettingsStore settingsStore,
    IDatabaseBackupRepository databaseBackupRepository,
    ICredentialStore credentialStore,
    IWebsiteDatabaseConnectionTester websiteDatabaseConnectionTester) : ISettingsService
{
    private const string GeneralKey = "general";
    private const string AppearanceKey = "appearance";
    private const string LogsKey = "logs";
    private const string AiProviderKey = "ai-provider";
    private const string PublishProviderKey = "publish-provider";
    private const string LegacyStorageKey = "storage";
    private const string SecurityKey = "security";
    private const string WebsiteKey = "website";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task InitializeRuntimeSettingsAsync(CancellationToken cancellationToken = default) =>
        LoadRuntimeSettingsAsync(cancellationToken);

    public async Task RefreshRuntimeSettingsAsync(CancellationToken cancellationToken = default)
    {
        var current = settingsStore.Current;
        var version = await systemSettingsRepository.GetVersionAsync(cancellationToken);
        if (!current.IsBusinessSettingsLoaded || version != current.Version)
        {
            await LoadRuntimeSettingsAsync(cancellationToken);
        }
    }

    public Task<UserSettings> GetUserSettingsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(settingsStore.Current.User);
    }

    public async Task SaveGeneralAsync(GeneralSettings settings, CancellationToken cancellationToken = default)
    {
        ValidateGeneral(settings);
        await SaveBusinessAsync(GeneralKey, settings, cancellationToken);
    }

    public async Task SaveAppearanceAsync(AppearanceSettings settings, CancellationToken cancellationToken = default)
    {
        ValidateAppearance(settings);
        await SaveBusinessAsync(AppearanceKey, settings, cancellationToken);
    }

    public async Task SaveLogsAsync(LogSettings settings, CancellationToken cancellationToken = default)
    {
        ValidateLogs(settings);
        await SaveBusinessAsync(LogsKey, settings, cancellationToken);
    }

    public async Task<BusinessSettings> GetBusinessSettingsAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = settingsStore.Current;
        if (!snapshot.IsBusinessSettingsLoaded)
        {
            throw new SettingsStoreException("Cài đặt thời gian chạy chưa được nạp. Hãy cấu hình và kiểm tra kết nối D1 trước.");
        }

        return snapshot.Business;
    }

    public Task<string> GetCloudflareD1AccountIdAsync(CancellationToken cancellationToken = default) =>
        userSettingsStore.ReadAsync(
            LocalSettingsKeys.CloudflareD1AccountId,
            string.Empty,
            cancellationToken);

    public async Task SaveCloudflareD1AccountIdAsync(
        string accountId,
        CancellationToken cancellationToken = default)
    {
        ValidateCloudflareAccountId(accountId);

        await userSettingsStore.WriteAsync(
            LocalSettingsKeys.CloudflareD1AccountId,
            accountId.Trim(),
            cancellationToken);
    }

    public Task SaveAiProviderAsync(
        AiProviderSettings settings,
        CancellationToken cancellationToken = default)
    {
        ValidateAiProvider(settings);
        return SaveBusinessAsync($"{AiProviderKey}/{settings.Provider}", settings, cancellationToken);
    }

    public Task SavePublishProviderAsync(
        PublishProviderSettings settings,
        CancellationToken cancellationToken = default)
    {
        ValidatePublishProvider(settings);
        return SaveBusinessAsync($"{PublishProviderKey}/{settings.Provider}", settings, cancellationToken);
    }

    public Task SaveStorageAsync(
        StorageProviderSettings settings,
        CancellationToken cancellationToken = default)
    {
        ValidateStorage(settings);
        return SaveBusinessAsync($"{LegacyStorageKey}/{settings.Provider}", settings, cancellationToken);
    }

    public Task SaveSecurityAsync(
        SecuritySettings settings,
        CancellationToken cancellationToken = default)
    {
        ValidateSecurity(settings);
        return SaveBusinessAsync(SecurityKey, settings, cancellationToken);
    }

    public Task SaveWebsiteAsync(
        WebsiteSettings settings,
        CancellationToken cancellationToken = default)
    {
        ValidateWebsite(settings);
        return SaveBusinessAsync($"{WebsiteKey}/{settings.Id:D}", settings, cancellationToken);
    }

    public async Task TestWebsiteDatabaseConnectionAsync(
        WebsiteDatabaseConnectionSettings settings,
        SecureString password,
        CancellationToken cancellationToken = default)
    {
        ValidateWebsiteDatabaseConnection(settings);
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length == 0)
        {
            throw new SettingsValidationException("Cần nhập mật khẩu database để kiểm tra kết nối.");
        }

        await websiteDatabaseConnectionTester.TestAsync(settings, password, cancellationToken);
    }

    public async Task<string> ExportAsync(CancellationToken cancellationToken = default)
    {
        var user = await GetUserSettingsAsync(cancellationToken);
        D1SettingsBackupV3? d1Settings = null;
        if (settingsStore.Current.IsBusinessSettingsLoaded)
        {
            var business = await GetBusinessSettingsAsync(cancellationToken);
            d1Settings = new D1SettingsBackupV3(
                user.General,
                user.Appearance,
                user.Logs,
                business.AiProviders,
                business.PublishProviders,
                business.Storages,
                business.Security,
                business.Websites);
        }

        var backup = new SettingsBackupV3(
            3,
            new LocalSettingsBackupV3(await GetCloudflareD1AccountIdAsync(cancellationToken)),
            d1Settings);
        return JsonSerializer.Serialize(backup, JsonOptions);
    }

    public async Task ImportAsync(string json, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new SettingsValidationException("Tệp sao lưu trống.");
        }

        int version;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("version", out var versionElement)
                || !versionElement.TryGetInt32(out version))
            {
                throw new SettingsValidationException("Tệp sao lưu thiếu phiên bản hợp lệ.");
            }
        }
        catch (JsonException exception)
        {
            throw new SettingsValidationException($"Tệp sao lưu không hợp lệ: {exception.Message}");
        }

        if (version == 1)
        {
            await ImportVersion1Async(json, cancellationToken);
            return;
        }

        if (version == 2)
        {
            await ImportVersion2Async(json, cancellationToken);
            return;
        }

        if (version == 3)
        {
            await ImportVersion3Async(json, cancellationToken);
            return;
        }

        throw new SettingsValidationException($"Phiên bản sao lưu {version} không được hỗ trợ.");
    }

    private async Task ImportVersion1Async(string json, CancellationToken cancellationToken)
    {
        SettingsBackup backup;
        try
        {
            backup = JsonSerializer.Deserialize<SettingsBackup>(json, JsonOptions)
                ?? throw new SettingsValidationException("Tệp sao lưu trống.");
        }
        catch (JsonException exception)
        {
            throw new SettingsValidationException($"Tệp sao lưu không hợp lệ: {exception.Message}");
        }

        if (backup.User is null
            || backup.Business is null
            || backup.User.General is null
            || backup.User.Appearance is null
            || backup.User.Logs is null
            || backup.Business.AiProviders is null
            || backup.Business.PublishProviders is null
            || backup.Business.Storages is null
            || backup.Business.Security is null
            || backup.Business.Website is null)
        {
            throw new SettingsValidationException("Tệp sao lưu thiếu một hoặc nhiều phần cài đặt.");
        }

        ValidateGeneral(backup.User.General);
        ValidateAppearance(backup.User.Appearance);
        ValidateLogs(backup.User.Logs);
        ValidateProfileCollections(
            backup.Business.AiProviders,
            backup.Business.PublishProviders,
            backup.Business.Storages,
            backup.Business.Websites);
        ValidateBackupProfiles(
            backup.Business.AiProviders,
            backup.Business.PublishProviders,
            backup.Business.Storages,
            backup.Business.Security,
            backup.Business.Websites);
        await UpsertD1SettingsAsync(
            backup.User.General,
            backup.User.Appearance,
            backup.User.Logs,
            backup.Business.AiProviders,
            backup.Business.PublishProviders,
            backup.Business.Storages,
            backup.Business.Security,
            backup.Business.Websites,
            cancellationToken);
        await RemoveLegacyLocalSettingsAsync(cancellationToken);
        await LoadRuntimeSettingsAsync(cancellationToken);
    }

    private async Task ImportVersion2Async(string json, CancellationToken cancellationToken)
    {
        SettingsBackupV2 backup;
        try
        {
            backup = JsonSerializer.Deserialize<SettingsBackupV2>(json, JsonOptions)
                ?? throw new SettingsValidationException("Tệp sao lưu trống.");
        }
        catch (JsonException exception)
        {
            throw new SettingsValidationException($"Tệp sao lưu không hợp lệ: {exception.Message}");
        }

        var local = backup.Local;
        var d1 = backup.D1;
        if (local?.StorageProviders is null
            || local.Appearance is null
            || local.Logs is null)
        {
            throw new SettingsValidationException("Tệp sao lưu thiếu phần local.");
        }

        ValidateOptionalCloudflareAccountId(local.CloudflareD1AccountId);
        ValidateAppearance(local.Appearance);
        ValidateLogs(local.Logs);
        if (d1 is null)
        {
            ValidateStorageProfiles(local.StorageProviders);
            await UpsertLocalConfigurationAsync(
                local.Appearance,
                local.Logs,
                local.StorageProviders,
                cancellationToken);
        }
        else
        {
            if (d1.General is null
                || d1.AiProviders is null
                || d1.PublishProviders is null
                || d1.Security is null
                || d1.Websites is null)
            {
                throw new SettingsValidationException("Tệp sao lưu thiếu một hoặc nhiều phần cài đặt D1.");
            }

            ValidateProfileCollections(
                d1.AiProviders,
                d1.PublishProviders,
                local.StorageProviders,
                d1.Websites);
            ValidateBackupProfiles(
                d1.AiProviders,
                d1.PublishProviders,
                local.StorageProviders,
                d1.Security,
                d1.Websites);
            ValidateGeneral(d1.General);
            await UpsertD1SettingsAsync(
                d1.General,
                local.Appearance,
                local.Logs,
                d1.AiProviders,
                d1.PublishProviders,
                local.StorageProviders,
                d1.Security,
                d1.Websites,
                cancellationToken);
        }

        await RestoreCloudflareAccountIdAsync(local.CloudflareD1AccountId, cancellationToken);
        await RemoveLegacyLocalSettingsAsync(cancellationToken);
        await ReloadRuntimeSettingsIfAvailableAsync(cancellationToken);
    }

    private async Task ImportVersion3Async(string json, CancellationToken cancellationToken)
    {
        SettingsBackupV3 backup;
        try
        {
            backup = JsonSerializer.Deserialize<SettingsBackupV3>(json, JsonOptions)
                ?? throw new SettingsValidationException("Tệp sao lưu trống.");
        }
        catch (JsonException exception)
        {
            throw new SettingsValidationException($"Tệp sao lưu không hợp lệ: {exception.Message}");
        }

        if (backup.Local is null)
        {
            throw new SettingsValidationException("Tệp sao lưu thiếu phần local.");
        }

        ValidateOptionalCloudflareAccountId(backup.Local.CloudflareD1AccountId);
        if (backup.D1 is null)
        {
            await RestoreCloudflareAccountIdAsync(
                backup.Local.CloudflareD1AccountId,
                cancellationToken);
            return;
        }

        var d1 = backup.D1;
        if (d1.General is null
            || d1.Appearance is null
            || d1.Logs is null
            || d1.AiProviders is null
            || d1.PublishProviders is null
            || d1.StorageProviders is null
            || d1.Security is null
            || d1.Websites is null)
        {
            throw new SettingsValidationException("Tệp sao lưu thiếu một hoặc nhiều phần cài đặt D1.");
        }

        ValidateGeneral(d1.General);
        ValidateAppearance(d1.Appearance);
        ValidateLogs(d1.Logs);
        ValidateProfileCollections(
            d1.AiProviders,
            d1.PublishProviders,
            d1.StorageProviders,
            d1.Websites);
        ValidateBackupProfiles(
            d1.AiProviders,
            d1.PublishProviders,
            d1.StorageProviders,
            d1.Security,
            d1.Websites);
        await UpsertD1SettingsAsync(
            d1.General,
            d1.Appearance,
            d1.Logs,
            d1.AiProviders,
            d1.PublishProviders,
            d1.StorageProviders,
            d1.Security,
            d1.Websites,
            cancellationToken);
        await RestoreCloudflareAccountIdAsync(
            backup.Local.CloudflareD1AccountId,
            cancellationToken);
        await RemoveLegacyLocalSettingsAsync(cancellationToken);
        await ReloadRuntimeSettingsIfAvailableAsync(cancellationToken);
    }

    private async Task RestoreCloudflareAccountIdAsync(
        string? accountId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accountId))
        {
            await userSettingsStore.RemoveAsync(
                LocalSettingsKeys.CloudflareD1AccountId,
                cancellationToken);
        }
        else
        {
            await SaveCloudflareD1AccountIdAsync(accountId, cancellationToken);
        }
    }

    private static void ValidateOptionalCloudflareAccountId(string? accountId)
    {
        if (!string.IsNullOrWhiteSpace(accountId))
        {
            ValidateCloudflareAccountId(accountId);
        }
    }

    private static void ValidateCloudflareAccountId(string accountId)
    {
        if (string.IsNullOrWhiteSpace(accountId) || accountId.Trim().Length > 32)
        {
            throw new SettingsValidationException("Cloudflare AccountId không hợp lệ.");
        }
    }

    private async Task ReloadRuntimeSettingsIfAvailableAsync(CancellationToken cancellationToken)
    {
        if (settingsStore.Current.IsBusinessSettingsLoaded)
        {
            await LoadRuntimeSettingsAsync(cancellationToken);
        }
    }

    private async Task RemoveLegacyLocalSettingsAsync(CancellationToken cancellationToken)
    {
        await userSettingsStore.RemoveAsync(GeneralKey, cancellationToken);
        await userSettingsStore.RemoveAsync(AppearanceKey, cancellationToken);
        await userSettingsStore.RemoveAsync(LogsKey, cancellationToken);
        await userSettingsStore.RemoveAsync(LocalSettingsKeys.LegacyStorageProviders, cancellationToken);
    }

    private static void ValidateBackupProfiles(
        IReadOnlyList<AiProviderSettings> aiProviders,
        IReadOnlyList<PublishProviderSettings> publishProviders,
        IReadOnlyList<StorageProviderSettings> storageProviders,
        SecuritySettings security,
        IReadOnlyList<WebsiteSettings> websites)
    {
        foreach (var aiProvider in aiProviders)
        {
            ValidateAiProvider(aiProvider);
        }

        foreach (var publishProvider in publishProviders)
        {
            ValidatePublishProvider(publishProvider);
        }

        foreach (var storage in storageProviders)
        {
            ValidateStorage(storage);
        }

        ValidateSecurity(security);
        foreach (var website in websites)
        {
            ValidateWebsite(website);
        }
    }

    private async Task UpsertD1SettingsAsync(
        GeneralSettings general,
        AppearanceSettings appearance,
        LogSettings logs,
        IReadOnlyList<AiProviderSettings> aiProviders,
        IReadOnlyList<PublishProviderSettings> publishProviders,
        IReadOnlyList<StorageProviderSettings> storageProviders,
        SecuritySettings security,
        IReadOnlyList<WebsiteSettings> websites,
        CancellationToken cancellationToken)
    {
        var timestamp = DateTime.UtcNow;
        var settingsToSave = aiProviders
            .Select(settings => CreateBusinessSetting($"{AiProviderKey}/{settings.Provider}", settings, timestamp))
            .Concat(publishProviders.Select(settings =>
                CreateBusinessSetting($"{PublishProviderKey}/{settings.Provider}", settings, timestamp)))
            .Concat(storageProviders.Select(settings =>
                CreateBusinessSetting($"{LegacyStorageKey}/{settings.Provider}", settings, timestamp)))
            .Append(CreateBusinessSetting(SecurityKey, security, timestamp))
            .Concat(websites.Select(settings =>
                CreateBusinessSetting($"{WebsiteKey}/{settings.Id:D}", settings, timestamp)))
            .Append(CreateBusinessSetting(GeneralKey, general, timestamp))
            .Append(CreateBusinessSetting(AppearanceKey, appearance, timestamp))
            .Append(CreateBusinessSetting(LogsKey, logs, timestamp))
            .ToArray();
        await systemSettingsRepository.UpsertAsync(settingsToSave, cancellationToken);
    }

    private async Task UpsertLocalConfigurationAsync(
        AppearanceSettings appearance,
        LogSettings logs,
        IReadOnlyList<StorageProviderSettings> storageProviders,
        CancellationToken cancellationToken)
    {
        var timestamp = DateTime.UtcNow;
        var settingsToSave = storageProviders
            .Select(settings => CreateBusinessSetting($"{LegacyStorageKey}/{settings.Provider}", settings, timestamp))
            .Append(CreateBusinessSetting(AppearanceKey, appearance, timestamp))
            .Append(CreateBusinessSetting(LogsKey, logs, timestamp))
            .ToArray();
        await systemSettingsRepository.UpsertAsync(settingsToSave, cancellationToken);
    }

    public async Task TestDatabaseConnectionAsync(CancellationToken cancellationToken = default)
    {
        await systemSettingsRepository.TestConnectionAsync(cancellationToken);
        await LoadRuntimeSettingsAsync(cancellationToken);
    }

    public Task BackupDatabaseAsync(string path, CancellationToken cancellationToken = default) =>
        databaseBackupRepository.ExportAsync(path, cancellationToken);

    public async Task RestoreDatabaseAsync(string path, CancellationToken cancellationToken = default)
    {
        await databaseBackupRepository.RestoreAsync(path, cancellationToken);
        await LoadRuntimeSettingsAsync(cancellationToken);
    }

    public bool HasCredential(string target) => credentialStore.Contains(target);

    public SecureString? ReadCredential(string target) => credentialStore.Read(target);

    public void SaveCredential(string target, SecureString secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (string.IsNullOrWhiteSpace(target))
        {
            throw new SettingsValidationException("Cần có tên thông tin xác thực.");
        }

        if (secret.Length == 0)
        {
            throw new SettingsValidationException("Vui lòng nhập giá trị trước khi lưu thông tin xác thực.");
        }

        credentialStore.Save(target, secret);
    }

    public void DeleteCredential(string target) => credentialStore.Delete(target);

    private async Task SaveBusinessAsync<T>(
        string key,
        T settings,
        CancellationToken cancellationToken)
    {
        var setting = CreateBusinessSetting(key, settings, DateTime.UtcNow);
        await systemSettingsRepository.UpsertAsync([setting], cancellationToken);
        await LoadRuntimeSettingsAsync(cancellationToken);
    }

    private static SystemSetting CreateBusinessSetting<T>(string key, T settings, DateTime timestamp) =>
        new(
            Guid.NewGuid(),
            "settings",
            key,
            JsonSerializer.Serialize(settings, JsonOptions),
            timestamp);

    private static bool HasSetting(IReadOnlyList<SystemSetting> settings, string key) =>
        settings.Any(setting =>
            string.Equals(setting.Category, "settings", StringComparison.Ordinal)
            && string.Equals(setting.Key, key, StringComparison.Ordinal));

    private async Task LoadRuntimeSettingsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<SystemSetting>? storedSettings = null;
        long version = 0;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var versionBeforeRead = await systemSettingsRepository.GetVersionAsync(cancellationToken);
            var rows = await systemSettingsRepository.GetAllAsync(cancellationToken);
            var versionAfterRead = await systemSettingsRepository.GetVersionAsync(cancellationToken);
            if (versionBeforeRead != versionAfterRead)
            {
                continue;
            }

            var legacyGeneral = await userSettingsStore.ReadAsync(
                GeneralKey,
                GeneralSettings.Default,
                cancellationToken);
            var legacyAppearance = await userSettingsStore.ReadAsync(
                AppearanceKey,
                AppearanceSettings.Default,
                cancellationToken);
            var legacyLogs = await userSettingsStore.ReadAsync(
                LogsKey,
                LogSettings.Default,
                cancellationToken);
            var legacyStorageProviders = await userSettingsStore.ReadAsync<IReadOnlyList<StorageProviderSettings>?>(
                LocalSettingsKeys.LegacyStorageProviders,
                null,
                cancellationToken);
            ValidateGeneral(legacyGeneral);
            ValidateAppearance(legacyAppearance);
            ValidateLogs(legacyLogs);
            if (legacyStorageProviders is not null)
            {
                ValidateStorageProfiles(legacyStorageProviders);
            }

            var timestamp = DateTime.UtcNow;
            var settingsToMigrate = new List<SystemSetting>();
            if (!HasSetting(rows, GeneralKey))
            {
                settingsToMigrate.Add(CreateBusinessSetting(GeneralKey, legacyGeneral, timestamp));
            }

            if (!HasSetting(rows, AppearanceKey))
            {
                settingsToMigrate.Add(CreateBusinessSetting(AppearanceKey, legacyAppearance, timestamp));
            }

            if (!HasSetting(rows, LogsKey))
            {
                settingsToMigrate.Add(CreateBusinessSetting(LogsKey, legacyLogs, timestamp));
            }

            if (legacyStorageProviders is not null)
            {
                settingsToMigrate.AddRange(legacyStorageProviders.Select(storage =>
                    CreateBusinessSetting($"{LegacyStorageKey}/{storage.Provider}", storage, timestamp)));
            }

            if (settingsToMigrate.Count > 0)
            {
                await systemSettingsRepository.UpsertAsync(settingsToMigrate, cancellationToken);
                await RemoveLegacyLocalSettingsAsync(cancellationToken);
                continue;
            }

            await RemoveLegacyLocalSettingsAsync(cancellationToken);
            storedSettings = rows;
            version = versionAfterRead;
            break;
        }

        if (storedSettings is null)
        {
            throw new SettingsStoreException("Cài đặt D1 thay đổi liên tục trong khi đang nạp. Vui lòng thử lại.");
        }

        var general = ReadStored(storedSettings, GeneralKey, GeneralSettings.Default);
        ValidateGeneral(general);
        var appearance = ReadStored(storedSettings, AppearanceKey, AppearanceSettings.Default);
        var logs = ReadStored(storedSettings, LogsKey, LogSettings.Default);
        ValidateAppearance(appearance);
        ValidateLogs(logs);
        var business = ReadBusinessSettings(storedSettings);
        settingsStore.Replace(new RuntimeSettingsSnapshot(
            version,
            true,
            new UserSettings(general, appearance, logs),
            business));
    }

    private static BusinessSettings ReadBusinessSettings(IReadOnlyList<SystemSetting> storedSettings)
    {
        var websites = ReadProfiles(
            storedSettings,
            WebsiteKey,
            BusinessSettings.Default.Websites,
            value => value.Id.ToString("D"));
        var hasWebsiteProfiles = storedSettings.Any(setting =>
            string.Equals(setting.Category, "settings", StringComparison.Ordinal)
            && setting.Key.StartsWith($"{WebsiteKey}/", StringComparison.Ordinal));
        if (!hasWebsiteProfiles)
        {
            var legacyWebsite = ReadStored(storedSettings, WebsiteKey, WebsiteSettings.Default);
            if (legacyWebsite != WebsiteSettings.Default)
            {
                websites = [legacyWebsite];
            }
        }

        if (websites.Count > 1)
        {
            websites = websites
                .Where(website => website != WebsiteSettings.Default)
                .ToArray();
        }

        var settings = new BusinessSettings(
            ReadProfiles(storedSettings, AiProviderKey, BusinessSettings.Default.AiProviders, value => value.Provider),
            ReadProfiles(storedSettings, PublishProviderKey, BusinessSettings.Default.PublishProviders, value => value.Provider),
            ReadProfiles(storedSettings, LegacyStorageKey, BusinessSettings.Default.Storages, value => value.Provider),
            ReadStored(storedSettings, SecurityKey, SecuritySettings.Default),
            websites.FirstOrDefault() ?? WebsiteSettings.Default,
            websites);
        ValidateProfileCollections(
            settings.AiProviders,
            settings.PublishProviders,
            settings.Storages,
            settings.Websites);
        foreach (var aiProvider in settings.AiProviders)
        {
            ValidateAiProvider(aiProvider);
        }

        foreach (var publishProvider in settings.PublishProviders)
        {
            ValidatePublishProvider(publishProvider);
        }

        foreach (var storage in settings.Storages)
        {
            ValidateStorage(storage);
        }

        ValidateSecurity(settings.Security);
        foreach (var website in settings.Websites)
        {
            ValidateWebsite(website);
        }

        return settings;
    }

    private static void ValidateStorageProfiles(IReadOnlyList<StorageProviderSettings> providers)
    {
        if (providers.Count == 0
            || providers.Select(provider => provider.Provider)
                .Distinct(StringComparer.Ordinal)
                .Count() != providers.Count)
        {
            throw new SettingsValidationException(
                "Cần có ít nhất một nhà cung cấp lưu trữ với tên duy nhất.");
        }

        foreach (var provider in providers)
        {
            ValidateStorage(provider);
        }
    }

    private static T ReadStored<T>(
        IReadOnlyList<SystemSetting> storedSettings,
        string key,
        T defaultValue)
    {
        var json = storedSettings.FirstOrDefault(setting =>
            string.Equals(setting.Category, "settings", StringComparison.Ordinal)
            && string.Equals(setting.Key, key, StringComparison.Ordinal))?.Value;

        if (json is null)
        {
            return defaultValue;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions)
                ?? throw new SettingsStoreException($"Cài đặt '{key}' được lưu đang trống.");
        }
        catch (JsonException exception)
        {
            throw new SettingsStoreException($"Cài đặt '{key}' được lưu không hợp lệ.", exception);
        }
    }

    private static IReadOnlyList<T> ReadProfiles<T>(
        IReadOnlyList<SystemSetting> storedSettings,
        string keyPrefix,
        IReadOnlyList<T> defaultProfiles,
        Func<T, string> getProvider)
    {
        var profiles = defaultProfiles.ToDictionary(getProvider, StringComparer.Ordinal);
        var storedProfiles = storedSettings.Where(setting =>
            string.Equals(setting.Category, "settings", StringComparison.Ordinal)
            && setting.Key.StartsWith($"{keyPrefix}/", StringComparison.Ordinal));

        foreach (var setting in storedProfiles)
        {
            try
            {
                var profile = JsonSerializer.Deserialize<T>(setting.Value, JsonOptions)
                    ?? throw new SettingsStoreException($"Cài đặt '{setting.Key}' được lưu đang trống.");
                var provider = getProvider(profile);
                if (string.IsNullOrWhiteSpace(provider))
                {
                    throw new SettingsStoreException($"Cài đặt '{setting.Key}' được lưu thiếu tên nhà cung cấp.");
                }

                profiles[provider] = profile;
            }
            catch (JsonException exception)
            {
                throw new SettingsStoreException($"Cài đặt '{setting.Key}' được lưu không hợp lệ.", exception);
            }
        }

        return profiles.Values.ToArray();
    }

    private static void ValidateGeneral(GeneralSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RequireOneOf(settings.Language, ["vi-VN", "en-US"], "Ngôn ngữ không được hỗ trợ.");
        RequireText(settings.StartupPage, "Cần chọn trang khởi động.");
    }

    private static void ValidateProfileCollections(
        IReadOnlyList<AiProviderSettings> aiProviders,
        IReadOnlyList<PublishProviderSettings> publishProviders,
        IReadOnlyList<StorageProviderSettings> storages,
        IReadOnlyList<WebsiteSettings> websites)
    {
        if (aiProviders.Count == 0
            || publishProviders.Count == 0
            || storages.Count == 0
            || websites.Count == 0)
        {
            throw new SettingsValidationException(
                "Cần có ít nhất một nhà cung cấp AI, xuất bản, lưu trữ và một website.");
        }

        if (aiProviders.Select(provider => provider.Provider).Distinct(StringComparer.Ordinal).Count() != aiProviders.Count
            || publishProviders.Select(provider => provider.Provider).Distinct(StringComparer.Ordinal).Count()
                != publishProviders.Count
            || storages.Select(provider => provider.Provider).Distinct(StringComparer.Ordinal).Count() != storages.Count
            || websites.Select(website => website.Id).Distinct().Count() != websites.Count)
        {
            throw new SettingsValidationException("Tên nhà cung cấp và mã website phải là duy nhất.");
        }
    }

    private static void ValidateAppearance(AppearanceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RequireOneOf(settings.Theme, ["Light", "Dark", "System"], "Chủ đề không được hỗ trợ.");
        if (settings.FontSize is < 10 or > 32)
        {
            throw new SettingsValidationException("Cỡ chữ phải nằm trong khoảng từ 10 đến 32.");
        }
    }

    private static void ValidateLogs(LogSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RequireOneOf(settings.Level, ["Verbose", "Debug", "Information", "Warning", "Error", "Fatal"],
            "Mức nhật ký không được hỗ trợ.");
    }

    private static void ValidateAiProvider(AiProviderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RequireOneOf(settings.Provider, ["OpenAI", "Claude", "Gemini", "DeepSeek"],
            "Nhà cung cấp AI không được hỗ trợ.");
        if (!double.IsFinite(settings.Temperature) || settings.Temperature is < 0 or > 2)
        {
            throw new SettingsValidationException("Mức sáng tạo của AI phải nằm trong khoảng từ 0 đến 2.");
        }

        if (settings.MaxTokens is < 1 or > 200000)
        {
            throw new SettingsValidationException("Số token tối đa phải nằm trong khoảng từ 1 đến 200000.");
        }

        if (settings.Enabled)
        {
            RequireText(settings.Model, "Cần nhập tên mô hình khi bật nhà cung cấp AI.");
        }
    }

    private static void ValidatePublishProvider(PublishProviderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RequireOneOf(settings.Provider, ["WordPress", "Ghost", "Nuxt", "Static Website", "Custom API"],
            "Nhà cung cấp xuất bản không được hỗ trợ.");
        if (settings.Enabled)
        {
            RequireHttpUrl(settings.Endpoint, "Vui lòng nhập địa chỉ HTTP hoặc HTTPS hợp lệ.");
        }
    }

    private static void ValidateStorage(StorageProviderSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RequireOneOf(settings.Provider, ["Local Storage", "Cloudflare R2", "AWS S3", "Azure Blob"],
            "Nhà cung cấp lưu trữ không được hỗ trợ.");
        if (!string.IsNullOrWhiteSpace(settings.Endpoint))
        {
            RequireHttpUrl(settings.Endpoint, "Vui lòng nhập endpoint HTTP hoặc HTTPS hợp lệ.");
        }

        if (settings.Enabled && settings.Provider != "Local Storage")
        {
            RequireText(settings.Bucket, "Cần nhập bucket hoặc vùng chứa.");
        }
    }

    private static void ValidateSecurity(SecuritySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.SessionTimeoutMinutes is < 1 or > 1440)
        {
            throw new SettingsValidationException("Thời gian phiên phải nằm trong khoảng từ 1 đến 1440 phút.");
        }

        if (settings.CredentialExpirationDays is < 1 or > 3650)
        {
            throw new SettingsValidationException("Thời hạn thông tin xác thực phải nằm trong khoảng từ 1 đến 3650 ngày.");
        }
    }

    private static void ValidateWebsite(WebsiteSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.Id == Guid.Empty
            && string.IsNullOrWhiteSpace(settings.Name)
            && string.IsNullOrWhiteSpace(settings.BaseUrl))
        {
            return;
        }

        RequireText(settings.Name, "Cần nhập tên website.");
        RequireHttpUrl(settings.BaseUrl, "Vui lòng nhập URL website HTTP hoặc HTTPS hợp lệ.");
        RequireText(settings.DefaultLanguage, "Cần chọn ngôn ngữ nội dung mặc định của website.");
        if (settings.DatabaseConnection is { } databaseConnection)
        {
            ValidateWebsiteDatabaseConnection(databaseConnection);
        }
    }

    private static void ValidateWebsiteDatabaseConnection(WebsiteDatabaseConnectionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        RequireText(settings.Host, "Cần nhập máy chủ database website.");
        if (settings.Port is < 1 or > 65535)
        {
            throw new SettingsValidationException("Cổng database phải nằm trong khoảng từ 1 đến 65535.");
        }

        RequireText(settings.Database, "Cần nhập tên database website.");
        RequireText(settings.Username, "Cần nhập tài khoản database website.");
    }

    private static void RequireHttpUrl(string value, string errorMessage)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new SettingsValidationException(errorMessage);
        }
    }

    private static void RequireText(string value, string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new SettingsValidationException(errorMessage);
        }
    }

    private static void RequireOneOf(string value, IReadOnlyCollection<string> allowedValues, string errorMessage)
    {
        if (!allowedValues.Contains(value, StringComparer.Ordinal))
        {
            throw new SettingsValidationException(errorMessage);
        }
    }
}
