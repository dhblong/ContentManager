using System.ComponentModel;
using System.Globalization;
using System.Security;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentManager.Application.Settings;
using ContentManager.Application.Security;
using ContentManager.Controllers;
using ContentManager.Domain.Security;
using ContentManager.Presentation.Services;
using Microsoft.Win32;

namespace ContentManager.Presentation.ViewModels;

public partial class SettingsViewModel(
    SettingsController controller,
    ThemeService themeService,
    SecurityController securityController,
    ToastNotificationService toastNotifications) : ObservableObject
{
    private const string D1ApiTokenTarget = "ContentManager.CloudflareD1.ApiToken";
    private const string WebsiteDatabaseCredentialPrefix = "ContentManager.WebsiteDatabase.";

    [ObservableProperty]
    private string selectedCategory = "Chung";

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private bool isBusinessSettingsAvailable;

    [ObservableProperty]
    private bool isUserSettingsLoaded;

    [ObservableProperty]
    private bool hasD1ApiToken;

    [ObservableProperty]
    private string cloudflareD1AccountId = string.Empty;

    [ObservableProperty]
    private bool hasAiCredential;

    [ObservableProperty]
    private bool hasPublishCredential;

    [ObservableProperty]
    private bool hasStorageAccessKey;

    [ObservableProperty]
    private bool hasStorageSecret;

    [ObservableProperty]
    private bool autoSave = GeneralSettings.Default.AutoSave;

    [ObservableProperty]
    private bool autoUpdate = GeneralSettings.Default.AutoUpdate;

    [ObservableProperty]
    private string startupPage = GeneralSettings.Default.StartupPage;

    [ObservableProperty]
    private string defaultWebsiteId = string.Empty;

    [ObservableProperty]
    private bool checkUpdatesOnStartup = GeneralSettings.Default.CheckUpdatesOnStartup;

    [ObservableProperty]
    private string theme = AppearanceSettings.Default.Theme;

    [ObservableProperty]
    private double fontSize = AppearanceSettings.Default.FontSize;

    [ObservableProperty]
    private bool sidebarExpanded = AppearanceSettings.Default.SidebarExpanded;

    [ObservableProperty]
    private bool rememberOpenTabs = AppearanceSettings.Default.RememberOpenTabs;

    [ObservableProperty]
    private bool compactMode = AppearanceSettings.Default.CompactMode;

    [ObservableProperty]
    private string aiProvider = AiProviderSettings.Default.Provider;

    [ObservableProperty]
    private string aiModel = AiProviderSettings.Default.Model;

    [ObservableProperty]
    private double aiTemperature = AiProviderSettings.Default.Temperature;

    [ObservableProperty]
    private int aiMaxTokens = AiProviderSettings.Default.MaxTokens;

    [ObservableProperty]
    private bool aiEnabled = AiProviderSettings.Default.Enabled;

    [ObservableProperty]
    private string publishProvider = PublishProviderSettings.Default.Provider;

    [ObservableProperty]
    private string publishEndpoint = PublishProviderSettings.Default.Endpoint;

    [ObservableProperty]
    private string publishUsername = PublishProviderSettings.Default.Username;

    [ObservableProperty]
    private bool publishEnabled = PublishProviderSettings.Default.Enabled;

    [ObservableProperty]
    private string storageProvider = StorageProviderSettings.Default.Provider;

    [ObservableProperty]
    private string storageBucket = StorageProviderSettings.Default.Bucket;

    [ObservableProperty]
    private string storageRegion = StorageProviderSettings.Default.Region;

    [ObservableProperty]
    private string storageEndpoint = StorageProviderSettings.Default.Endpoint;

    [ObservableProperty]
    private bool storageEnabled = StorageProviderSettings.Default.Enabled;

    [ObservableProperty]
    private bool encryptLocalData = SecuritySettings.Default.EncryptLocalData;

    [ObservableProperty]
    private int credentialExpirationDays = SecuritySettings.Default.CredentialExpirationDays;

    [ObservableProperty]
    private IReadOnlyList<SecurityAuditLogEntry> securityAuditEntries = [];

    [ObservableProperty]
    private string securityPasswordHintInput = string.Empty;

    [ObservableProperty]
    private string websiteName = WebsiteSettings.Default.Name;

    [ObservableProperty]
    private WebsiteSettings? selectedWebsite;

    [ObservableProperty]
    private string websiteBaseUrl = WebsiteSettings.Default.BaseUrl;

    [ObservableProperty]
    private string websitePublishProvider = WebsiteSettings.Default.PublishProvider;

    [ObservableProperty]
    private string websiteDefaultLanguage = WebsiteSettings.Default.DefaultLanguage;

    [ObservableProperty]
    private string websiteDefaultCategory = WebsiteSettings.Default.DefaultCategory;

    [ObservableProperty]
    private string websiteDatabaseHost = string.Empty;

    [ObservableProperty]
    private string websiteDatabasePort = "3306";

    [ObservableProperty]
    private string websiteDatabaseName = string.Empty;

    [ObservableProperty]
    private string websiteDatabaseUsername = string.Empty;

    [ObservableProperty]
    private bool websiteDatabaseUseSsl = true;

    [ObservableProperty]
    private bool hasWebsiteDatabaseCredential;

    [ObservableProperty]
    private string logLevel = LogSettings.Default.Level;

    [ObservableProperty]
    private bool enableDebugMode = LogSettings.Default.EnableDebugMode;

    private SecureString? d1ApiTokenInput;
    private SecureString? aiCredentialInput;
    private SecureString? publishCredentialInput;
    private SecureString? websiteDatabasePasswordInput;
    private SecureString? storageAccessKeyInput;
    private SecureString? storageSecretInput;
    private SecureString? currentMasterPasswordInput;
    private SecureString? newMasterPasswordInput;
    private SecureString? newMasterPasswordConfirmationInput;
    private IReadOnlyList<AiProviderSettings> aiProviderProfiles = BusinessSettings.Default.AiProviders;
    private IReadOnlyList<PublishProviderSettings> publishProviderProfiles = BusinessSettings.Default.PublishProviders;
    private IReadOnlyList<StorageProviderSettings> storageProfiles = BusinessSettings.Default.Storages;

    [ObservableProperty]
    private IReadOnlyList<WebsiteSettings> websiteProfiles = BusinessSettings.Default.Websites;

    public IReadOnlyList<string> Categories { get; } =
    [
        "Chung",
        "Giao diện",
        "Nhà cung cấp AI",
        "Kết nối database website",
        "Lưu trữ",
        "Bảo mật",
        "Website",
        "Sao lưu",
        "Nhật ký",
        "Nâng cao"
    ];

    public IReadOnlyList<string> WebsiteLanguages { get; } = ["vi-VN", "en-US"];

    public IReadOnlyList<string> Themes { get; } = ["Light", "Dark", "System"];

    public IReadOnlyList<string> StartupPages { get; } = ["Home", "Content", "Websites"];

    public IReadOnlyList<string> AiProviders { get; } = ["OpenAI", "Claude", "Gemini", "DeepSeek"];

    public IReadOnlyList<string> PublishProviders { get; } =
        ["WordPress", "Ghost", "Nuxt", "Static Website", "Custom API"];

    public IReadOnlyList<string> StorageProviders { get; } =
        ["Local Storage", "Cloudflare R2", "AWS S3", "Azure Blob"];

    public IReadOnlyList<string> LogLevels { get; } =
        ["Verbose", "Debug", "Information", "Warning", "Error", "Fatal"];

    public string D1ApiTokenStatus => HasD1ApiToken
        ? "Mã truy cập Cloudflare API đã được lưu an toàn trên máy này."
        : "Chưa lưu mã truy cập Cloudflare API.";

    public string LogFolderPath => controller.LogFolderPath;

    public event Action<AppearanceSettings>? AppearanceSaved;

    public SecureString? D1ApiTokenInput
    {
        get => d1ApiTokenInput;
        set => SetSecureValue(ref d1ApiTokenInput, value);
    }

    public SecureString? AiCredentialInput
    {
        get => aiCredentialInput;
        set => SetSecureValue(ref aiCredentialInput, value);
    }

    public SecureString? PublishCredentialInput
    {
        get => publishCredentialInput;
        set => SetSecureValue(ref publishCredentialInput, value);
    }

    public SecureString? WebsiteDatabasePasswordInput
    {
        get => websiteDatabasePasswordInput;
        set => SetSecureValue(ref websiteDatabasePasswordInput, value);
    }

    public SecureString? StorageAccessKeyInput
    {
        get => storageAccessKeyInput;
        set => SetSecureValue(ref storageAccessKeyInput, value);
    }

    public SecureString? StorageSecretInput
    {
        get => storageSecretInput;
        set => SetSecureValue(ref storageSecretInput, value);
    }

    public SecureString? CurrentMasterPasswordInput
    {
        get => currentMasterPasswordInput;
        set => SetSecureValue(ref currentMasterPasswordInput, value);
    }

    public SecureString? NewMasterPasswordInput
    {
        get => newMasterPasswordInput;
        set => SetSecureValue(ref newMasterPasswordInput, value);
    }

    public SecureString? NewMasterPasswordConfirmationInput
    {
        get => newMasterPasswordConfirmationInput;
        set => SetSecureValue(ref newMasterPasswordConfirmationInput, value);
    }

    public void ClearSensitiveInputs()
    {
        D1ApiTokenInput = null;
        AiCredentialInput = null;
        PublishCredentialInput = null;
        WebsiteDatabasePasswordInput = null;
        StorageAccessKeyInput = null;
        StorageSecretInput = null;
        CurrentMasterPasswordInput = null;
        NewMasterPasswordInput = null;
        NewMasterPasswordConfirmationInput = null;
    }

    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        IsUserSettingsLoaded = false;
        try
        {
            var userSettings = await controller.GetUserSettingsAsync(cancellationToken);
            InitializeUserSettings(userSettings);
            CloudflareD1AccountId = await controller.GetCloudflareD1AccountIdAsync(cancellationToken);
        }
        catch (SettingsStoreException exception)
        {
            SetStatus(exception.Message, true);
            return;
        }
        catch (SettingsValidationException exception)
        {
            SetStatus(exception.Message, true);
            return;
        }

        try
        {
            var businessSettings = await controller.GetBusinessSettingsAsync(cancellationToken);
            Apply(businessSettings);
            IsBusinessSettingsAvailable = true;
        }
        catch (SettingsStoreException exception)
        {
            IsBusinessSettingsAvailable = false;
            SetStatus($"Cài đặt nghiệp vụ hiện không khả dụng: {exception.Message}", true);
        }
        catch (SettingsValidationException exception)
        {
            IsBusinessSettingsAvailable = false;
            SetStatus(exception.Message, true);
        }
        catch (Win32Exception exception)
        {
            IsBusinessSettingsAvailable = false;
            SetStatus($"Trình quản lý thông tin xác thực của Windows hiện không khả dụng: {exception.Message}", true);
        }

        try
        {
            var profile = await securityController.GetProfileAsync(cancellationToken);
            if (profile is not null)
            {
                SecurityPasswordHintInput = profile.PasswordHint;
            }

            SecurityAuditEntries = await securityController.GetAuditEntriesAsync(cancellationToken);
        }
        catch (SecurityStoreException exception)
        {
            SetStatus($"Dữ liệu bảo mật cục bộ hiện không khả dụng: {exception.Message}", true);
        }

        try
        {
            HasD1ApiToken = controller.HasCredential(D1ApiTokenTarget);
            UpdateCredentialIndicators();
        }
        catch (Win32Exception exception)
        {
            SetStatus($"Trình quản lý thông tin xác thực của Windows hiện không khả dụng: {exception.Message}", true);
        }
    }

    [RelayCommand]
    private async Task SaveGeneralAsync()
    {
        await ExecuteAsync(
            () => controller.SaveGeneralAsync(new GeneralSettings(
                GeneralSettings.Default.Language,
                AutoSave,
                AutoUpdate,
                StartupPage,
                ParseWebsiteId(DefaultWebsiteId),
                CheckUpdatesOnStartup)),
            "Đã lưu cài đặt chung.");
    }

    [RelayCommand]
    private async Task SaveAppearanceAsync()
    {
        var settings = new AppearanceSettings(
                Theme,
                FontSize,
                SidebarExpanded,
                RememberOpenTabs,
                CompactMode);
        await ExecuteAsync(async () =>
        {
            await controller.SaveAppearanceAsync(settings);
            themeService.Apply(settings);
            AppearanceSaved?.Invoke(settings);
        }, "Đã lưu cài đặt giao diện.");
    }

    [RelayCommand]
    private async Task SaveAiProviderAsync()
    {
        await ExecuteAsync(async () =>
        {
            var settings = new AiProviderSettings(AiProvider, AiModel, AiTemperature, AiMaxTokens, AiEnabled);
            await controller.SaveAiProviderAsync(settings);
            aiProviderProfiles = ReplaceProfile(aiProviderProfiles, settings, profile => profile.Provider);
            if (SaveOptionalCredential(AiCredentialTarget(AiProvider), AiCredentialInput))
            {
                await securityController.RecordSecretUpdatedAsync($"Nhà cung cấp AI: {AiProvider}");
            }

            AiCredentialInput = null;
            UpdateCredentialIndicators();
        }, "Đã lưu cài đặt nhà cung cấp AI.");
    }

    [RelayCommand]
    private async Task SavePublishProviderAsync()
    {
        await ExecuteAsync(async () =>
        {
            var settings = new PublishProviderSettings(PublishProvider, PublishEndpoint, PublishUsername, PublishEnabled);
            await controller.SavePublishProviderAsync(settings);
            publishProviderProfiles = ReplaceProfile(publishProviderProfiles, settings, profile => profile.Provider);
            if (SaveOptionalCredential(PublishCredentialTarget(PublishProvider), PublishCredentialInput))
            {
                await securityController.RecordSecretUpdatedAsync($"Nhà cung cấp xuất bản: {PublishProvider}");
            }

            PublishCredentialInput = null;
            UpdateCredentialIndicators();
        }, "Đã lưu cài đặt nhà cung cấp xuất bản.");
    }

    [RelayCommand]
    private async Task SaveWebsiteDatabaseConnectionAsync()
    {
        await ExecuteAsync(async () =>
        {
            var website = SelectedWebsite
                ?? throw new SettingsValidationException("Vui lòng chọn website trước khi lưu kết nối.");
            var connection = BuildWebsiteDatabaseConnectionSettings();
            var updatedWebsite = website with { DatabaseConnection = connection };
            await controller.SaveWebsiteAsync(updatedWebsite);
            if (SaveOptionalCredential(WebsiteDatabaseCredentialTarget(website.Id), WebsiteDatabasePasswordInput))
            {
                await securityController.RecordSecretUpdatedAsync($"Database website: {website.Name}");
            }

            WebsiteDatabasePasswordInput = null;
            WebsiteProfiles = ReplaceProfile(
                WebsiteProfiles,
                updatedWebsite,
                profile => profile.Id.ToString("D"));
            SelectedWebsite = updatedWebsite;
            UpdateCredentialIndicators();
        }, "Đã lưu kết nối database website.");
    }

    [RelayCommand]
    private async Task TestWebsiteDatabaseConnectionAsync()
    {
        await ExecuteAsync(async () =>
        {
            var website = SelectedWebsite
                ?? throw new SettingsValidationException("Vui lòng chọn website trước khi kiểm tra kết nối.");
            var password = WebsiteDatabasePasswordInput is { Length: > 0 }
                ? WebsiteDatabasePasswordInput
                : controller.ReadCredential(WebsiteDatabaseCredentialTarget(website.Id));
            if (password is not { Length: > 0 })
            {
                throw new SettingsValidationException("Vui lòng nhập mật khẩu database để kiểm tra kết nối.");
            }

            await controller.TestWebsiteDatabaseConnectionAsync(
                BuildWebsiteDatabaseConnectionSettings(),
                password);
        }, "Kết nối database website thành công.");
    }

    [RelayCommand]
    private async Task SaveStorageAsync()
    {
        await ExecuteAsync(async () =>
        {
            var settings = new StorageProviderSettings(StorageProvider, StorageBucket, StorageRegion, StorageEnabled)
            {
                Endpoint = StorageEndpoint
            };
            await controller.SaveStorageAsync(settings);
            storageProfiles = ReplaceProfile(storageProfiles, settings, profile => profile.Provider);
            var accessKeySaved = SaveOptionalCredential(StorageAccessKeyTarget(StorageProvider), StorageAccessKeyInput);
            var secretSaved = SaveOptionalCredential(StorageSecretTarget(StorageProvider), StorageSecretInput);
            if (accessKeySaved || secretSaved)
            {
                await securityController.RecordSecretUpdatedAsync($"Nhà cung cấp lưu trữ: {StorageProvider}");
            }

            StorageAccessKeyInput = null;
            StorageSecretInput = null;
            UpdateCredentialIndicators();
        }, "Đã lưu cài đặt lưu trữ.");
    }

    [RelayCommand]
    private async Task SaveSecurityAsync()
    {
        await ExecuteAsync(
            async () =>
            {
                await controller.SaveSecurityAsync(new SecuritySettings(
                    false,
                    SecuritySettings.Default.SessionTimeoutMinutes,
                    false,
                    EncryptLocalData,
                    CredentialExpirationDays));
            },
            "Đã lưu cài đặt bảo mật.");
    }

    [RelayCommand]
    private async Task LockApplicationAsync()
    {
        await ExecuteAsync(
            () => securityController.LockAsync(),
            "Đã khóa ứng dụng.");
    }

    [RelayCommand]
    private async Task ChangeMasterPasswordAsync()
    {
        await ExecuteAsync(
            async () =>
            {
                if (CurrentMasterPasswordInput is null
                    || NewMasterPasswordInput is null
                    || NewMasterPasswordConfirmationInput is null)
                {
                    throw new SecurityValidationException("Vui lòng nhập mật khẩu hiện tại và nhập mã PIN mới hai lần.");
                }

                try
                {
                    await securityController.ChangePasswordAsync(
                        CurrentMasterPasswordInput,
                        NewMasterPasswordInput,
                        NewMasterPasswordConfirmationInput,
                        SecurityPasswordHintInput);
                }
                finally
                {
                    CurrentMasterPasswordInput = null;
                    NewMasterPasswordInput = null;
                    NewMasterPasswordConfirmationInput = null;
                }

                SecurityAuditEntries = await securityController.GetAuditEntriesAsync();
            },
            "Đã đổi mật khẩu chính.");
    }

    [RelayCommand]
    private async Task RefreshSecurityAuditAsync()
    {
        await ExecuteAsync(
            async () => SecurityAuditEntries = await securityController.GetAuditEntriesAsync(),
            "Đã làm mới nhật ký bảo mật.");
    }

    [RelayCommand]
    private async Task SaveWebsiteAsync()
    {
        await ExecuteAsync(
            async () =>
            {
                var websiteId = SelectedWebsite?.Id ?? Guid.Empty;
                if (websiteId == Guid.Empty && !string.IsNullOrWhiteSpace(WebsiteName))
                {
                    websiteId = Guid.NewGuid();
                }

                var settings = new WebsiteSettings(
                    websiteId == Guid.Empty ? Guid.NewGuid() : websiteId,
                    WebsiteName,
                    WebsiteBaseUrl,
                    WebsitePublishProvider,
                    WebsiteDefaultLanguage,
                    WebsiteDefaultCategory)
                {
                    DatabaseConnection = SelectedWebsite?.DatabaseConnection
                };
                await controller.SaveWebsiteAsync(settings);
                WebsiteProfiles = ReplaceProfile(
                    WebsiteProfiles,
                    settings,
                    profile => profile.Id.ToString("D"));
                SelectedWebsite = settings;
            },
            "Đã lưu cài đặt website.");
    }

    [RelayCommand]
    private void AddWebsite()
    {
        var website = new WebsiteSettings(
            Guid.NewGuid(),
            "Website mới",
            string.Empty,
            PublishProviderSettings.Default.Provider,
            GeneralSettings.Default.Language,
            string.Empty);
        WebsiteProfiles = ReplaceProfile(WebsiteProfiles, website, profile => profile.Id.ToString("D"));
        SelectedWebsite = website;
    }

    [RelayCommand]
    private async Task SaveLogsAsync()
    {
        await ExecuteAsync(
            () => controller.SaveLogsAsync(new LogSettings(LogLevel, EnableDebugMode)),
            "Đã lưu cài đặt nhật ký. Hãy khởi động lại ứng dụng để áp dụng mức nhật ký.");
    }

    [RelayCommand]
    private void OpenLogFolder()
    {
        try
        {
            controller.OpenLogFolder();
            SetStatus($"Đã mở thư mục {LogFolderPath}.", false);
        }
        catch (Win32Exception exception)
        {
            SetStatus($"Không thể mở thư mục nhật ký: {exception.Message}", true);
        }
        catch (SettingsStoreException exception)
        {
            SetStatus(exception.Message, true);
        }
    }

    [RelayCommand]
    private void ClearArchivedLogs()
    {
        var confirmation = MessageBox.Show(
            "Bạn có muốn xóa các tệp nhật ký lưu trữ không? Tệp nhật ký hiện tại sẽ được giữ lại.",
            "Xóa nhật ký lưu trữ",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            var deletedCount = controller.ClearArchivedLogs();
            SetStatus($"Đã xóa {deletedCount} tệp nhật ký lưu trữ.", false);
        }
        catch (SettingsStoreException exception)
        {
            SetStatus(exception.Message, true);
        }
    }

    [RelayCommand]
    private async Task SaveCloudflareSettingsAsync()
    {
        await ExecuteAsync(async () =>
        {
            var token = D1ApiTokenInput;
            if (token is not { Length: > 0 } && !controller.HasCredential(D1ApiTokenTarget))
            {
                throw new SettingsValidationException("Vui lòng nhập mã truy cập Cloudflare API trước khi lưu.");
            }

            await controller.SaveCloudflareD1AccountIdAsync(CloudflareD1AccountId);
            if (token is { Length: > 0 })
            {
                controller.SaveCredential(D1ApiTokenTarget, token);
                HasD1ApiToken = true;
                D1ApiTokenInput = null;
                await securityController.RecordSecretUpdatedAsync("Cloudflare D1");
            }

        }, "Đã lưu cấu hình Cloudflare và trạng thái mã truy cập được cập nhật bên dưới.");
    }

    [RelayCommand]
    private async Task DeleteD1ApiTokenAsync()
    {
        await ExecuteAsync(async () =>
        {
            controller.DeleteCredential(D1ApiTokenTarget);
            HasD1ApiToken = false;
            await securityController.RecordSecretUpdatedAsync("Đã xóa mã truy cập Cloudflare D1");
        }, "Đã xóa mã truy cập Cloudflare D1.");
    }

    [RelayCommand]
    private async Task TestDatabaseConnectionAsync()
    {
        await ExecuteAsync(async () =>
        {
            await controller.TestDatabaseConnectionAsync();
            InitializeUserSettings(await controller.GetUserSettingsAsync());
            Apply(await controller.GetBusinessSettingsAsync());
            IsBusinessSettingsAvailable = true;
            UpdateCredentialIndicators();
        }, "Đã kết nối D1; database content_manager và các bảng cài đặt đã sẵn sàng.");
    }

    [RelayCommand]
    private async Task ExportSettingsAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Xuất cài đặt",
            Filter = "Cài đặt JSON (*.json)|*.json|Cài đặt ZIP (*.zip)|*.zip",
            DefaultExt = ".json",
            AddExtension = true,
            FileName = "content-manager-settings"
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await ExecuteAsync(
            () => controller.ExportToFileAsync(dialog.FileName),
            "Đã xuất cài đặt. Nếu chưa kết nối D1, bản sao chỉ có phần local; thông tin bí mật không được đưa vào.");
    }

    [RelayCommand]
    private async Task ImportSettingsAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Nhập cài đặt",
            Filter = "Bản sao lưu cài đặt (*.json;*.zip)|*.json;*.zip",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await ExecuteAsync(async () =>
        {
            await controller.ImportFromFileAsync(dialog.FileName);
            await LoadAsync();
        }, "Đã nhập cài đặt. Thông tin bí mật không được đưa vào bản sao lưu.");
    }

    [RelayCommand]
    private async Task BackupDatabaseAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Sao lưu cơ sở dữ liệu Cloudflare D1",
            Filter = "Bản sao lưu cơ sở dữ liệu SQL (*.sql)|*.sql",
            DefaultExt = ".sql",
            AddExtension = true,
            FileName = "content-manager-d1-backup"
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await ExecuteAsync(
            () => controller.BackupDatabaseAsync(dialog.FileName),
            "Đã sao lưu cơ sở dữ liệu Cloudflare D1.");
    }

    [RelayCommand]
    private async Task RestoreDatabaseAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Khôi phục cơ sở dữ liệu Cloudflare D1",
            Filter = "Bản sao lưu cơ sở dữ liệu SQL (*.sql)|*.sql",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var confirmation = MessageBox.Show(
            "Khôi phục bản sao lưu này sẽ thay thế dữ liệu trong cơ sở dữ liệu Cloudflare D1 đã cấu hình. "
            + "Cơ sở dữ liệu có thể tạm thời không khả dụng trong quá trình khôi phục. Bạn có muốn tiếp tục không?",
            "Xác nhận khôi phục cơ sở dữ liệu",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        await ExecuteAsync(async () =>
        {
            await controller.RestoreDatabaseAsync(dialog.FileName);
            IsBusinessSettingsAvailable = false;
            await LoadAsync();
        }, "Đã khôi phục cơ sở dữ liệu Cloudflare D1.");
    }

    [RelayCommand]
    private async Task ResetLayoutAsync()
    {
        Theme = AppearanceSettings.Default.Theme;
        FontSize = AppearanceSettings.Default.FontSize;
        SidebarExpanded = AppearanceSettings.Default.SidebarExpanded;
        RememberOpenTabs = AppearanceSettings.Default.RememberOpenTabs;
        CompactMode = AppearanceSettings.Default.CompactMode;
        await SaveAppearanceAsync();
    }

    [RelayCommand]
    private void SelectCategory(string? category)
    {
        if (category is not null && Categories.Contains(category, StringComparer.Ordinal))
        {
            SelectedCategory = category;
        }
    }

    partial void OnAiProviderChanged(string value)
    {
        var settings = aiProviderProfiles.FirstOrDefault(profile =>
            string.Equals(profile.Provider, value, StringComparison.Ordinal));
        if (settings is not null)
        {
            Apply(settings);
        }

        AiCredentialInput = null;
        UpdateCredentialIndicators();
    }

    partial void OnPublishProviderChanged(string value)
    {
        var settings = publishProviderProfiles.FirstOrDefault(profile =>
            string.Equals(profile.Provider, value, StringComparison.Ordinal));
        if (settings is not null)
        {
            Apply(settings);
        }

        PublishCredentialInput = null;
        UpdateCredentialIndicators();
    }

    partial void OnStorageProviderChanged(string value)
    {
        var settings = storageProfiles.FirstOrDefault(profile =>
            string.Equals(profile.Provider, value, StringComparison.Ordinal));
        if (settings is not null)
        {
            Apply(settings);
        }

        StorageAccessKeyInput = null;
        StorageSecretInput = null;
        UpdateCredentialIndicators();
    }

    partial void OnSelectedWebsiteChanged(WebsiteSettings? value)
    {
        if (value is not null)
        {
            Apply(value);
        }

        UpdateCredentialIndicators();
    }

    partial void OnHasD1ApiTokenChanged(bool value) => OnPropertyChanged(nameof(D1ApiTokenStatus));

    private async Task ExecuteAsync(Func<Task> operation, string successMessage)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await operation();
            SetStatus(successMessage, false);
        }
        catch (SettingsValidationException exception)
        {
            SetStatus(exception.Message, true);
        }
        catch (SecurityValidationException exception)
        {
            SetStatus(exception.Message, true);
        }
        catch (SettingsStoreException exception)
        {
            SetStatus(exception.Message, true);
        }
        catch (SecurityStoreException exception)
        {
            SetStatus(exception.Message, true);
        }
        catch (Win32Exception exception)
        {
            SetStatus($"Lỗi Trình quản lý thông tin xác thực của Windows: {exception.Message}", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Apply(UserSettings settings)
    {
        AutoSave = settings.General.AutoSave;
        AutoUpdate = settings.General.AutoUpdate;
        StartupPage = settings.General.StartupPage;
        DefaultWebsiteId = settings.General.DefaultWebsiteId?.ToString("D") ?? string.Empty;
        CheckUpdatesOnStartup = settings.General.CheckUpdatesOnStartup;
        Theme = settings.Appearance.Theme;
        FontSize = settings.Appearance.FontSize;
        SidebarExpanded = settings.Appearance.SidebarExpanded;
        RememberOpenTabs = settings.Appearance.RememberOpenTabs;
        CompactMode = settings.Appearance.CompactMode;
        LogLevel = settings.Logs.Level;
        EnableDebugMode = settings.Logs.EnableDebugMode;
        themeService.Apply(settings.Appearance);
        IsUserSettingsLoaded = true;
    }

    public void InitializeUserSettings(UserSettings settings) => Apply(settings);

    private void Apply(BusinessSettings settings)
    {
        aiProviderProfiles = settings.AiProviders;
        publishProviderProfiles = settings.PublishProviders;
        AiProvider = FindProvider(settings.AiProviders, AiProvider, AiProviderSettings.Default.Provider,
            profile => profile.Provider);
        Apply(settings.AiProviders.First(profile => profile.Provider == AiProvider));
        PublishProvider = FindProvider(settings.PublishProviders, PublishProvider, PublishProviderSettings.Default.Provider,
            profile => profile.Provider);
        Apply(settings.PublishProviders.First(profile => profile.Provider == PublishProvider));
        ApplyStorageProviders(settings.Storages);
        EncryptLocalData = settings.Security.EncryptLocalData;
        CredentialExpirationDays = settings.Security.CredentialExpirationDays;
        WebsiteProfiles = settings.Websites;
        var preferredWebsite = Guid.TryParse(DefaultWebsiteId, out var defaultWebsiteId)
            ? settings.Websites.FirstOrDefault(website => website.Id == defaultWebsiteId)
            : null;
        SelectedWebsite = preferredWebsite
            ?? settings.Websites.FirstOrDefault(website => website.Id == settings.Website.Id)
            ?? settings.Websites[0];
    }

    private void Apply(AiProviderSettings settings)
    {
        AiModel = settings.Model;
        AiTemperature = settings.Temperature;
        AiMaxTokens = settings.MaxTokens;
        AiEnabled = settings.Enabled;
    }

    private void Apply(PublishProviderSettings settings)
    {
        PublishEndpoint = settings.Endpoint;
        PublishUsername = settings.Username;
        PublishEnabled = settings.Enabled;
    }

    private void Apply(StorageProviderSettings settings)
    {
        StorageBucket = settings.Bucket;
        StorageRegion = settings.Region;
        StorageEndpoint = settings.Endpoint;
        StorageEnabled = settings.Enabled;
    }

    private void ApplyStorageProviders(IReadOnlyList<StorageProviderSettings> providers)
    {
        storageProfiles = providers;
        StorageProvider = FindProvider(
            providers,
            StorageProvider,
            StorageProviderSettings.Default.Provider,
            profile => profile.Provider);
        Apply(providers.First(profile => profile.Provider == StorageProvider));
    }

    private void Apply(WebsiteSettings settings)
    {
        WebsiteName = settings.Name;
        WebsiteBaseUrl = settings.BaseUrl;
        WebsitePublishProvider = settings.PublishProvider;
        WebsiteDefaultLanguage = settings.DefaultLanguage;
        WebsiteDefaultCategory = settings.DefaultCategory;
        var databaseConnection = settings.DatabaseConnection
            ?? WebsiteDatabaseConnectionSettings.Default;
        WebsiteDatabaseHost = databaseConnection.Host;
        WebsiteDatabasePort = databaseConnection.Port.ToString(CultureInfo.InvariantCulture);
        WebsiteDatabaseName = databaseConnection.Database;
        WebsiteDatabaseUsername = databaseConnection.Username;
        WebsiteDatabaseUseSsl = databaseConnection.UseSsl;
        WebsiteDatabasePasswordInput = null;
    }

    private static IReadOnlyList<T> ReplaceProfile<T>(
        IReadOnlyList<T> profiles,
        T updatedProfile,
        Func<T, string> getProvider)
    {
        var result = profiles
            .Where(profile => !string.Equals(getProvider(profile), getProvider(updatedProfile), StringComparison.Ordinal))
            .ToList();
        result.Add(updatedProfile);
        return result;
    }

    private static string FindProvider<T>(
        IReadOnlyList<T> profiles,
        string preferredProvider,
        string defaultProvider,
        Func<T, string> getProvider)
    {
        if (profiles.Any(profile =>
                string.Equals(getProvider(profile), preferredProvider, StringComparison.Ordinal)))
        {
            return preferredProvider;
        }

        if (profiles.Any(profile =>
                string.Equals(getProvider(profile), defaultProvider, StringComparison.Ordinal)))
        {
            return defaultProvider;
        }

        return profiles[0] is { } firstProfile
            ? getProvider(firstProfile)
            : defaultProvider;
    }

    private bool SaveOptionalCredential(string target, SecureString? secret)
    {
        if (secret is { Length: > 0 })
        {
            controller.SaveCredential(target, secret);
            return true;
        }

        return false;
    }

    private void UpdateCredentialIndicators()
    {
        try
        {
            HasAiCredential = controller.HasCredential(AiCredentialTarget(AiProvider));
            HasPublishCredential = controller.HasCredential(PublishCredentialTarget(PublishProvider));
            HasStorageAccessKey = controller.HasCredential(StorageAccessKeyTarget(StorageProvider));
            HasStorageSecret = controller.HasCredential(StorageSecretTarget(StorageProvider));
            HasWebsiteDatabaseCredential = SelectedWebsite is not null
                && controller.HasCredential(WebsiteDatabaseCredentialTarget(SelectedWebsite.Id));
        }
        catch (Win32Exception exception)
        {
            HasAiCredential = false;
            HasPublishCredential = false;
            HasStorageAccessKey = false;
            HasStorageSecret = false;
            HasWebsiteDatabaseCredential = false;
            SetStatus($"Trình quản lý thông tin xác thực của Windows hiện không khả dụng: {exception.Message}", true);
        }
    }

    private void SetStatus(string message, bool error)
    {
        toastNotifications.Show(message, error);
    }

    private static Guid? ParseWebsiteId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (!Guid.TryParse(value, out var websiteId))
        {
            throw new SettingsValidationException("Mã website mặc định phải là GUID hợp lệ.");
        }

        return websiteId;
    }

    private WebsiteDatabaseConnectionSettings BuildWebsiteDatabaseConnectionSettings()
    {
        if (!int.TryParse(
            WebsiteDatabasePort,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out var port))
        {
            throw new SettingsValidationException("Cổng database phải là số từ 1 đến 65535.");
        }

        return new WebsiteDatabaseConnectionSettings(
            WebsiteDatabaseHost.Trim(),
            port,
            WebsiteDatabaseName.Trim(),
            WebsiteDatabaseUsername.Trim(),
            WebsiteDatabaseUseSsl);
    }

    private static string AiCredentialTarget(string provider) => $"ContentManager.AI.{provider}";

    private static string PublishCredentialTarget(string provider) => $"ContentManager.Publish.{provider}";

    private static string WebsiteDatabaseCredentialTarget(Guid websiteId) =>
        $"{WebsiteDatabaseCredentialPrefix}{websiteId:D}";

    private static string StorageAccessKeyTarget(string provider) => $"ContentManager.Storage.{provider}.Key";

    private static string StorageSecretTarget(string provider) => $"ContentManager.Storage.{provider}.Secret";

    private void SetSecureValue(ref SecureString? field, SecureString? value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (ReferenceEquals(field, value))
        {
            return;
        }

        var previousValue = field;
        SetProperty(ref field, value, propertyName);
        previousValue?.Dispose();
    }
}
