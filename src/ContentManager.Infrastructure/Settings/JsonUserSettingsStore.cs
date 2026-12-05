using System.Text.Json;
using System.Text.Json.Nodes;
using ContentManager.Application.Settings;

namespace ContentManager.Infrastructure.Settings;

public sealed class JsonUserSettingsStore(string filePath) : IUserSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<T> ReadAsync<T>(
        string key,
        T defaultValue,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(filePath))
            {
                return defaultValue;
            }

            var json = await File.ReadAllTextAsync(filePath, cancellationToken);
            try
            {
                var sections = JsonNode.Parse(json) as JsonObject
                    ?? throw new SettingsStoreException("Tệp cài đặt người dùng phải chứa một đối tượng JSON.");
                var section = sections[key];
                if (section is null)
                {
                    return defaultValue;
                }

                return section.Deserialize<T>(JsonOptions)
                    ?? throw new SettingsStoreException($"Phần cài đặt người dùng '{key}' đang trống.");
            }
            catch (JsonException exception)
            {
                throw new SettingsStoreException("Tệp cài đặt người dùng chứa JSON không hợp lệ.", exception);
            }
        }
        catch (IOException exception)
        {
            throw new SettingsStoreException("Không thể đọc tệp cài đặt người dùng.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SettingsStoreException("Không có quyền truy cập tệp cài đặt người dùng.", exception);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task WriteAsync<T>(
        string key,
        T value,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        string? temporaryPath = null;
        try
        {
            var directoryPath = Path.GetDirectoryName(filePath)
                ?? throw new SettingsStoreException("Đường dẫn tệp cài đặt người dùng không có thư mục cha.");
            Directory.CreateDirectory(directoryPath);

            var sections = new JsonObject();
            if (File.Exists(filePath))
            {
                var existingJson = await File.ReadAllTextAsync(filePath, cancellationToken);
                sections = JsonNode.Parse(existingJson) as JsonObject
                    ?? throw new SettingsStoreException("Tệp cài đặt người dùng phải chứa một đối tượng JSON.");
            }

            sections[key] = JsonSerializer.SerializeToNode(value, JsonOptions);
            temporaryPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllTextAsync(
                temporaryPath,
                sections.ToJsonString(JsonOptions),
                cancellationToken);
            File.Move(temporaryPath, filePath, true);
        }
        catch (JsonException exception)
        {
            throw new SettingsStoreException("Tệp cài đặt người dùng chứa JSON không hợp lệ.", exception);
        }
        catch (IOException exception)
        {
            throw new SettingsStoreException("Không thể lưu tệp cài đặt người dùng.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SettingsStoreException("Không có quyền truy cập tệp cài đặt người dùng.", exception);
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }

            _gate.Release();
        }
    }

    public async Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        string? temporaryPath = null;
        try
        {
            if (!File.Exists(filePath))
            {
                return;
            }

            var existingJson = await File.ReadAllTextAsync(filePath, cancellationToken);
            var sections = JsonNode.Parse(existingJson) as JsonObject
                ?? throw new SettingsStoreException("Tệp cài đặt người dùng phải chứa một đối tượng JSON.");
            if (!sections.Remove(key))
            {
                return;
            }

            temporaryPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllTextAsync(
                temporaryPath,
                sections.ToJsonString(JsonOptions),
                cancellationToken);
            File.Move(temporaryPath, filePath, true);
        }
        catch (JsonException exception)
        {
            throw new SettingsStoreException("Tệp cài đặt người dùng chứa JSON không hợp lệ.", exception);
        }
        catch (IOException exception)
        {
            throw new SettingsStoreException("Không thể cập nhật tệp cài đặt người dùng.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SettingsStoreException("Không có quyền truy cập tệp cài đặt người dùng.", exception);
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }

            _gate.Release();
        }
    }
}
