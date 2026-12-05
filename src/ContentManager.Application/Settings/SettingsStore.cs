namespace ContentManager.Application.Settings;

public sealed class SettingsStore : ISettingsStore
{
    private RuntimeSettingsSnapshot _current = Freeze(RuntimeSettingsSnapshot.Default);

    public RuntimeSettingsSnapshot Current => Volatile.Read(ref _current);

    public GeneralSettings General => Current.User.General;

    public AppearanceSettings Appearance => Current.User.Appearance;

    public SecuritySettings Security => Current.Business.Security;

    public IReadOnlyList<WebsiteSettings> Websites => Current.Business.Websites;

    public IReadOnlyList<AiProviderSettings> AiProviders => Current.Business.AiProviders;

    public IReadOnlyList<PublishProviderSettings> PublishProviders => Current.Business.PublishProviders;

    public IReadOnlyList<StorageProviderSettings> StorageProviders => Current.Business.Storages;

    public event EventHandler<SettingsChangedEventArgs>? SettingsChanged;

    public event EventHandler<ThemeChangedEventArgs>? ThemeChanged;

    public event EventHandler<WebsiteChangedEventArgs>? WebsiteChanged;

    public event EventHandler<AiProviderChangedEventArgs>? AiProviderChanged;

    public event EventHandler<PublishProviderChangedEventArgs>? PublishProviderChanged;

    public void Replace(RuntimeSettingsSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var old = Interlocked.Exchange(ref _current, Freeze(snapshot));
        var current = Current;

        SettingsChanged?.Invoke(this, new SettingsChangedEventArgs(current.Version));
        if (old.User.Appearance != current.User.Appearance)
        {
            ThemeChanged?.Invoke(this, new ThemeChangedEventArgs(current.User.Appearance));
        }

        if (!old.Business.Websites.SequenceEqual(current.Business.Websites))
        {
            WebsiteChanged?.Invoke(this, new WebsiteChangedEventArgs(current.Business.Websites));
        }

        if (!old.Business.AiProviders.SequenceEqual(current.Business.AiProviders))
        {
            AiProviderChanged?.Invoke(this, new AiProviderChangedEventArgs(current.Business.AiProviders));
        }

        if (!old.Business.PublishProviders.SequenceEqual(current.Business.PublishProviders))
        {
            PublishProviderChanged?.Invoke(
                this,
                new PublishProviderChangedEventArgs(current.Business.PublishProviders));
        }
    }

    private static RuntimeSettingsSnapshot Freeze(RuntimeSettingsSnapshot snapshot)
    {
        var websites = Array.AsReadOnly(snapshot.Business.Websites.ToArray());
        return snapshot with
        {
            Business = snapshot.Business with
            {
                AiProviders = Array.AsReadOnly(snapshot.Business.AiProviders.ToArray()),
                PublishProviders = Array.AsReadOnly(snapshot.Business.PublishProviders.ToArray()),
                Storages = Array.AsReadOnly(snapshot.Business.Storages.ToArray()),
                Website = websites.FirstOrDefault() ?? WebsiteSettings.Default,
                WebsiteProfiles = websites
            }
        };
    }
}

public sealed class SettingsChangedEventArgs(long version) : EventArgs
{
    public long Version { get; } = version;
}

public sealed class ThemeChangedEventArgs(AppearanceSettings settings) : EventArgs
{
    public AppearanceSettings Settings { get; } = settings;
}

public sealed class WebsiteChangedEventArgs(IReadOnlyList<WebsiteSettings> settings) : EventArgs
{
    public IReadOnlyList<WebsiteSettings> Settings { get; } = settings;
}

public sealed class AiProviderChangedEventArgs(IReadOnlyList<AiProviderSettings> settings) : EventArgs
{
    public IReadOnlyList<AiProviderSettings> Settings { get; } = settings;
}

public sealed class PublishProviderChangedEventArgs(IReadOnlyList<PublishProviderSettings> settings) : EventArgs
{
    public IReadOnlyList<PublishProviderSettings> Settings { get; } = settings;
}
