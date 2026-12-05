using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentManager.Application.Security;
using ContentManager.Application.Settings;
using ContentManager.Controllers;
using ContentManager.Presentation.Services;

namespace ContentManager.Presentation.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly DispatcherTimer memoryUpdateTimer;

    public MainWindowViewModel(
        SettingsViewModel settingsViewModel,
        CrawlerDashboardViewModel crawlerDashboardViewModel,
        SecurityController securityController,
        ISecuritySession securitySession,
        ToastNotificationService toastNotifications)
    {
        SettingsViewModel = settingsViewModel;
        CrawlerDashboardViewModel = crawlerDashboardViewModel;
        this.securityController = securityController;
        this.securitySession = securitySession;
        ToastNotifications = toastNotifications.Notifications;
        SettingsViewModel.AppearanceSaved += OnAppearanceSaved;
        securitySession.Changed += OnSecuritySessionChanged;
        memoryUpdateTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(2)
        };
        memoryUpdateTimer.Tick += (_, _) => UpdateMemoryUsage();
        UpdateMemoryUsage();
        memoryUpdateTimer.Start();
    }

    private readonly SecurityController securityController;
    private readonly ISecuritySession securitySession;

    [ObservableProperty]
    private string title = "Trang khởi đầu";

    [ObservableProperty]
    private bool isSidebarExpanded = true;

    [ObservableProperty]
    private bool isSettingsOpen;

    [ObservableProperty]
    private bool isCrawlerOpen;

    [ObservableProperty]
    private SecureString? unlockPassword;

    [ObservableProperty]
    private string securityError = string.Empty;

    [ObservableProperty]
    private string appMemoryText = "RAM ứng dụng: đang đo...";

    [ObservableProperty]
    private string managedMemoryText = "RAM .NET: đang đo...";

    public SettingsViewModel SettingsViewModel { get; }

    public CrawlerDashboardViewModel CrawlerDashboardViewModel { get; }

    public System.Collections.ObjectModel.ObservableCollection<ToastNotification> ToastNotifications { get; }

    public bool IsSecurityLocked => !securitySession.IsAuthenticated || securitySession.IsLocked;

    public bool IsSecurityErrorVisible => !IsSecurityLocked && !string.IsNullOrWhiteSpace(SecurityError);

    public double SidebarWidth => IsSidebarExpanded ? 260 : 50;

    public GridLength HeaderHeight => new(IsSidebarExpanded ? 64 : 50);

    partial void OnIsSidebarExpandedChanged(bool value)
    {
        OnPropertyChanged(nameof(SidebarWidth));
        OnPropertyChanged(nameof(HeaderHeight));
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarExpanded = !IsSidebarExpanded;
    }

    [RelayCommand]
    private async Task OpenSettingsAsync()
    {
        IsSettingsOpen = true;
        IsCrawlerOpen = false;
        Title = "Cài đặt";
        await SettingsViewModel.LoadAsync();
        if (SettingsViewModel.IsUserSettingsLoaded)
        {
            IsSidebarExpanded = SettingsViewModel.SidebarExpanded;
        }
    }

    [RelayCommand]
    private async Task OpenCrawlerAsync()
    {
        IsSettingsOpen = false;
        IsCrawlerOpen = true;
        Title = "Crawler website";
        await CrawlerDashboardViewModel.LoadCommand.ExecuteAsync(null);
    }

    [RelayCommand]
    private void ShowHome()
    {
        IsSettingsOpen = false;
        IsCrawlerOpen = false;
        Title = "Trang khởi đầu";
    }

    [RelayCommand]
    private async Task UnlockAsync()
    {
        SecurityError = string.Empty;
        if (UnlockPassword is null)
        {
            SecurityError = "Vui lòng nhập mật khẩu chính.";
            return;
        }

        try
        {
            if (!await securityController.UnlockAsync(UnlockPassword))
            {
                SecurityError = "Mật khẩu chính không chính xác.";
            }
        }
        catch (SecurityValidationException exception)
        {
            SecurityError = exception.Message;
        }
        catch (SecurityStoreException exception)
        {
            SecurityError = exception.Message;
        }
        catch (Win32Exception exception)
        {
            SecurityError = $"Lỗi Trình quản lý thông tin xác thực của Windows: {exception.Message}";
        }
        finally
        {
            UnlockPassword = null;
        }
    }

    [RelayCommand]
    private async Task LockApplicationAsync()
    {
        SecurityError = string.Empty;
        try
        {
            await securityController.LockAsync();
        }
        catch (SecurityStoreException exception)
        {
            SecurityError = exception.Message;
        }
        catch (Win32Exception exception)
        {
            SecurityError = $"Lỗi Trình quản lý thông tin xác thực của Windows: {exception.Message}";
        }
        finally
        {
            SettingsViewModel.ClearSensitiveInputs();
        }
    }

    [RelayCommand]
    private async Task LogoutAsync()
    {
        SecurityError = string.Empty;
        try
        {
            await securityController.LogoutAsync();
        }
        catch (SecurityStoreException exception)
        {
            SecurityError = exception.Message;
        }
        catch (Win32Exception exception)
        {
            SecurityError = $"Lỗi Trình quản lý thông tin xác thực của Windows: {exception.Message}";
        }
        finally
        {
            SettingsViewModel.ClearSensitiveInputs();
        }
    }

    partial void OnUnlockPasswordChanging(SecureString? oldValue, SecureString? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue))
        {
            oldValue?.Dispose();
        }
    }

    partial void OnSecurityErrorChanged(string value) =>
        OnPropertyChanged(nameof(IsSecurityErrorVisible));

    private void OnAppearanceSaved(AppearanceSettings settings) =>
        IsSidebarExpanded = settings.SidebarExpanded;

    private void UpdateMemoryUsage()
    {
        using var process = Process.GetCurrentProcess();
        AppMemoryText = $"RAM ứng dụng: {FormatMemory(process.WorkingSet64)}";
        ManagedMemoryText = $"RAM .NET: {FormatMemory(GC.GetTotalMemory(false))}";
    }

    private static string FormatMemory(long bytes) =>
        $"{bytes / (1024d * 1024d):N1} MB";

    private void OnSecuritySessionChanged(object? sender, SecuritySessionChangedEventArgs args)
    {
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        if (dispatcher.CheckAccess())
        {
            if (args.IsLocked || !args.IsAuthenticated)
            {
                SettingsViewModel.ClearSensitiveInputs();
            }

            OnPropertyChanged(nameof(IsSecurityLocked));
            OnPropertyChanged(nameof(IsSecurityErrorVisible));
            return;
        }

        dispatcher.Invoke(() =>
        {
            if (args.IsLocked || !args.IsAuthenticated)
            {
                SettingsViewModel.ClearSensitiveInputs();
            }

            OnPropertyChanged(nameof(IsSecurityLocked));
            OnPropertyChanged(nameof(IsSecurityErrorVisible));
        });
    }
}
