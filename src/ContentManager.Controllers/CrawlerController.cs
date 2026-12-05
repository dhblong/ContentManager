using ContentManager.Crawler.Abstractions;
using ContentManager.Crawler.Models;

namespace ContentManager.Controllers;

public sealed class CrawlerController(ICrawlerEngine engine, ICrawlRepository repository)
{
    public event EventHandler<CrawlProgressEventArgs>? ProgressChanged
    {
        add => engine.ProgressChanged += value;
        remove => engine.ProgressChanged -= value;
    }

    public bool IsRunning => engine.IsRunning;

    public Task<CrawlJob> StartAsync(
        Uri rootUri,
        CrawlOptions options,
        CancellationToken cancellationToken = default) =>
        engine.StartAsync(rootUri, options, cancellationToken);

    public Task<CrawlJob> ResumeAsync(
        Guid jobId,
        CrawlOptions options,
        CancellationToken cancellationToken = default) =>
        engine.ResumeAsync(jobId, options, cancellationToken);

    public Task<IReadOnlyList<CrawlJobSummary>> GetRecentJobsAsync(
        CancellationToken cancellationToken = default) =>
        engine.GetRecentJobsAsync(cancellationToken);

    public Task<CrawlJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        repository.GetJobAsync(jobId, cancellationToken);

    public Task<IReadOnlyList<CrawlUrl>> GetUrlsAsync(
        Guid jobId,
        int limit = 500,
        string? search = null,
        int offset = 0,
        CancellationToken cancellationToken = default) =>
        repository.GetUrlsAsync(jobId, limit, search, offset, cancellationToken);

    public Task<IReadOnlyList<CrawlIssueDetails>> GetIssuesAsync(
        Guid jobId,
        int limit = 500,
        int offset = 0,
        CancellationToken cancellationToken = default) =>
        repository.GetIssuesAsync(jobId, limit, offset, cancellationToken);

    public Task<IReadOnlyList<CrawlLinkDetails>> GetLinksAsync(
        Guid jobId,
        int limit = 500,
        int offset = 0,
        CancellationToken cancellationToken = default) =>
        repository.GetLinksAsync(jobId, limit, offset, cancellationToken);

    public Task<CrawlSnapshotComparison?> GetSnapshotComparisonAsync(
        Guid jobId,
        CancellationToken cancellationToken = default) =>
        repository.GetSnapshotComparisonAsync(jobId, cancellationToken);

    public Task<IReadOnlyList<CrawlSchedule>> GetSchedulesAsync(
        CancellationToken cancellationToken = default) =>
        repository.GetSchedulesAsync(cancellationToken);

    public Task SaveScheduleAsync(
        CrawlSchedule schedule,
        CancellationToken cancellationToken = default) =>
        repository.SaveScheduleAsync(schedule, cancellationToken);
}
