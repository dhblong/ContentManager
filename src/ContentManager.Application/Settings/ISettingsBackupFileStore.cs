namespace ContentManager.Application.Settings;

public interface ISettingsBackupFileStore
{
    Task WriteAsync(string path, string json, CancellationToken cancellationToken = default);

    Task<string> ReadAsync(string path, CancellationToken cancellationToken = default);
}
