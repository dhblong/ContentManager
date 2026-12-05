using System.Text.Json;
using ContentManager.Application.Settings;
using ContentManager.Crawler.Models;
using ContentManager.Infrastructure.Crawler;
using ContentManager.Infrastructure.Settings;

namespace ContentManager.UnitTests.Crawler;

public sealed class D1CrawlerRepositoryTests
{
    [Fact]
    public async Task CreateJobAsync_CreatesCrawlerSchemaAndPassesJobValuesAsParameters()
    {
        var client = new RecordingD1Client();
        var repository = new D1CrawlerRepository(client);
        var job = new CrawlJob(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "example.com",
            "https://example.com/?q='value'",
            CrawlJobStatus.Running,
            DateTime.UtcNow,
            null,
            1,
            0);

        await repository.CreateJobAsync(job);

        Assert.Contains(
            client.Batches[0],
            statement => statement.Sql.Contains("CREATE TABLE IF NOT EXISTS crawl_jobs", StringComparison.Ordinal));
        Assert.Contains(
            client.Batches[0],
            statement => statement.Sql.Contains("CREATE TABLE IF NOT EXISTS crawl_urls", StringComparison.Ordinal));
        var statement = Assert.Single(client.Batches[^1]);
        Assert.DoesNotContain(job.RootUrl, statement.Sql, StringComparison.Ordinal);
        Assert.Contains(job.RootUrl, statement.Parameters);
    }

