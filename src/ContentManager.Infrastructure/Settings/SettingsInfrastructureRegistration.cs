using ContentManager.Application.Settings;
using ContentManager.Application.Security;
using ContentManager.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContentManager.Infrastructure.Settings;

public static class SettingsInfrastructureRegistration
{
    public static IServiceCollection AddSettingsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var settingsPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ContentManager",
            "settings.json");
        services.AddSingleton<IUserSettingsStore>(_ => new JsonUserSettingsStore(settingsPath));
        services.AddSingleton<ICredentialStore, WindowsCredentialStore>();
        var securityPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ContentManager",
            "Security",
            "security.dat");
        services.AddSingleton<IEncryptionService, DpapiEncryptionService>();
        services.AddSingleton<ISecurityRepository>(provider =>
            new DpapiSecurityRepository(
                securityPath,
                provider.GetRequiredService<IEncryptionService>()));
        services.AddSingleton<ISettingsBackupFileStore, SettingsBackupFileStore>();
        services.AddSingleton<ILogMaintenanceService, LogMaintenanceService>();
        services.AddSingleton(new CloudflareD1Options(
            configuration["CloudflareD1:AccountId"]));
        services.AddHttpClient<ICloudflareD1Client, CloudflareD1Client>();
        services.AddSingleton<D1SystemSettingsRepository>();
        services.AddSingleton<ISystemSettingsRepository>(provider =>
            provider.GetRequiredService<D1SystemSettingsRepository>());
        services.AddSingleton<IDatabaseBackupRepository>(provider =>
            provider.GetRequiredService<D1SystemSettingsRepository>());
        services.AddSingleton<IWebsiteDatabaseConnectionTester, MySqlWebsiteDatabaseConnectionTester>();
        return services;
    }
}
