namespace ContentManager.Application.Settings;

public interface IConfigurationCenter
{
    RuntimeSettingsSnapshot Current { get; }

    GeneralSettings General { get; }

    AppearanceSettings Appearance { get; }

    SecuritySettings Security { get; }

    IReadOnlyList<WebsiteSettings> Websites { get; }

    IReadOnlyList<AiProviderSettings> AiProviders { get; }

    IReadOnlyList<PublishProviderSettings> PublishProviders { get; }

    IReadOnlyList<StorageProviderSettings> StorageProviders { get; }

    event EventHandler<SettingsChangedEventArgs>? SettingsChanged;

    event EventHandler<ThemeChangedEventArgs>? ThemeChanged;

    event EventHandler<WebsiteChangedEventArgs>? WebsiteChanged;

    event EventHandler<AiProviderChangedEventArgs>? AiProviderChanged;

    event EventHandler<PublishProviderChangedEventArgs>? PublishProviderChanged;
}

public interface ISettingsStore : IConfigurationCenter
{
    void Replace(RuntimeSettingsSnapshot snapshot);
}
