using ContentManager.Domain.Settings;

namespace ContentManager.Application.Settings;

public interface ISystemSettingsRepository
{
    Task<IReadOnlyList<SystemSetting>> GetAllAsync(CancellationToken cancellationToken = default);

    Task UpsertAsync(
        IReadOnlyCollection<SystemSetting> settings,
        CancellationToken cancellationToken = default);

    Task<long> GetVersionAsync(CancellationToken cancellationToken = default);

    Task TestConnectionAsync(CancellationToken cancellationToken = default);
}
