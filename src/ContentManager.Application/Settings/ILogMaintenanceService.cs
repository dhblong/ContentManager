namespace ContentManager.Application.Settings;

public interface ILogMaintenanceService
{
    string LogFolderPath { get; }

    void OpenFolder();

    int ClearArchivedLogs();
}
