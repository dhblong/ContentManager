namespace ContentManager.Application.Settings;

public interface IDatabaseBackupRepository
{
    Task ExportAsync(string path, CancellationToken cancellationToken = default);

    Task RestoreAsync(string path, CancellationToken cancellationToken = default);
}
