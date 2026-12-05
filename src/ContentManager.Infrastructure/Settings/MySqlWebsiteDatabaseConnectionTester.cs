using System.Runtime.InteropServices;
using System.Security;
using ContentManager.Application.Settings;
using MySqlConnector;

namespace ContentManager.Infrastructure.Settings;

public sealed class MySqlWebsiteDatabaseConnectionTester : IWebsiteDatabaseConnectionTester
{
    public async Task TestAsync(
        WebsiteDatabaseConnectionSettings settings,
        SecureString password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(password);

        var connectionString = new MySqlConnectionStringBuilder
        {
            Server = settings.Host,
            Port = checked((uint)settings.Port),
            Database = settings.Database,
            UserID = settings.Username,
            Password = ToPlainText(password),
            SslMode = settings.UseSsl ? MySqlSslMode.VerifyFull : MySqlSslMode.Disabled,
            ConnectionTimeout = 10,
            Pooling = false
        };

        try
        {
            await using var connection = new MySqlConnection(connectionString.ConnectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1";
            await command.ExecuteScalarAsync(cancellationToken);
        }
        catch (MySqlException exception)
        {
            throw new SettingsStoreException(
                $"Không thể kết nối database website: {exception.Message}",
                exception);
        }
    }

    private static string ToPlainText(SecureString secureString)
    {
        var pointer = Marshal.SecureStringToGlobalAllocUnicode(secureString);
        try
        {
            return Marshal.PtrToStringUni(pointer) ?? string.Empty;
        }
        finally
        {
            Marshal.ZeroFreeGlobalAllocUnicode(pointer);
        }
    }
}
