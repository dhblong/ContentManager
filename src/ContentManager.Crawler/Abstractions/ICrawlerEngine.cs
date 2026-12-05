using ContentManager.Crawler.Models;

namespace ContentManager.Crawler.Abstractions;

public interface ICrawlerEngine
{
    event EventHandler<CrawlProgressEventArgs>? ProgressChanged;

    bool IsRunning { get; }

    Task<CrawlJob> StartAsync(
        Uri rootUri,
        CrawlOptions options,
        CancellationToken cancellationToken = default);

    Task<CrawlJob> ResumeAsync(
        Guid jobId,
        CrawlOptions options,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CrawlJobSummary>> GetRecentJobsAsync(
        CancellationToken cancellationToken = default);
}
