using System.Globalization;
using System.Text.Json;
using ContentManager.Application.Settings;
using ContentManager.Domain.Settings;

namespace ContentManager.Infrastructure.Settings;

public sealed class D1SystemSettingsRepository(ICloudflareD1Client client)
    : ISystemSettingsRepository, IDatabaseBackupRepository
{
    private const string CreateTableSql = """
        CREATE TABLE IF NOT EXISTS system_settings (
            id TEXT NOT NULL PRIMARY KEY,
            category TEXT NOT NULL,
            setting_key TEXT NOT NULL,
            value TEXT NOT NULL,
            updated_at_utc TEXT NOT NULL,
            UNIQUE(category, setting_key)
        )
        """;

    private const string CreateStateTableSql = """
        CREATE TABLE IF NOT EXISTS settings_state (
            id TEXT NOT NULL PRIMARY KEY,
            version INTEGER NOT NULL,
            updated_at_utc TEXT NOT NULL
        )
        """;

    private const string InitializeStateSql = """
        INSERT OR IGNORE INTO settings_state (id, version, updated_at_utc)
        VALUES ('global', 0, ?)
        """;

    private const string ReadVersionSql = """
        SELECT version AS Version
        FROM settings_state
        WHERE id = 'global'
        """;

    private const string IncrementVersionSql = """
        UPDATE settings_state
        SET version = version + 1,
            updated_at_utc = ?
        WHERE id = 'global'
        """;

    private const string ReadAllSql = """
        SELECT id AS Id,
               category AS Category,
               setting_key AS SettingKey,
               value AS Value,
               updated_at_utc AS UpdatedAtUtc
        FROM system_settings
        """;

    private const string UpsertSql = """
        INSERT INTO system_settings (id, category, setting_key, value, updated_at_utc)
        VALUES (?, ?, ?, ?, ?)
        ON CONFLICT(category, setting_key) DO UPDATE SET
            value = excluded.value,
            updated_at_utc = excluded.updated_at_utc
        """;

    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private bool _schemaCreated;

    public async Task<IReadOnlyList<SystemSetting>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureSchemaAsync(cancellationToken);
        using var response = await client.QueryAsync(ReadAllSql, [], cancellationToken);

        try
        {
            var results = response.RootElement.GetProperty("result");
            if (results.GetArrayLength() == 0)
            {
                return [];
            }

            var rows = results[0].GetProperty("results");
            var settings = new List<SystemSetting>(rows.GetArrayLength());
            foreach (var row in rows.EnumerateArray())
            {
                var idText = row.GetProperty("Id").GetString();
                var category = row.GetProperty("Category").GetString();
                var key = row.GetProperty("SettingKey").GetString();
                var value = row.GetProperty("Value").GetString();
                var updatedAtText = row.GetProperty("UpdatedAtUtc").GetString();

                if (!Guid.TryParse(idText, out var id)
                    || category is null
                    || key is null
                    || value is null
                    || !DateTime.TryParse(
                        updatedAtText,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out var updatedAtUtc))
                {
                    throw new SettingsStoreException("Cloudflare D1 trả về một hàng cài đặt hệ thống không hợp lệ.");
                }

                settings.Add(new SystemSetting(id, category, key, value, updatedAtUtc));
            }

            return settings;
        }
        catch (KeyNotFoundException exception)
        {
            throw new SettingsStoreException("Cloudflare D1 trả về kết quả cài đặt không mong đợi.", exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new SettingsStoreException("Cloudflare D1 trả về kết quả cài đặt không mong đợi.", exception);
        }
    }

    public async Task UpsertAsync(
        IReadOnlyCollection<SystemSetting> settings,
        CancellationToken cancellationToken = default)
    {
        if (settings.Count == 0)
        {
            return;
        }

        await EnsureSchemaAsync(cancellationToken);
        var statements = settings
            .Select(setting => new D1Statement(
                UpsertSql,
                [
                    setting.Id.ToString("D"),
                    setting.Category,
                    setting.Key,
                    setting.Value,
                    setting.UpdatedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
                ]                ))
                .Append(new D1Statement(
                    IncrementVersionSql,
                    [DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)]))
            .ToArray();

        using var response = await client.BatchAsync(statements, cancellationToken);
        if (!response.RootElement.TryGetProperty("result", out var results)
            || results.ValueKind != JsonValueKind.Array
            || results.GetArrayLength() != statements.Length)
        {
            throw new SettingsStoreException("Cloudflare D1 chưa xác nhận tất cả thay đổi cài đặt.");
        }
    }

    public async Task<long> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        await EnsureSchemaAsync(cancellationToken);
        using var response = await client.QueryAsync(ReadVersionSql, [], cancellationToken);

        try
        {
            var results = response.RootElement.GetProperty("result");
            if (results.GetArrayLength() == 0)
            {
                throw new SettingsStoreException("Cloudflare D1 không trả về phiên bản cài đặt.");
            }

            var rows = results[0].GetProperty("results");
            if (rows.GetArrayLength() == 0
                || !rows[0].TryGetProperty("Version", out var version)
                || !version.TryGetInt64(out var versionValue))
            {
                throw new SettingsStoreException("Cloudflare D1 trả về phiên bản cài đặt không hợp lệ.");
            }

            return versionValue;
        }
        catch (KeyNotFoundException exception)
        {
            throw new SettingsStoreException("Cloudflare D1 trả về kết quả phiên bản cài đặt không mong đợi.", exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new SettingsStoreException("Cloudflare D1 trả về kết quả phiên bản cài đặt không mong đợi.", exception);
        }
    }

    public async Task TestConnectionAsync(CancellationToken cancellationToken = default)
    {
        await EnsureSchemaAsync(cancellationToken);
        using var response = await client.QueryAsync("SELECT 1 AS Connected", [], cancellationToken);
        if (!response.RootElement.TryGetProperty("result", out var results)
            || results.ValueKind != JsonValueKind.Array
            || results.GetArrayLength() == 0)
        {
            throw new SettingsStoreException("Cloudflare D1 không trả về kết quả kiểm tra kết nối.");
        }
    }

    public Task ExportAsync(string path, CancellationToken cancellationToken = default) =>
        client.ExportDatabaseAsync(path, cancellationToken);

    public async Task RestoreAsync(string path, CancellationToken cancellationToken = default)
    {
        await client.ImportDatabaseAsync(path, cancellationToken);
        _schemaCreated = false;
    }

    private async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        if (_schemaCreated)
        {
            return;
        }

        await _schemaGate.WaitAsync(cancellationToken);
        try
        {
            if (!_schemaCreated)
            {
                using var response = await client.QueryAsync(CreateTableSql, [], cancellationToken);
                using var stateResponse = await client.QueryAsync(CreateStateTableSql, [], cancellationToken);
                using var initializeResponse = await client.QueryAsync(
                    InitializeStateSql,
                    [DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)],
                    cancellationToken);
                _schemaCreated = true;
            }
        }
        finally
        {
            _schemaGate.Release();
        }
    }
}
