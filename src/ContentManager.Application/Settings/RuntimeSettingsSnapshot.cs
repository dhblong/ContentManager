namespace ContentManager.Application.Settings;

public sealed record RuntimeSettingsSnapshot(
    long Version,
    bool IsBusinessSettingsLoaded,
    UserSettings User,
    BusinessSettings Business)
{
    public static RuntimeSettingsSnapshot Default { get; } =
        new(0, false, UserSettings.Default, BusinessSettings.Default);
}
