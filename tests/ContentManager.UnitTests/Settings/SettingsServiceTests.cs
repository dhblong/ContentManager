using System.Security;
using System.Text.Json;
using ContentManager.Application.Settings;
using ContentManager.Domain.Settings;

namespace ContentManager.UnitTests.Settings;

public sealed class SettingsServiceTests
{
    [Fact]
    public async Task SaveGeneralAsync_RejectsUnsupportedLanguageWithoutWriting()
    {
        var fixture = new Fixture();

        var exception = await Assert.ThrowsAsync<SettingsValidationException>(() =>
            fixture.Service.SaveGeneralAsync(
                new GeneralSettings("fr-FR", true, true, "Home", null, true)));

        Assert.Equal("Ngôn ngữ không được hỗ trợ.", exception.Message);
        Assert.Empty(fixture.UserStore.Values);
    }

    [Fact]
    public async Task SaveAppearanceAsync_RejectsFontSizeOutsideSupportedRange()
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<SettingsValidationException>(() =>
            fixture.Service.SaveAppearanceAsync(
                new AppearanceSettings("Light", 33, true, true, false)));

        Assert.Empty(fixture.UserStore.Values);
    }

    [Fact]
    public async Task SaveAiProviderAsync_PersistsNonSecretSettingsInRepository()
    {
        var fixture = new Fixture();
        var settings = new AiProviderSettings("OpenAI", "gpt-4.1", 0.3, 4096, true);

        await fixture.Service.SaveAiProviderAsync(settings);

        var savedSetting = Assert.Single(
            fixture.SystemSettings.Settings,
            setting => setting.Key == "ai-provider/OpenAI");
        Assert.Equal("settings", savedSetting.Category);
        Assert.Equal("ai-provider/OpenAI", savedSetting.Key);
        Assert.Equal(settings, JsonSerializer.Deserialize<AiProviderSettings>(
            savedSetting.Value,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    [Fact]
    public async Task SaveAiProviderAsync_PreservesSeparateProviderProfiles()
    {
        var fixture = new Fixture();

        await fixture.Service.SaveAiProviderAsync(
            new AiProviderSettings("OpenAI", "gpt-4.1", 0.7, 2048, true));
        await fixture.Service.SaveAiProviderAsync(
            new AiProviderSettings("Claude", "claude-sonnet", 0.4, 4096, true));

        var settings = await fixture.Service.GetBusinessSettingsAsync();

        Assert.Equal("gpt-4.1", Assert.Single(settings.AiProviders, profile => profile.Provider == "OpenAI").Model);
        Assert.Equal("claude-sonnet", Assert.Single(settings.AiProviders, profile => profile.Provider == "Claude").Model);
    }

    [Fact]
    public async Task SaveGeneralAsync_PersistsToDatabaseAndUpdatesConfigurationCenter()
    {
        var fixture = new Fixture();
        var settings = new GeneralSettings("en-US", false, false, "Websites", null, false);

        await fixture.Service.SaveGeneralAsync(settings);

        Assert.Equal(settings, fixture.SettingsStore.General);
        Assert.Contains(fixture.SystemSettings.Settings, setting => setting.Key == "general");
    }

    [Fact]
    public async Task SaveAppearanceAndLogsAsync_PersistsToD1AndNotLocalSettings()
    {
        var fixture = new Fixture();
        var appearance = new AppearanceSettings("Dark", 16, false, true, true);
        var logs = new LogSettings("Warning", true);

        await fixture.Service.SaveAppearanceAsync(appearance);
        await fixture.Service.SaveLogsAsync(logs);

        Assert.Equal(
            appearance,
            JsonSerializer.Deserialize<AppearanceSettings>(
                Assert.Single(fixture.SystemSettings.Settings, setting => setting.Key == "appearance").Value,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(
            logs,
            JsonSerializer.Deserialize<LogSettings>(
                Assert.Single(fixture.SystemSettings.Settings, setting => setting.Key == "logs").Value,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Empty(fixture.UserStore.Values);
    }

    [Fact]
    public async Task SaveCloudflareD1AccountIdAsync_PersistsOnlyInLocalSettings()
    {
        var fixture = new Fixture();

        await fixture.Service.SaveCloudflareD1AccountIdAsync(" account-id ");

        Assert.Equal("account-id", fixture.UserStore.Values[LocalSettingsKeys.CloudflareD1AccountId]);
        Assert.Empty(fixture.SystemSettings.Settings);
    }

    [Fact]
    public async Task SaveStorageAsync_PersistsEndpointInD1WithoutWritingLocally()
    {
        var fixture = new Fixture();
        var settings = new StorageProviderSettings("Cloudflare R2", "content", "auto", true)
        {
            Endpoint = "https://example.r2.cloudflarestorage.com"
        };

        await fixture.Service.SaveStorageAsync(settings);

        var stored = Assert.Single(
            fixture.SystemSettings.Settings,
            setting => setting.Key == "storage/Cloudflare R2");
        Assert.Equal(settings, JsonSerializer.Deserialize<StorageProviderSettings>(
            stored.Value,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Empty(fixture.UserStore.Values);
    }

    [Fact]
    public async Task SaveWebsiteAsync_PersistsRemoteDatabaseSettingsInD1()
    {
        var fixture = new Fixture();
        var settings = new WebsiteSettings(
            Guid.NewGuid(),
            "Example",
            "https://example.com",
            "WordPress",
            "vi-VN",
            string.Empty)
        {
            DatabaseConnection = new WebsiteDatabaseConnectionSettings(
                "db.example.com",
                3306,
                "content",
                "app_user",
                true)
        };

        await fixture.Service.SaveWebsiteAsync(settings);

        var stored = Assert.Single(
            fixture.SystemSettings.Settings,
            setting => setting.Key == $"website/{settings.Id:D}");
        Assert.Equal(
            settings.DatabaseConnection,
            JsonSerializer.Deserialize<WebsiteSettings>(
                stored.Value,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))?.DatabaseConnection);
    }

    [Fact]
    public async Task TestWebsiteDatabaseConnectionAsync_DelegatesValidatedSettingsAndSecret()
    {
        var fixture = new Fixture();
        var settings = new WebsiteDatabaseConnectionSettings(
            "db.example.com",
            3306,
            "content",
            "app_user",
            true);
        using var password = new SecureString();
        password.AppendChar('p');
        password.MakeReadOnly();

        await fixture.Service.TestWebsiteDatabaseConnectionAsync(settings, password);

        Assert.Equal(settings, fixture.DatabaseConnectionTester.Settings);
        Assert.Same(password, fixture.DatabaseConnectionTester.Password);
    }

    [Fact]
    public async Task TestWebsiteDatabaseConnectionAsync_RejectsInvalidPortBeforeConnecting()
    {
        var fixture = new Fixture();
        var settings = new WebsiteDatabaseConnectionSettings(
            "db.example.com",
            70000,
            "content",
            "app_user",
            true);
        using var password = new SecureString();
        password.AppendChar('p');
        password.MakeReadOnly();

        await Assert.ThrowsAsync<SettingsValidationException>(() =>
            fixture.Service.TestWebsiteDatabaseConnectionAsync(settings, password));

        Assert.Null(fixture.DatabaseConnectionTester.Settings);
    }

    [Fact]
    public async Task ExportAsync_SeparatesLocalSettingsFromD1AndExcludesSecrets()
    {
        var fixture = new Fixture();
        await fixture.Service.InitializeRuntimeSettingsAsync();
        await fixture.Service.SaveCloudflareD1AccountIdAsync("account-id");
        await fixture.Service.SaveStorageAsync(
            new StorageProviderSettings("Cloudflare R2", "content", "auto", true)
            {
                Endpoint = "https://example.r2.cloudflarestorage.com"
            });

        var json = await fixture.Service.ExportAsync();
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var storageProviders = root.GetProperty("d1").GetProperty("storageProviders").EnumerateArray().ToArray();

        Assert.Equal(3, root.GetProperty("version").GetInt32());
        Assert.Equal("account-id", root.GetProperty("local").GetProperty("cloudflareD1AccountId").GetString());
        Assert.Equal(
            "https://example.r2.cloudflarestorage.com",
            Assert.Single(
                storageProviders,
                provider => provider.GetProperty("provider").GetString() == "Cloudflare R2")
                .GetProperty("endpoint")
                .GetString());
        Assert.False(root.TryGetProperty("business", out _));
        Assert.False(root.GetProperty("local").TryGetProperty("storageProviders", out _));
    }

    [Fact]
    public async Task ExportAsync_ExportsLocalSettingsWhenD1IsUnavailable()
    {
        var fixture = new Fixture();
        await fixture.Service.SaveCloudflareD1AccountIdAsync("account-id");

        var json = await fixture.Service.ExportAsync();
        using var document = JsonDocument.Parse(json);

        Assert.Equal("account-id", document.RootElement
            .GetProperty("local")
            .GetProperty("cloudflareD1AccountId")
            .GetString());
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("d1").ValueKind);
    }

    [Fact]
    public async Task ImportAsync_V2MigratesLegacyLocalSettingsIntoD1()
    {
        var fixture = new Fixture();
        var storage = new StorageProviderSettings("Cloudflare R2", "content", "auto", true)
        {
            Endpoint = "https://example.r2.cloudflarestorage.com"
        };
        var backup = new SettingsBackupV2(
            2,
            new LocalSettingsBackup(
                "account-id",
                [storage],
                AppearanceSettings.Default,
                LogSettings.Default),
            new D1SettingsBackup(
                GeneralSettings.Default,
                BusinessSettings.Default.AiProviders,
                BusinessSettings.Default.PublishProviders,
                SecuritySettings.Default,
                BusinessSettings.Default.Websites));

        await fixture.Service.ImportAsync(JsonSerializer.Serialize(
            backup,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        Assert.Equal("account-id", fixture.UserStore.Values[LocalSettingsKeys.CloudflareD1AccountId]);
        Assert.Equal(
            storage,
            JsonSerializer.Deserialize<StorageProviderSettings>(
                Assert.Single(fixture.SystemSettings.Settings, setting => setting.Key == "storage/Cloudflare R2").Value,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.DoesNotContain(LocalSettingsKeys.LegacyStorageProviders, fixture.UserStore.Values.Keys);
    }

    [Fact]
    public async Task ImportAsync_V1StoresAllConfigurationInD1()
    {
        var fixture = new Fixture();
        var storage = new StorageProviderSettings("Cloudflare R2", "content", "auto", true)
        {
            Endpoint = "https://example.r2.cloudflarestorage.com"
        };
        var backup = new SettingsBackup(
            1,
            UserSettings.Default,
            BusinessSettings.Default with { Storages = [storage] });

        await fixture.Service.ImportAsync(JsonSerializer.Serialize(
            backup,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        Assert.Equal(
            storage,
            JsonSerializer.Deserialize<StorageProviderSettings>(
                Assert.Single(fixture.SystemSettings.Settings, setting => setting.Key == "storage/Cloudflare R2").Value,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Contains(fixture.SystemSettings.Settings, setting => setting.Key == "appearance");
        Assert.Contains(fixture.SystemSettings.Settings, setting => setting.Key == "logs");
        Assert.DoesNotContain(LocalSettingsKeys.LegacyStorageProviders, fixture.UserStore.Values.Keys);
    }

    [Fact]
    public async Task ImportAsync_V2ClearsLocalD1AccountIdWhenBackupDoesNotHaveOne()
    {
        var fixture = new Fixture();
        await fixture.Service.SaveCloudflareD1AccountIdAsync("existing-account");
        var backup = new SettingsBackupV2(
            2,
            new LocalSettingsBackup(
                null,
                BusinessSettings.Default.Storages,
                AppearanceSettings.Default,
                LogSettings.Default),
            new D1SettingsBackup(
                GeneralSettings.Default,
                BusinessSettings.Default.AiProviders,
                BusinessSettings.Default.PublishProviders,
                SecuritySettings.Default,
                BusinessSettings.Default.Websites));

        await fixture.Service.ImportAsync(JsonSerializer.Serialize(
            backup,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        Assert.DoesNotContain(LocalSettingsKeys.CloudflareD1AccountId, fixture.UserStore.Values.Keys);
    }

    [Fact]
    public async Task ImportAsync_V2LocalOnlyMigratesLocalSettingsWithoutOverwritingOtherD1Settings()
    {
        var fixture = new Fixture();
        await fixture.Service.InitializeRuntimeSettingsAsync();
        await fixture.Service.SaveAiProviderAsync(
            new AiProviderSettings("OpenAI", "gpt-4.1", 0.3, 4096, true));
        var existingD1Settings = fixture.SystemSettings.Settings.ToArray();
        var backup = new SettingsBackupV2(
            2,
            new LocalSettingsBackup(
                "local-account",
                BusinessSettings.Default.Storages,
                AppearanceSettings.Default,
                LogSettings.Default),
            null);

        await fixture.Service.ImportAsync(JsonSerializer.Serialize(
            backup,
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        Assert.Contains(fixture.SystemSettings.Settings, setting => setting.Key == "appearance");
        Assert.Contains(fixture.SystemSettings.Settings, setting => setting.Key == "logs");
        Assert.Contains(fixture.SystemSettings.Settings, setting => setting.Key == "storage/Cloudflare R2");
        Assert.Contains(
            existingD1Settings.Single(setting => setting.Key == "ai-provider/OpenAI"),
            fixture.SystemSettings.Settings);
        Assert.Equal(
            "gpt-4.1",
            Assert.Single(fixture.SettingsStore.AiProviders, profile => profile.Provider == "OpenAI").Model);
    }

    [Fact]
    public async Task InitializeRuntimeSettingsAsync_MigratesLegacyLocalConfigurationToD1AndRemovesItLocally()
    {
        var fixture = new Fixture();
        var appearance = new AppearanceSettings("Dark", 16, false, true, true);
        var logs = new LogSettings("Warning", true);
        var storage = new StorageProviderSettings("Cloudflare R2", "content", "auto", true)
        {
            Endpoint = "https://example.r2.cloudflarestorage.com"
        };
        fixture.UserStore.Values[LocalSettingsKeys.LegacyStorageProviders] = new[] { storage };
        fixture.UserStore.Values["appearance"] = appearance;
        fixture.UserStore.Values["logs"] = logs;

        await fixture.Service.InitializeRuntimeSettingsAsync();

        Assert.Equal(appearance, fixture.SettingsStore.Current.User.Appearance);
        Assert.Equal(logs, fixture.SettingsStore.Current.User.Logs);
        Assert.Equal(
            storage,
            JsonSerializer.Deserialize<StorageProviderSettings>(
                Assert.Single(fixture.SystemSettings.Settings, setting => setting.Key == "storage/Cloudflare R2").Value,
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Empty(fixture.UserStore.Values);
    }

    [Fact]
    public async Task RefreshRuntimeSettingsAsync_ReloadsWhenDatabaseVersionChanges()
    {
        var fixture = new Fixture();
        await fixture.Service.InitializeRuntimeSettingsAsync();
        await fixture.SystemSettings.UpsertAsync(
        [
            new SystemSetting(
                Guid.NewGuid(),
                "settings",
                "ai-provider/OpenAI",
                JsonSerializer.Serialize(
                    new AiProviderSettings("OpenAI", "gpt-4.1", 0.6, 4096, true),
                    new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                DateTime.UtcNow)
        ]);

        await fixture.Service.RefreshRuntimeSettingsAsync();

        Assert.Equal(fixture.SystemSettings.Version, fixture.SettingsStore.Current.Version);
        Assert.Equal(
            "gpt-4.1",
            Assert.Single(fixture.SettingsStore.AiProviders, profile => profile.Provider == "OpenAI").Model);
    }

    [Theory]
    [InlineData(-0.1, 2048)]
    [InlineData(0.7, 0)]
    public async Task SaveAiProviderAsync_RejectsInvalidModelParameters(double temperature, int maxTokens)
    {
        var fixture = new Fixture();

        await Assert.ThrowsAsync<SettingsValidationException>(() =>
            fixture.Service.SaveAiProviderAsync(
                new AiProviderSettings("OpenAI", "gpt-4.1", temperature, maxTokens, true)));

        Assert.Empty(fixture.SystemSettings.Settings);
    }

    [Fact]
    public void SettingsStore_ReplacePublishesThemeChange()
    {
        var store = new SettingsStore();
        AppearanceSettings? publishedAppearance = null;
        store.ThemeChanged += (_, args) => publishedAppearance = args.Settings;
        var appearance = new AppearanceSettings("Dark", 16, false, true, false);

        store.Replace(RuntimeSettingsSnapshot.Default with
        {
            User = UserSettings.Default with { Appearance = appearance }
        });

        Assert.Equal(appearance, publishedAppearance);
    }

    [Fact]
    public async Task ImportAsync_RejectsUnsupportedVersionBeforeWriting()
    {
        var fixture = new Fixture();
        var backup = new SettingsBackup(
            4,
            UserSettings.Default,
            BusinessSettings.Default);

        await Assert.ThrowsAsync<SettingsValidationException>(() =>
            fixture.Service.ImportAsync(JsonSerializer.Serialize(
                backup,
                new JsonSerializerOptions(JsonSerializerDefaults.Web))));

        Assert.Empty(fixture.UserStore.Values);
        Assert.Empty(fixture.SystemSettings.Settings);
    }

    private sealed class Fixture
    {
        public FakeUserSettingsStore UserStore { get; } = new();

        public FakeSystemSettingsRepository SystemSettings { get; } = new();

        public SettingsStore SettingsStore { get; } = new();

        public FakeWebsiteDatabaseConnectionTester DatabaseConnectionTester { get; } = new();

        public SettingsService Service { get; }

        public Fixture()
        {
            Service = new SettingsService(
                UserStore,
                SystemSettings,
                SettingsStore,
                new FakeDatabaseBackupRepository(),
                new FakeCredentialStore(),
                DatabaseConnectionTester);
        }
    }

    private sealed class FakeUserSettingsStore : IUserSettingsStore
    {
        public Dictionary<string, object?> Values { get; } = [];

        public Task<T> ReadAsync<T>(
            string key,
            T defaultValue,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Values.TryGetValue(key, out var value) && value is T storedValue
                ? storedValue
                : defaultValue);

        public Task WriteAsync<T>(
            string key,
            T value,
            CancellationToken cancellationToken = default)
        {
            Values[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            Values.Remove(key);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeSystemSettingsRepository : ISystemSettingsRepository
    {
        public List<SystemSetting> Settings { get; } = [];

        public long Version { get; private set; }

        public Task<IReadOnlyList<SystemSetting>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SystemSetting>>(Settings.ToArray());

        public Task UpsertAsync(
            IReadOnlyCollection<SystemSetting> settings,
            CancellationToken cancellationToken = default)
        {
            foreach (var setting in settings)
            {
                Settings.RemoveAll(existing =>
                    existing.Category == setting.Category && existing.Key == setting.Key);
                Settings.Add(setting);
            }

            Version++;
            return Task.CompletedTask;
        }

        public Task<long> GetVersionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Version);

        public Task TestConnectionAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeDatabaseBackupRepository : IDatabaseBackupRepository
    {
        public Task ExportAsync(string path, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RestoreAsync(string path, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private sealed class FakeCredentialStore : ICredentialStore
    {
        public bool Contains(string target) => false;

        public SecureString? Read(string target) => null;

        public void Save(string target, SecureString secret)
        {
        }

        public void Delete(string target)
        {
        }
    }

    private sealed class FakeWebsiteDatabaseConnectionTester : IWebsiteDatabaseConnectionTester
    {
        public WebsiteDatabaseConnectionSettings? Settings { get; private set; }

        public SecureString? Password { get; private set; }

        public Task TestAsync(
            WebsiteDatabaseConnectionSettings settings,
            SecureString password,
            CancellationToken cancellationToken = default)
        {
            Settings = settings;
            Password = password;
            return Task.CompletedTask;
        }
    }
}
