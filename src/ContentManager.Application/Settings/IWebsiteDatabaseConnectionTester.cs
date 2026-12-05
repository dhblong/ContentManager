using System.Security;

namespace ContentManager.Application.Settings;

public interface IWebsiteDatabaseConnectionTester
{
    Task TestAsync(
        WebsiteDatabaseConnectionSettings settings,
        SecureString password,
        CancellationToken cancellationToken = default);
}
