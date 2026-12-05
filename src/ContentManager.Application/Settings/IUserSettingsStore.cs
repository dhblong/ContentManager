namespace ContentManager.Application.Settings;

public interface IUserSettingsStore
{
    Task<T> ReadAsync<T>(
        string key,
        T defaultValue,
        CancellationToken cancellationToken = default);

    Task WriteAsync<T>(
        string key,
        T value,
        CancellationToken cancellationToken = default);

    Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}
