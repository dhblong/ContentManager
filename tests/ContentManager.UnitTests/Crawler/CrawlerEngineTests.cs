using System.Net;
using System.Text;
using System.Collections.Concurrent;
using ContentManager.Crawler.Abstractions;
using ContentManager.Crawler.Models;
using ContentManager.Crawler.Services;

namespace ContentManager.UnitTests.Crawler;

public sealed class CrawlerEngineTests
{
    [Fact]
    public async Task StartAsync_CrawlsUniqueUrlsAndKeepsLinksFromEachSourcePage()
    {
        var repository = new RecordingCrawlRepository();
        using var httpClient = new HttpClient(new HtmlResponseHandler(path => path switch
        {
            "/" => """
                <a href="/first">First</a>
                <a href="/second">Second</a>
                """,
            "/first" => """<a href="/shared">Shared from first</a>""",
            "/second" => """<a href="/shared">Shared from second</a>""",
            "/shared" => "<title>Shared</title>",
            _ => throw new InvalidOperationException($"Unexpected path: {path}")
        }));
        var engine = new CrawlerEngine(
            httpClient,
            repository,
            new PublicWebAddressPolicy(),
            new HtmlPageParser());
        var persistedProgressUrls = new HashSet<Guid>();
        engine.ProgressChanged += (_, args) =>
        {
            foreach (var url in args.Progress.PersistedUrls)
            {
                Assert.Contains(url.Id, repository.Urls.Keys);
                persistedProgressUrls.Add(url.Id);
            }
        };

        var job = await engine.StartAsync(
            new Uri("http://8.8.8.8"),
            new CrawlOptions(MaximumDepth: 2, MaximumUrls: 4, ConcurrentRequests: 2));

        Assert.Equal(CrawlJobStatus.Completed, job.Status);
        Assert.Equal(4, job.TotalUrls);
        Assert.Equal(4, repository.Urls.Values.Count(url => url.IsVisited));
        Assert.Equal(4, repository.Urls.Count);
        Assert.Equal(4, persistedProgressUrls.Count);
        Assert.Equal(4, repository.Links.Count);
        Assert.Equal(2, repository.Links
            .Where(link => repository.Urls[link.TargetUrlId].Url == "http://8.8.8.8/shared")
            .Select(link => link.SourceUrlId)
            .Distinct()
            .Count());
        Assert.Single(repository.Snapshots);
    }

    [Fact]
    public async Task ResumeAsync_ContinuesPersistedQueueWithoutRevisitingCompletedPages()
    {
        using var cancellation = new CancellationTokenSource();
        var repository = new RecordingCrawlRepository
        {
            AfterUrlSave = urls =>
            {
                if (urls.Any(url => url.IsVisited))
                {
                    cancellation.Cancel();
                }
            }
        };
        var requests = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);
        using var httpClient = new HttpClient(new HtmlResponseHandler(path =>
        {
            requests.AddOrUpdate(path, 1, (_, count) => count + 1);
            return path == "/"
                ? """<title>Home</title><a href="/first">First</a><a href="/second">Second</a>"""
                : $"<title>{path.Trim('/')}</title>";
        }));
        var engine = new CrawlerEngine(
            httpClient,
            repository,
            new PublicWebAddressPolicy(),
            new HtmlPageParser());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.StartAsync(
            new Uri("http://8.8.8.8"),
            new CrawlOptions(MaximumDepth: 2, MaximumUrls: 10, ConcurrentRequests: 2),
            cancellation.Token));
        var cancelledJob = Assert.Single(repository.Jobs.Values);
        Assert.Equal(CrawlJobStatus.Cancelled, cancelledJob.Status);

        repository.AfterUrlSave = null;
        var resumedJob = await engine.ResumeAsync(
            cancelledJob.Id,
            new CrawlOptions(MaximumDepth: 2, MaximumUrls: 10, ConcurrentRequests: 2));

        Assert.Equal(CrawlJobStatus.Completed, resumedJob.Status);
        Assert.Equal(1, requests["/"]);
        Assert.Equal(1, requests["/first"]);
        Assert.Equal(1, requests["/second"]);
    }

    private sealed class HtmlResponseHandler(Func<string, string> htmlForPath) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath
                ?? throw new InvalidOperationException("Request URI is required.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(htmlForPath(path), Encoding.UTF8, "text/html")
            });
        }
    }

    private sealed class RecordingCrawlRepository : ICrawlRepository
    {
        public Dictionary<Guid, CrawlUrl> Urls { get; } = [];

        public Dictionary<Guid, CrawlJob> Jobs { get; } = [];

        public List<CrawlLink> Links { get; } = [];

        public List<CrawlSnapshot> Snapshots { get; } = [];

        public Action<IReadOnlyCollection<CrawlUrl>>? AfterUrlSave { get; set; }

        public Task InitializeAsync(CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task CreateJobAsync(CrawlJob job, CancellationToken cancellationToken = default)
        {
            Jobs[job.Id] = job;
            return Task.CompletedTask;
        }

        public Task SaveBatchAsync(
            IReadOnlyCollection<CrawlUrl> urls,
            IReadOnlyCollection<CrawlLink> links,
            IReadOnlyCollection<CrawlIssue> issues,
            CancellationToken cancellationToken = default)
        {
            foreach (var url in urls)
            {
                Urls[url.Id] = url;
            }

            Links.AddRange(links);
            AfterUrlSave?.Invoke(urls);
            return Task.CompletedTask;
        }

        public Task UpdateJobAsync(CrawlJob job, CancellationToken cancellationToken = default)
        {
            Jobs[job.Id] = job;
            return Task.CompletedTask;
        }

        public Task<CrawlJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Jobs.GetValueOrDefault(jobId));

        public Task<IReadOnlyList<CrawlUrl>> GetUrlsAsync(
            Guid jobId,
            int limit = 500,
            string? search = null,
            int offset = 0,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CrawlUrl>>(
                Urls.Values.Where(url => url.JobId == jobId).Skip(offset).Take(limit).ToArray());

        public Task<IReadOnlyList<CrawlUrl>> GetPendingUrlsAsync(
            Guid jobId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CrawlUrl>>(
                Urls.Values.Where(url => url.JobId == jobId && !url.IsVisited).ToArray());

        public Task<IReadOnlyList<CrawlIssueDetails>> GetIssuesAsync(
            Guid jobId,
            int limit = 500,
            int offset = 0,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CrawlIssueDetails>>([]);

        public Task<int> GetIssueCountAsync(Guid jobId, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);

        public Task<IReadOnlyList<CrawlLinkDetails>> GetLinksAsync(
            Guid jobId,
            int limit = 500,
            int offset = 0,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CrawlLinkDetails>>([]);

        public Task SaveSnapshotAsync(CrawlSnapshot snapshot, CancellationToken cancellationToken = default)
        {
            Snapshots.Add(snapshot);
            return Task.CompletedTask;
        }

        public Task<CrawlSnapshotComparison?> GetSnapshotComparisonAsync(
            Guid jobId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<CrawlSnapshotComparison?>(null);

        public Task<IReadOnlyList<CrawlSchedule>> GetSchedulesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CrawlSchedule>>([]);

        public Task<IReadOnlyList<CrawlSchedule>> GetDueSchedulesAsync(
            DateTime utcNow,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CrawlSchedule>>([]);

        public Task SaveScheduleAsync(
            CrawlSchedule schedule,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<IReadOnlyList<CrawlJobSummary>> GetRecentJobsAsync(
            int limit = 50,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CrawlJobSummary>>([]);
    }
}
