using System.Diagnostics;
using ContentManager.Application.Settings;

namespace ContentManager.Infrastructure.Settings;

public sealed class LogMaintenanceService : ILogMaintenanceService
{
    private readonly string _logFolderPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ContentManager",
        "Logs");

    public string LogFolderPath => _logFolderPath;

    public void OpenFolder()
    {
        Directory.CreateDirectory(_logFolderPath);
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{_logFolderPath}\"",
            UseShellExecute = true
        });
    }

    public int ClearArchivedLogs()
    {
        try
        {
            Directory.CreateDirectory(_logFolderPath);
            var activeLogFile = $"content-manager-{DateTime.Now:yyyyMMdd}.log";
            var deletedCount = 0;
            foreach (var logFile in Directory.EnumerateFiles(_logFolderPath, "content-manager-*.log"))
            {
                if (string.Equals(
                    Path.GetFileName(logFile),
                    activeLogFile,
                    StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                File.Delete(logFile);
                deletedCount++;
            }

            return deletedCount;
        }
        catch (IOException exception)
        {
            throw new SettingsStoreException("Không thể xóa các tệp nhật ký lưu trữ.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SettingsStoreException("Không có quyền truy cập các tệp nhật ký lưu trữ.", exception);
        }

    }
}
