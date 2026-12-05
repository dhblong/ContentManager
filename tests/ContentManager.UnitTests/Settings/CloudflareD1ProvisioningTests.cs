using System.Net;
using System.Security;
using System.Text;
using System.Text.Json;
using ContentManager.Application.Settings;
using ContentManager.Infrastructure.Settings;

namespace ContentManager.UnitTests.Settings;

public sealed class CloudflareD1ProvisioningTests
{
    [Fact]
    public async Task QueryAsync_UsesExistingContentManagerDatabase()
    {
        var handler = new RecordingHttpMessageHandler((method, uri, _, _) =>
        {
            if (method == HttpMethod.Get)
            {
                return Task.FromResult(JsonResponse(
                    """{"success":true,"result":[{"name":"content_manager","uuid":"existing-id"}]}"""));
            }

            return Task.FromResult(JsonResponse(
                """{"success":true,"result":[{"results":[{"Connected":1}]}]}"""));
        });
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient, "local-account");

        using var response = await client.QueryAsync("SELECT 1 AS Connected", []);

        Assert.True(response.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal(
            "/client/v4/accounts/local-account/d1/database",
            handler.Requests[0].Uri.AbsolutePath);
        Assert.Contains("name=content_manager", handler.Requests[0].Uri.Query, StringComparison.Ordinal);
        Assert.Equal(
            "/client/v4/accounts/local-account/d1/database/existing-id/query",
            handler.Requests[1].Uri.AbsolutePath);
    }

    [Fact]
    public async Task GetVersionAsync_CreatesDatabaseAndSettingsTablesWhenMissing()
    {
        var handler = new RecordingHttpMessageHandler(async (method, uri, body, cancellationToken) =>
        {
            if (method == HttpMethod.Get)
            {
                return JsonResponse("""{"success":true,"result":[]}""");
            }

            if (uri.AbsolutePath.EndsWith("/d1/database", StringComparison.Ordinal))
            {
                Assert.Equal("""{"name":"content_manager"}""", body);
                return JsonResponse(
                    """{"success":true,"result":{"name":"content_manager","uuid":"created-id"}}""");
            }

            using var requestBody = JsonDocument.Parse(body!);
            var sql = requestBody.RootElement.GetProperty("sql").GetString();
            if (sql is not null && sql.Contains("SELECT version AS Version", StringComparison.Ordinal))
            {
                return JsonResponse(
                    """{"success":true,"result":[{"results":[{"Version":0}]}]}""");
            }

            return JsonResponse("""{"success":true,"result":[{"results":[]}]}""");
        });
        using var httpClient = new HttpClient(handler);
        var client = CreateClient(httpClient);
        var repository = new D1SystemSettingsRepository(client);

        var version = await repository.GetVersionAsync();

        Assert.Equal(0, version);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal(HttpMethod.Post, handler.Requests[1].Method);
        Assert.Equal(
            "/client/v4/accounts/account-id/d1/database/created-id/query",
            handler.Requests[2].Uri.AbsolutePath);
        var executedSql = handler.Requests
            .Where(request => request.Uri.AbsolutePath.EndsWith("/query", StringComparison.Ordinal))
            .Select(request =>
            {
                using var document = JsonDocument.Parse(request.Body!);
                return document.RootElement.GetProperty("sql").GetString()!;
            })
            .ToArray();
        Assert.Contains(executedSql, sql => sql.Contains("CREATE TABLE IF NOT EXISTS system_settings", StringComparison.Ordinal));
        Assert.Contains(executedSql, sql => sql.Contains("CREATE TABLE IF NOT EXISTS settings_state", StringComparison.Ordinal));
        Assert.Contains(executedSql, sql => sql.Contains("INSERT OR IGNORE INTO settings_state", StringComparison.Ordinal));
    }

    private static CloudflareD1Client CreateClient(
        HttpClient httpClient,
        string? accountId = "account-id") =>
        new(
            httpClient,
            new CloudflareD1Options("environment-account"),
            new TestCredentialStore(),
            new TestUserSettingsStore(accountId));

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class RecordingHttpMessageHandler(
        Func<HttpMethod, Uri, string?, CancellationToken, Task<HttpResponseMessage>> respond)
        : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            var uri = request.RequestUri
                ?? throw new InvalidOperationException("Request URI is required.");
            Requests.Add(new RecordedRequest(request.Method, uri, body));
            return await respond(request.Method, uri, body, cancellationToken);
        }
    }

    private sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? Body);

    private sealed class TestCredentialStore : ICredentialStore
    {
        public bool Contains(string target) => true;

        public SecureString? Read(string target)
        {
            var secret = new SecureString();
            foreach (var character in "test-token")
            {
                secret.AppendChar(character);
            }

            secret.MakeReadOnly();
            return secret;
        }

        public void Save(string target, SecureString secret)
        {
        }

        public void Delete(string target)
        {
        }
    }

    private sealed class TestUserSettingsStore(string? accountId) : IUserSettingsStore
    {
        public Task<T> ReadAsync<T>(
            string key,
            T defaultValue,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(
                string.Equals(key, LocalSettingsKeys.CloudflareD1AccountId, StringComparison.Ordinal)
                && accountId is T storedAccountId
                    ? storedAccountId
                    : defaultValue);

        public Task WriteAsync<T>(
            string key,
            T value,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