    [Fact]
    public async Task CreateJobAsync_ThrowsWhenD1ReportsStatementFailure()
    {
        var client = new RecordingD1Client
        {
            BatchResponse = batchIndex => batchIndex == 1
                ? """{"result":[{"success":false,"error":"SQL statement failed"}]}"""
                : null
        };
        var repository = new D1CrawlerRepository(client);
        var job = new CrawlJob(
            Guid.NewGuid(),
            null,
            "example.com",
            "https://example.com",
            CrawlJobStatus.Running,
            DateTime.UtcNow,
            null,
            1,
            0);

        var exception = await Assert.ThrowsAsync<SettingsStoreException>(
            () => repository.CreateJobAsync(job));

        Assert.Contains("SQL statement failed", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetUrlsAsync_UsesParameterizedSearchAndPagination()
    {
        var client = new RecordingD1Client();
        var repository = new D1CrawlerRepository(client);
        var jobId = Guid.NewGuid();

        await repository.GetUrlsAsync(jobId, 20, "summer", 40);

        var query = Assert.Single(client.QueryRequests);
        Assert.DoesNotContain("summer", query.Sql, StringComparison.Ordinal);
        Assert.Equal(
            [jobId.ToString("D"), "summer", "summer", "20", "40"],
            query.Parameters);
    }

    [Fact]
    public async Task GetUrlsAsync_ParsesIntegerValuesReturnedAsStrings()
    {
        var urlId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var client = new RecordingD1Client
        {
            QueryResponse = _ => CreateUrlQueryResponse(urlId, jobId, "2", "200", "1")
        };
        var repository = new D1CrawlerRepository(client);

        var result = await repository.GetUrlsAsync(jobId);

        var url = Assert.Single(result);
        Assert.Equal(urlId, url.Id);
        Assert.Equal(2, url.Depth);
        Assert.Equal(200, url.StatusCode);
        Assert.True(url.IsVisited);
    }

    [Fact]
    public async Task GetUrlsAsync_ParsesNumericAndNullIntegerValues()
    {
        var urlId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var client = new RecordingD1Client
        {
            QueryResponse = _ => CreateUrlQueryResponse(urlId, jobId, 0, null, 0)
        };
        var repository = new D1CrawlerRepository(client);

        var result = await repository.GetUrlsAsync(jobId);

        var url = Assert.Single(result);
        Assert.Equal(0, url.Depth);
        Assert.Null(url.StatusCode);
        Assert.False(url.IsVisited);
    }

    [Fact]
    public async Task GetUrlsAsync_TreatsEmptyStatusCodeAsNull()
    {
        var jobId = Guid.NewGuid();
        var client = new RecordingD1Client
        {
            QueryResponse = _ => CreateUrlQueryResponse(Guid.NewGuid(), jobId, "2", "", "1")
        };
        var repository = new D1CrawlerRepository(client);

        var result = await repository.GetUrlsAsync(jobId);

        Assert.Null(Assert.Single(result).StatusCode);
    }

    [Fact]
    public async Task GetUrlsAsync_RejectsInvalidIntegerStringsAsSettingsStoreException()
    {
        var jobId = Guid.NewGuid();
        var client = new RecordingD1Client
        {
            QueryResponse = _ => CreateUrlQueryResponse(Guid.NewGuid(), jobId, 0, "not-a-number", 0)
        };
        var repository = new D1CrawlerRepository(client);

        await Assert.ThrowsAsync<SettingsStoreException>(() => repository.GetUrlsAsync(jobId));
    }

    [Fact]
    public async Task SaveBatchAsync_StoresMissingStatusCodeAsNull()
    {
        var client = new RecordingD1Client();
        var repository = new D1CrawlerRepository(client);
        var url = new CrawlUrl(
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            "https://example.com/",
            "/",
            0,
            null,
            null,
            null,
            null,
            null,
            null,
            false,
            DateTime.UtcNow,
            null);

        await repository.SaveBatchAsync([url], [], []);

        var statement = Assert.Single(client.Batches[^1]);
        Assert.Equal(string.Empty, statement.Parameters[6]);
        Assert.Contains(
            "depth, status_code, content_type",
            statement.Sql,
            StringComparison.Ordinal);
        Assert.Contains(
            "?, ?, NULLIF(?, ''), NULLIF(?, '')",
            statement.Sql,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetUrlsAsync_AllowsTheMaximumCrawlSizeForResume()
    {
        var client = new RecordingD1Client();
        var repository = new D1CrawlerRepository(client);

        await repository.GetUrlsAsync(Guid.NewGuid(), 100_000);

        Assert.Contains("100000", Assert.Single(client.QueryRequests).Parameters);
    }

    [Fact]
    public async Task GetSnapshotComparisonAsync_MapsUrlAndMetadataChanges()
    {
        var currentJobId = Guid.NewGuid();
        var previousJobId = Guid.NewGuid();
        var client = new RecordingD1Client
        {
            QueryResponse = sql => sql.Contains("current_snapshot", StringComparison.Ordinal)
                ? $$"""{"result":[{"results":[{"CurrentJobId":"{{currentJobId:D}}","CurrentUrlCount":12,"CurrentIssueCount":4,"PreviousJobId":"{{previousJobId:D}}","PreviousUrlCount":10,"PreviousIssueCount":3}]}]}"""
                : """{"result":[{"results":[{"AddedUrlCount":3,"RemovedUrlCount":1,"ChangedMetadataCount":2}]}]}"""
        };
        var repository = new D1CrawlerRepository(client);

        var comparison = await repository.GetSnapshotComparisonAsync(currentJobId);

        Assert.NotNull(comparison);
        Assert.Equal(currentJobId, comparison.CurrentJobId);
        Assert.Equal(previousJobId, comparison.PreviousJobId);
        Assert.Equal(3, comparison.AddedUrlCount);
        Assert.Equal(1, comparison.RemovedUrlCount);
        Assert.Equal(2, comparison.ChangedMetadataCount);
        Assert.Equal(4, comparison.CurrentIssueCount);
        Assert.Equal(3, comparison.PreviousIssueCount);
    }

    [Fact]
    public async Task SaveScheduleAsync_PersistsExplicitOptInAndInterval()
    {
        var client = new RecordingD1Client();
        var repository = new D1CrawlerRepository(client);
        var schedule = new CrawlSchedule(Guid.NewGuid(), 12, true, DateTime.UtcNow.AddHours(12));

        await repository.SaveScheduleAsync(schedule);

        var statement = Assert.Single(client.Batches[^1]);
        Assert.Contains("ON CONFLICT(website_id)", statement.Sql, StringComparison.Ordinal);
        Assert.Contains(schedule.WebsiteId.ToString("D"), statement.Parameters);
        Assert.Contains("12", statement.Parameters);
        Assert.Contains("1", statement.Parameters);
    }

    private static string CreateUrlQueryResponse(
        Guid urlId,
        Guid jobId,
        object? depth,
        object? statusCode,
        object? isVisited) =>
        JsonSerializer.Serialize(new
        {
            result = new[]
            {
                new
                {
                    results = new[]
                    {
                        new
                        {
                            Id = urlId,
                            JobId = jobId,
                            ParentUrlId = (Guid?)null,
                            Url = "https://example.com/",
                            Path = "/",
                            Depth = depth,
                            StatusCode = statusCode,
                            ContentType = "text/html",
                            Title = "Example",
                            MetaDescription = (string?)null,
                            CanonicalUrl = (string?)null,
                            H1 = (string?)null,
                            IsVisited = isVisited,
                            DiscoveredAtUtc = "2026-12-05T00:00:00Z",
                            LastCrawledAtUtc = "2026-12-05T00:01:00Z"
                        }
                    }
                }
            }
        });

    private sealed class RecordingD1Client : ICloudflareD1Client
    {
        public List<string> Queries { get; } = [];

        public List<RecordedQuery> QueryRequests { get; } = [];

        public List<IReadOnlyList<D1Statement>> Batches { get; } = [];

        public Func<string, string>? QueryResponse { get; init; }

        public Func<int, string?>? BatchResponse { get; init; }

        public Task<JsonDocument> QueryAsync(
            string sql,
            IReadOnlyList<string> parameters,
            CancellationToken cancellationToken = default)
        {
            Queries.Add(sql);
            QueryRequests.Add(new RecordedQuery(sql, parameters.ToArray()));
            return Task.FromResult(JsonDocument.Parse(
                QueryResponse?.Invoke(sql) ?? """{"result":[{"results":[]}]}"""));
        }

        public Task<JsonDocument> BatchAsync(
            IReadOnlyList<D1Statement> statements,
            CancellationToken cancellationToken = default)
        {
            var batchIndex = Batches.Count;
            Batches.Add(statements.ToArray());
            var response = BatchResponse?.Invoke(batchIndex);
            if (response is not null)
            {
                return Task.FromResult(JsonDocument.Parse(response));
            }

            var results = string.Join(",", statements.Select(_ => """{"success":true}"""));
            return Task.FromResult(JsonDocument.Parse($"{{\"result\":[{results}]}}"));
        }

        public Task ExportDatabaseAsync(string path, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ImportDatabaseAsync(string path, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public sealed record RecordedQuery(string Sql, IReadOnlyList<string> Parameters);
    }
}
