using System.IO.Compression;
using System.Text;
using ContentManager.Application.Settings;

namespace ContentManager.Infrastructure.Settings;

public sealed class SettingsBackupFileStore : ISettingsBackupFileStore
{
    private const int MaximumBackupBytes = 1_048_576;
    private const string BackupEntryName = "settings.json";

    public async Task WriteAsync(
        string path,
        string json,
        CancellationToken cancellationToken = default)
    {
        ValidatePath(path);
        if (Encoding.UTF8.GetByteCount(json) > MaximumBackupBytes)
        {
            throw new SettingsValidationException("Tệp sao lưu cài đặt vượt quá giới hạn 1 MB.");
        }

        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var directoryPath = Path.GetDirectoryName(Path.GetFullPath(path))
                ?? throw new SettingsStoreException("Đường dẫn tệp sao lưu không có thư mục cha.");
            Directory.CreateDirectory(directoryPath);
            if (string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                await WriteZipAsync(temporaryPath, json, cancellationToken);
            }
            else
            {
                await File.WriteAllTextAsync(temporaryPath, json, new UTF8Encoding(false), cancellationToken);
            }

            File.Move(temporaryPath, path, true);
        }
        catch (IOException exception)
        {
            throw new SettingsStoreException("Không thể ghi tệp sao lưu cài đặt.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SettingsStoreException("Không có quyền truy cập tệp sao lưu cài đặt.", exception);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    public async Task<string> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        ValidatePath(path);
        try
        {
            string json;
            if (string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                await using var file = new FileStream(
                    path,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    4096,
                    useAsync: true);
                using var archive = new ZipArchive(file, ZipArchiveMode.Read);
                var entry = archive.GetEntry(BackupEntryName)
                    ?? throw new SettingsValidationException("Tệp ZIP không chứa settings.json.");
                if (entry.Length > MaximumBackupBytes)
                {
                    throw new SettingsValidationException("Tệp sao lưu cài đặt vượt quá giới hạn 1 MB.");
                }

                await using var entryStream = entry.Open();
                using var reader = new StreamReader(entryStream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                json = await reader.ReadToEndAsync(cancellationToken);
            }
            else
            {
                var fileInfo = new FileInfo(path);
                if (fileInfo.Length > MaximumBackupBytes)
                {
                    throw new SettingsValidationException("Tệp sao lưu cài đặt vượt quá giới hạn 1 MB.");
                }

                json = await File.ReadAllTextAsync(path, cancellationToken);
            }

            if (Encoding.UTF8.GetByteCount(json) > MaximumBackupBytes)
            {
                throw new SettingsValidationException("Tệp sao lưu cài đặt vượt quá giới hạn 1 MB.");
            }

            return json;
        }
        catch (IOException exception)
        {
            throw new SettingsStoreException("Không thể đọc tệp sao lưu cài đặt.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SettingsStoreException("Không có quyền truy cập tệp sao lưu cài đặt.", exception);
        }
        catch (InvalidDataException exception)
        {
            throw new SettingsValidationException($"Tệp sao lưu ZIP không hợp lệ: {exception.Message}");
        }
    }

    private static async Task WriteZipAsync(
        string path,
        string json,
        CancellationToken cancellationToken)
    {
        await using var file = new FileStream(
            path,
            FileMode.CreateNew,
            FileAccess.ReadWrite,
            FileShare.None,
            4096,
            useAsync: true);
        using var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true);
        var entry = archive.CreateEntry(BackupEntryName, CompressionLevel.Optimal);
        await using var entryStream = entry.Open();
        await using var writer = new StreamWriter(entryStream, new UTF8Encoding(false));
        await writer.WriteAsync(json.AsMemory(), cancellationToken);
    }

    private static void ValidatePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new SettingsValidationException("Vui lòng chọn tệp sao lưu cài đặt.");
        }

        var extension = Path.GetExtension(path);
        if (!string.Equals(extension, ".json", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(extension, ".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new SettingsValidationException("Tệp sao lưu phải có định dạng .json hoặc .zip.");
        }
    }
}
