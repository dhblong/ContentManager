using System.IO;
using System.Windows;
using ContentManager.Application.Security;
using ContentManager.Application.Settings;
using ContentManager.Controllers;
using ContentManager.Domain.Security;
using ContentManager.Infrastructure.Settings;
using ContentManager.Infrastructure.Crawler;
using ContentManager.Presentation.Services;
using ContentManager.Presentation.ViewModels;
using ContentManager.Presentation.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace ContentManager.Presentation;

public partial class App : System.Windows.Application
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var builder = Host.CreateApplicationBuilder();
        var logFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ContentManager",
            "Logs");
        Directory.CreateDirectory(logFolder);
        var logLevelSwitch = new LoggingLevelSwitch(LogEventLevel.Information);
        builder.Services.AddSingleton(logLevelSwitch);
        builder.Services.AddSerilog((_, configuration) =>
            configuration
                .MinimumLevel.ControlledBy(logLevelSwitch)
                .WriteTo.Console()
                .WriteTo.File(
                    Path.Combine(logFolder, "content-manager-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 14));
        builder.Services.AddSettingsInfrastructure(builder.Configuration);
        builder.Services.AddCrawlerInfrastructure();
        builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        builder.Services.AddSingleton<ISecuritySession, SecuritySession>();
        builder.Services.AddSingleton<ISecurityEventPublisher, SecurityEventPublisher>();
        builder.Services.AddSingleton<ISecurityService, SecurityService>();
        builder.Services.AddSingleton<SecurityController>();
        builder.Services.AddSingleton<AuthenticationViewModel>();
        builder.Services.AddSingleton<AuthenticationWindow>();
        builder.Services.AddSingleton<SettingsStore>();
        builder.Services.AddSingleton<ToastNotificationService>();
        builder.Services.AddSingleton<ISettingsStore>(services =>
            services.GetRequiredService<SettingsStore>());
        builder.Services.AddSingleton<IConfigurationCenter>(services =>
            services.GetRequiredService<SettingsStore>());
        builder.Services.AddSingleton<ISettingsService, SettingsService>();
        builder.Services.AddSingleton<SettingsController>();
        builder.Services.AddSingleton<CrawlerController>();
        builder.Services.AddSingleton<MainWindow>();
        builder.Services.AddSingleton<MainWindowViewModel>();
        builder.Services.AddSingleton<ThemeService>();
        builder.Services.AddSingleton<SettingsViewModel>();
        builder.Services.AddSingleton<CrawlerDashboardViewModel>();

        _host = builder.Build();
        var securityController = _host.Services.GetRequiredService<SecurityController>();
        SecurityProfile? securityProfile;
        try
        {
            await securityController.InitializeAsync();
            securityProfile = await securityController.GetProfileAsync();
        }
        catch (SecurityStoreException exception)
        {
            MessageBox.Show(
                $"Không thể tải dữ liệu bảo mật cục bộ: {exception.Message}",
                "Bảo mật Content Manager",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            _host.Dispose();
            Shutdown(-1);
            return;
        }

        var authenticationViewModel = _host.Services.GetRequiredService<AuthenticationViewModel>();
        authenticationViewModel.Initialize(
            securityProfile is null,
            securityProfile?.PasswordHint ?? string.Empty);
        if (_host.Services.GetRequiredService<AuthenticationWindow>().ShowDialog() != true)
        {
            _host.Dispose();
            Shutdown();
            return;
        }

        try
        {
            await _host.Services
                .GetRequiredService<ISettingsService>()
                .InitializeRuntimeSettingsAsync();
        }
        catch (SettingsStoreException exception)
        {
            Log.Warning(exception, "Không thể tải cài đặt thời gian chạy từ Cloudflare D1.");
        }
        catch (SettingsValidationException exception)
        {
            Log.Warning(exception, "Cài đặt thời gian chạy chứa giá trị không hợp lệ.");
        }

        UserSettings userSettings;
        try
        {
            userSettings = await _host.Services
                .GetRequiredService<ISettingsService>()
                .GetUserSettingsAsync();
        }
        catch (SettingsStoreException exception)
        {
            MessageBox.Show(
                $"Không thể tải cài đặt người dùng: {exception.Message}",
                "Content Manager",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            _host.Dispose();
            Shutdown(-1);
            return;
        }
        catch (SettingsValidationException exception)
        {
            MessageBox.Show(
                $"Cài đặt người dùng không hợp lệ: {exception.Message}",
                "Content Manager",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            _host.Dispose();
            Shutdown(-1);
            return;
        }

        _host.Services.GetRequiredService<SettingsViewModel>().InitializeUserSettings(userSettings);
        _host.Services.GetRequiredService<MainWindowViewModel>().IsSidebarExpanded =
            userSettings.Appearance.SidebarExpanded;
        logLevelSwitch.MinimumLevel = ResolveLogLevel(userSettings.Logs);
        await _host.StartAsync();
        MainWindow = _host.Services.GetRequiredService<MainWindow>();
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        MainWindow.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        try
        {
            if (_host is not null)
            {
                _host.Services.GetService<SettingsViewModel>()?.ClearSensitiveInputs();
                await _host.StopAsync();
            }
        }
        finally
        {
            _host?.Dispose();
            base.OnExit(e);
        }
    }

    private static LogEventLevel ResolveLogLevel(LogSettings settings)
    {
        if (settings.EnableDebugMode)
        {
            return LogEventLevel.Debug;
        }

        return settings.Level switch
        {
            "Verbose" => LogEventLevel.Verbose,
            "Debug" => LogEventLevel.Debug,
            "Warning" => LogEventLevel.Warning,
            "Error" => LogEventLevel.Error,
            "Fatal" => LogEventLevel.Fatal,
            _ => LogEventLevel.Information
        };
    }
}

