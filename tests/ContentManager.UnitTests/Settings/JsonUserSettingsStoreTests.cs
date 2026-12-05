using ContentManager.Application.Settings;
using ContentManager.Infrastructure.Settings;

namespace ContentManager.UnitTests.Settings;

public sealed class JsonUserSettingsStoreTests
{
    [Fact]
    public async Task RemoveAsync_RemovesLegacyConfigurationAndPreservesCloudflareAccountId()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"ContentManager.UnitTests-{Guid.NewGuid():N}");
        var filePath = Path.Combine(directory, "settings.json");
        var store = new JsonUserSettingsStore(filePath);

        try
        {
            await store.WriteAsync(LocalSettingsKeys.CloudflareD1AccountId, "account-id");
            await store.WriteAsync("appearance", AppearanceSettings.Default);

            await store.RemoveAsync("appearance");

            Assert.Equal(
                "account-id",
                await store.ReadAsync(LocalSettingsKeys.CloudflareD1AccountId, string.Empty));
            Assert.Equal(
                AppearanceSettings.Default,
                await store.ReadAsync("appearance", AppearanceSettings.Default));
            Assert.DoesNotContain(
                "\"appearance\"",
                await File.ReadAllTextAsync(filePath),
                StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
