using ContentManager.Crawler.Models;

namespace ContentManager.Crawler.Abstractions;

public interface ICrawlRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task CreateJobAsync(CrawlJob job, CancellationToken cancellationToken = default);

    Task SaveBatchAsync(
        IReadOnlyCollection<CrawlUrl> urls,
        IReadOnlyCollection<CrawlLink> links,
        IReadOnlyCollection<CrawlIssue> issues,
        CancellationToken cancellationToken = default);

    Task UpdateJobAsync(CrawlJob job, CancellationToken cancellationToken = default);

    Task<CrawlJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CrawlUrl>> GetUrlsAsync(
        Guid jobId,
        int limit = 500,
        string? search = null,
        int offset = 0,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CrawlUrl>> GetPendingUrlsAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CrawlIssueDetails>> GetIssuesAsync(
        Guid jobId,
        int limit = 500,
        int offset = 0,
        CancellationToken cancellationToken = default);

    Task<int> GetIssueCountAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CrawlLinkDetails>> GetLinksAsync(
        Guid jobId,
        int limit = 500,
        int offset = 0,
        CancellationToken cancellationToken = default);

    Task SaveSnapshotAsync(CrawlSnapshot snapshot, CancellationToken cancellationToken = default);

    Task<CrawlSnapshotComparison?> GetSnapshotComparisonAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CrawlSchedule>> GetSchedulesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CrawlSchedule>> GetDueSchedulesAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task SaveScheduleAsync(CrawlSchedule schedule, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CrawlJobSummary>> GetRecentJobsAsync(
        int limit = 50,
        CancellationToken cancellationToken = default);
}
