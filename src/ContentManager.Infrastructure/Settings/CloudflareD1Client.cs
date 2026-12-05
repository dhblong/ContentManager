using System.Security.Cryptography;
using System.Net.Http.Headers;
using System.Security;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Runtime.InteropServices;
using System.Diagnostics;
using ContentManager.Application.Settings;

namespace ContentManager.Infrastructure.Settings;

public sealed record CloudflareD1Options(string? AccountId);

public sealed record D1Statement(string Sql, IReadOnlyList<string> Parameters);

public interface ICloudflareD1Client
{
    Task<JsonDocument> QueryAsync(
        string sql,
        IReadOnlyList<string> parameters,
        CancellationToken cancellationToken = default);

    Task<JsonDocument> BatchAsync(
        IReadOnlyList<D1Statement> statements,
        CancellationToken cancellationToken = default);

    Task ExportDatabaseAsync(string path, CancellationToken cancellationToken = default);

    Task ImportDatabaseAsync(string path, CancellationToken cancellationToken = default);
}

public sealed class CloudflareD1Client(
    HttpClient httpClient,
    CloudflareD1Options options,
    ICredentialStore credentialStore,
    IUserSettingsStore userSettingsStore) : ICloudflareD1Client
{
    private const string ApiTokenTarget = "ContentManager.CloudflareD1.ApiToken";
    private const string ApiBaseAddress = "https://api.cloudflare.com/client/v4";
    private const string DatabaseName = "content_manager";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _databaseResolutionGate = new(1, 1);
    private string? _databaseAccountId;
    private string? _databaseId;

    public Task<JsonDocument> QueryAsync(
        string sql,
        IReadOnlyList<string> parameters,
        CancellationToken cancellationToken = default) =>
        SendAsync("query", new D1Query(sql, parameters), cancellationToken);

    public Task<JsonDocument> BatchAsync(
        IReadOnlyList<D1Statement> statements,
        CancellationToken cancellationToken = default) =>
        SendAsync(
            "query",
            new D1Batch(statements.Select(statement =>
                new D1BatchStatement(statement.Sql, statement.Parameters)).ToArray()),
            cancellationToken);

    public async Task ExportDatabaseAsync(string path, CancellationToken cancellationToken = default)
    {
        ValidateSqlPath(path);
        var deadline = Stopwatch.StartNew();
        string? bookmark = null;
        while (deadline.Elapsed < TimeSpan.FromMinutes(10))
        {
            using var response = await SendAsync(
                "export",
                new D1ExportRequest("polling", bookmark),
                cancellationToken);
            var result = GetResult(response);
            var status = GetString(result, "status");

            if (string.Equals(status, "error", StringComparison.Ordinal))
            {
                throw new SettingsStoreException(
                    $"Xuất dữ liệu Cloudflare D1 thất bại: {GetString(result, "error") ?? "Lỗi xuất dữ liệu không xác định."}");
            }

            if (string.Equals(status, "complete", StringComparison.Ordinal))
            {
                var exportResult = result.GetProperty("result");
                var signedUrl = GetString(exportResult, "signed_url")
                    ?? throw new SettingsStoreException("Cloudflare D1 đã xuất dữ liệu nhưng không cung cấp URL tải xuống.");
                await DownloadSqlAsync(signedUrl, path, cancellationToken);
                return;
            }

            bookmark = GetString(result, "at_bookmark")
                ?? throw new SettingsStoreException("Tác vụ xuất Cloudflare D1 đang chạy nhưng thiếu mã theo dõi.");
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        throw new SettingsStoreException("Tác vụ xuất Cloudflare D1 đã quá thời gian chờ 10 phút.");
    }

    public async Task ImportDatabaseAsync(string path, CancellationToken cancellationToken = default)
    {
        ValidateSqlPath(path);
        var fileInfo = new FileInfo(path);
        if (!fileInfo.Exists)
        {
            throw new SettingsValidationException("Tệp sao lưu SQL đã chọn không tồn tại.");
        }

        const long maximumSqlBackupBytes = 100L * 1024 * 1024;
        if (fileInfo.Length == 0 || fileInfo.Length > maximumSqlBackupBytes)
        {
            throw new SettingsValidationException("Tệp sao lưu SQL phải có dung lượng từ 1 byte đến 100 MB.");
        }

        byte[] hash;
        try
        {
            await using var hashStream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                useAsync: true);
            hash = await MD5.HashDataAsync(hashStream, cancellationToken);
        }
        catch (IOException exception)
        {
            throw new SettingsStoreException("Không thể đọc tệp sao lưu SQL.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SettingsStoreException("Không có quyền truy cập tệp sao lưu SQL.", exception);
        }

        var etag = Convert.ToHexString(hash).ToLowerInvariant();
        using var initResponse = await SendAsync("import", new D1ImportInit("init", etag), cancellationToken);
        var initResult = GetResult(initResponse);
        var uploadUrl = GetString(initResult, "upload_url")
            ?? throw new SettingsStoreException("Cloudflare D1 không trả về URL tải lên.");
        var filename = GetString(initResult, "filename")
            ?? throw new SettingsStoreException("Cloudflare D1 không trả về tên tệp nhập dữ liệu.");

        var uploadUri = RequireHttpsUri(uploadUrl);
        await using var uploadStream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            useAsync: true);
        using var uploadRequest = new HttpRequestMessage(HttpMethod.Put, uploadUri)
        {
            Content = new StreamContent(uploadStream)
        };
        uploadRequest.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        try
        {
            using var uploadResponse = await httpClient.SendAsync(uploadRequest, cancellationToken);
            uploadResponse.EnsureSuccessStatusCode();
        }
        catch (HttpRequestException exception)
        {
            throw new SettingsStoreException("Không thể tải tệp sao lưu SQL lên Cloudflare.", exception);
        }

        using var ingestResponse = await SendAsync(
            "import",
            new D1ImportIngest("ingest", etag, filename),
            cancellationToken);
        await PollImportAsync(GetResult(ingestResponse), cancellationToken);
    }

    private async Task<JsonDocument> SendAsync(
        string action,
        object requestBody,
        CancellationToken cancellationToken)
    {
        var database = await GetDatabaseAsync(cancellationToken);
        var uri = CreateDatabaseUri(database.AccountId, database.DatabaseId, action);
        return await SendCloudflareRequestAsync(
            HttpMethod.Post,
            uri,
            requestBody,
            cancellationToken);
    }

    private async Task<(string AccountId, string DatabaseId)> GetDatabaseAsync(
        CancellationToken cancellationToken)
    {
        var accountId = await GetAccountIdAsync(cancellationToken);
        if (_databaseId is not null
            && string.Equals(_databaseAccountId, accountId, StringComparison.Ordinal))
        {
            return (accountId, _databaseId);
        }

        await _databaseResolutionGate.WaitAsync(cancellationToken);
        try
        {
            accountId = await GetAccountIdAsync(cancellationToken);
            if (_databaseId is not null
                && string.Equals(_databaseAccountId, accountId, StringComparison.Ordinal))
            {
                return (accountId, _databaseId);
            }

            _databaseId = null;
            _databaseAccountId = null;
            var collectionUri = CreateDatabaseCollectionUri(accountId);
            using (var response = await SendCloudflareRequestAsync(
                HttpMethod.Get,
                CreateDatabaseCollectionUri(accountId, "?name=content_manager&per_page=10000"),
                null,
                cancellationToken))
            {
                _databaseId = FindDatabaseId(response);
            }

            if (_databaseId is not null)
            {
                _databaseAccountId = accountId;
                return (accountId, _databaseId);
            }

            try
            {
                using var response = await SendCloudflareRequestAsync(
                    HttpMethod.Post,
                    collectionUri,
                    new D1CreateDatabase(DatabaseName),
                    cancellationToken);
                _databaseId = ReadCreatedDatabaseId(response);
                _databaseAccountId = accountId;
            }
            catch (SettingsStoreException)
            {
                using var response = await SendCloudflareRequestAsync(
                    HttpMethod.Get,
                    CreateDatabaseCollectionUri(accountId, "?name=content_manager&per_page=10000"),
                    null,
                    cancellationToken);
                _databaseId = FindDatabaseId(response);
                if (_databaseId is null)
                {
                    throw;
                }

                _databaseAccountId = accountId;
            }

            return (
                accountId,
                _databaseId ?? throw new SettingsStoreException(
                    $"Không tìm thấy hoặc không thể tạo database '{DatabaseName}'."));
        }
        finally
        {
            _databaseResolutionGate.Release();
        }
    }

    private async Task<JsonDocument> SendCloudflareRequestAsync(
        HttpMethod method,
        Uri uri,
        object? requestBody,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ReadApiToken());
        if (requestBody is not null)
        {
            request.Content = new StringContent(
                JsonSerializer.Serialize(requestBody, JsonOptions),
                Encoding.UTF8,
                "application/json");
        }

        try
        {
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new SettingsStoreException(
                    $"Cloudflare D1 trả về HTTP {(int)response.StatusCode}: {ExtractApiError(responseBody)}");
            }

            var document = JsonDocument.Parse(responseBody);
            if (!document.RootElement.TryGetProperty("success", out var success)
                || success.ValueKind != JsonValueKind.True)
            {
                var error = ExtractApiError(document.RootElement);
                document.Dispose();
                throw new SettingsStoreException($"Cloudflare D1 từ chối yêu cầu: {error}");
            }

            return document;
        }
        catch (HttpRequestException exception)
        {
            throw new SettingsStoreException("Không thể kết nối đến API Cloudflare D1.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SettingsStoreException("Yêu cầu đến API Cloudflare D1 đã quá thời gian chờ.", exception);
        }
        catch (JsonException exception)
        {
            throw new SettingsStoreException("Cloudflare D1 trả về phản hồi không hợp lệ.", exception);
        }
    }

    private async Task<string> GetAccountIdAsync(CancellationToken cancellationToken)
    {
        var accountId = await userSettingsStore.ReadAsync(
            LocalSettingsKeys.CloudflareD1AccountId,
            string.Empty,
            cancellationToken);
        if (string.IsNullOrWhiteSpace(accountId) && !string.IsNullOrWhiteSpace(options.AccountId))
        {
            accountId = options.AccountId.Trim();
            await userSettingsStore.WriteAsync(
                LocalSettingsKeys.CloudflareD1AccountId,
                accountId,
                cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(accountId))
        {
            throw new SettingsStoreException(
                "Hãy lưu Cloudflare AccountId trong Cài đặt > Nâng cao trước khi sử dụng cơ sở dữ liệu.");
        }

        return accountId.Trim();
    }

    private static Uri CreateDatabaseCollectionUri(string accountId, string query = "")
    {
        var escapedAccountId = Uri.EscapeDataString(accountId);
        return new Uri(
            $"{ApiBaseAddress}/accounts/{escapedAccountId}/d1/database{query}",
            UriKind.Absolute);
    }

    private static Uri CreateDatabaseUri(string accountId, string databaseId, string action)
    {
        var escapedAccountId = Uri.EscapeDataString(accountId);
        var escapedDatabaseId = Uri.EscapeDataString(databaseId);
        return new Uri(
            $"{ApiBaseAddress}/accounts/{escapedAccountId}/d1/database/{escapedDatabaseId}/{action}",
            UriKind.Absolute);
    }

    private static string? FindDatabaseId(JsonDocument response)
    {
        if (!response.RootElement.TryGetProperty("result", out var databases)
            || databases.ValueKind != JsonValueKind.Array)
        {
            throw new SettingsStoreException("Cloudflare D1 không trả về danh sách cơ sở dữ liệu hợp lệ.");
        }

        string? databaseId = null;
        foreach (var database in databases.EnumerateArray())
        {
            if (!string.Equals(GetString(database, "name"), DatabaseName, StringComparison.Ordinal))
            {
                continue;
            }

            var candidateId = GetString(database, "uuid");
            if (string.IsNullOrWhiteSpace(candidateId))
            {
                throw new SettingsStoreException(
                    $"Cloudflare D1 không trả về mã định danh của database '{DatabaseName}'.");
            }

            if (databaseId is not null)
            {
                throw new SettingsStoreException(
                    $"Tìm thấy nhiều database tên '{DatabaseName}' trong tài khoản Cloudflare.");
            }

            databaseId = candidateId;
        }

        return databaseId;
    }

    private static string ReadCreatedDatabaseId(JsonDocument response)
    {
        if (!response.RootElement.TryGetProperty("result", out var database)
            || database.ValueKind != JsonValueKind.Object
            || !string.Equals(GetString(database, "name"), DatabaseName, StringComparison.Ordinal))
        {
            throw new SettingsStoreException(
                $"Cloudflare D1 không xác nhận đã tạo database '{DatabaseName}'.");
        }

        var databaseId = GetString(database, "uuid");
        return string.IsNullOrWhiteSpace(databaseId)
            ? throw new SettingsStoreException(
                $"Cloudflare D1 không trả về mã định danh của database '{DatabaseName}'.")
            : databaseId;
    }

    private async Task DownloadSqlAsync(
        string signedUrl,
        string outputPath,
        CancellationToken cancellationToken)
    {
        var downloadUri = RequireHttpsUri(signedUrl);
        var temporaryPath = $"{outputPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using var response = await httpClient.GetAsync(
                downloadUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using var destination = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                useAsync: true);
            await source.CopyToAsync(destination, cancellationToken);
            File.Move(temporaryPath, outputPath, true);
        }
        catch (HttpRequestException exception)
        {
            throw new SettingsStoreException("Không thể tải bản xuất cơ sở dữ liệu D1 xuống.", exception);
        }
        catch (IOException exception)
        {
            throw new SettingsStoreException("Không thể ghi tệp bản xuất cơ sở dữ liệu D1.", exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new SettingsStoreException("Không có quyền truy cập tệp bản xuất cơ sở dữ liệu D1.", exception);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private async Task PollImportAsync(JsonElement result, CancellationToken cancellationToken)
    {
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            var status = GetString(result, "status");
            if (string.Equals(status, "complete", StringComparison.Ordinal))
            {
                return;
            }

            if (string.Equals(status, "error", StringComparison.Ordinal))
            {
                throw new SettingsStoreException(
                    $"Nhập dữ liệu Cloudflare D1 thất bại: {GetString(result, "error") ?? "Lỗi nhập dữ liệu không xác định."}");
            }

            if (deadline.Elapsed >= TimeSpan.FromMinutes(10))
            {
                throw new SettingsStoreException("Tác vụ nhập Cloudflare D1 đã quá thời gian chờ 10 phút.");
            }

            var bookmark = GetString(result, "at_bookmark")
                ?? throw new SettingsStoreException("Tác vụ nhập Cloudflare D1 đang chạy nhưng thiếu mã theo dõi.");
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            using var pollResponse = await SendAsync(
                "import",
                new D1ImportPoll("poll", bookmark),
                cancellationToken);
            result = GetResult(pollResponse);
        }
    }

    private static JsonElement GetResult(JsonDocument response)
    {
        if (!response.RootElement.TryGetProperty("result", out var result)
            || result.ValueKind != JsonValueKind.Object)
        {
            throw new SettingsStoreException("Cloudflare D1 không trả về kết quả thao tác.");
        }

        return result;
    }

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property)
        && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static Uri RequireHttpsUri(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new SettingsStoreException("Cloudflare trả về URL HTTPS không hợp lệ.");
        }

        return uri;
    }

    private static void ValidateSqlPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)
            || !string.Equals(Path.GetExtension(path), ".sql", StringComparison.OrdinalIgnoreCase))
        {
            throw new SettingsValidationException("Vui lòng chọn tệp sao lưu cơ sở dữ liệu .sql.");
        }
    }

    private string ReadApiToken()
    {
        using var token = credentialStore.Read(ApiTokenTarget);
        if (token is null || token.Length == 0)
        {
            throw new SettingsStoreException(
                "Hãy lưu mã truy cập Cloudflare D1 trong Cài đặt > Nâng cao trước khi truy cập cài đặt nghiệp vụ.");
        }

        var tokenPointer = Marshal.SecureStringToGlobalAllocUnicode(token);
        try
        {
            return Marshal.PtrToStringUni(tokenPointer)
                ?? throw new SettingsStoreException("Không thể đọc mã truy cập Cloudflare D1 đã lưu.");
        }
        finally
        {
            Marshal.ZeroFreeGlobalAllocUnicode(tokenPointer);
        }
    }

    private static string ExtractApiError(string responseBody)
    {
        try
        {
            using var document = JsonDocument.Parse(responseBody);
            return ExtractApiError(document.RootElement);
        }
        catch (JsonException)
        {
            return "The response body was not valid JSON.";
        }
    }

    private static string ExtractApiError(JsonElement root)
    {
        if (!root.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Array)
        {
            return "No additional error details were returned.";
        }

        var messages = new List<string>();
        foreach (var error in errors.EnumerateArray())
        {
            if (error.TryGetProperty("message", out var message)
                && message.ValueKind == JsonValueKind.String
                && message.GetString() is { Length: > 0 } text)
            {
                messages.Add(text);
            }
        }

        return messages.Count == 0
            ? "No additional error details were returned."
            : string.Join("; ", messages);
    }

    private sealed record D1Query(string Sql, IReadOnlyList<string> Params);

    private sealed record D1CreateDatabase(string Name);

    private sealed record D1Batch(IReadOnlyList<D1BatchStatement> Batch);

    private sealed record D1BatchStatement(string Sql, IReadOnlyList<string> Params);

    private sealed record D1ExportRequest(
        [property: JsonPropertyName("output_format")] string OutputFormat,
        [property: JsonPropertyName("current_bookmark")]
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? CurrentBookmark);

    private sealed record D1ImportInit(string Action, string Etag);

    private sealed record D1ImportIngest(string Action, string Etag, string Filename);

    private sealed record D1ImportPoll(
        string Action,
        [property: JsonPropertyName("current_bookmark")] string CurrentBookmark);
}
