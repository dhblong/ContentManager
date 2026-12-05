namespace ContentManager.Crawler.Models;

public enum CrawlJobStatus
{
    Pending,
    Running,
    Paused,
    Completed,
    Failed,
    Cancelled
}

public enum CrawlIssueSeverity
{
    Info,
    Warning,
    Critical
}

public sealed record CrawlJob(
    Guid Id,
    Guid? WebsiteId,
    string Name,
    string RootUrl,
    CrawlJobStatus Status,
    DateTime StartedAtUtc,
    DateTime? CompletedAtUtc,
    int TotalUrls,
    int ErrorCount);

public sealed record CrawlUrl(
    Guid Id,
    Guid JobId,
    Guid? ParentUrlId,
    string Url,
    string Path,
    int Depth,
    int? StatusCode,
    string? ContentType,
    string? Title,
    string? MetaDescription,
    string? CanonicalUrl,
    string? H1,
    bool IsVisited,
    DateTime DiscoveredAtUtc,
    DateTime? LastCrawledAtUtc);

public sealed record CrawlLink(
    Guid Id,
    Guid JobId,
    Guid SourceUrlId,
    Guid TargetUrlId,
    string AnchorText,
    DateTime CreatedAtUtc);

public sealed record CrawlLinkDetails(
    Guid Id,
    Guid JobId,
    string SourceUrl,
    string TargetUrl,
    string AnchorText,
    DateTime CreatedAtUtc);

public sealed record CrawlIssue(
    Guid Id,
    Guid JobId,
    Guid UrlId,
    string IssueType,
    CrawlIssueSeverity Severity,
    string Message,
    DateTime CreatedAtUtc)
{
    public string SeverityLabel => Severity switch
    {
        CrawlIssueSeverity.Info => "Thông tin",
        CrawlIssueSeverity.Warning => "Cảnh báo",
        CrawlIssueSeverity.Critical => "Nghiêm trọng",
        _ => "Không xác định"
    };
}

public sealed record CrawlIssueDetails(
    Guid Id,
    Guid JobId,
    string Url,
    string IssueType,
    CrawlIssueSeverity Severity,
    string SeverityLabel,
    string Message,
    DateTime CreatedAtUtc);

public sealed record CrawlOptions(
    int MaximumDepth = 10,
    int MaximumUrls = 100_000,
    int ConcurrentRequests = 5,
    TimeSpan? RequestTimeout = null,
    int MaximumResponseBytes = 5 * 1024 * 1024,
    Guid? WebsiteId = null)
{
    public TimeSpan EffectiveRequestTimeout => RequestTimeout ?? TimeSpan.FromSeconds(30);
}

public sealed record CrawlProgress(
    Guid JobId,
    int TotalUrls,
    int VisitedUrls,
    int PendingUrls,
    int ErrorCount,
    string CurrentUrl)
{
    public IReadOnlyList<CrawlUrl> PersistedUrls { get; init; } = [];
}

public sealed record CrawlPageData(
    int StatusCode,
    string? ContentType,
    string? Title,
    string? MetaDescription,
    string? CanonicalUrl,
    IReadOnlyList<string> Headings,
    IReadOnlyList<CrawlDiscoveredLink> Links,
    int RedirectCount);

public sealed record CrawlDiscoveredLink(string Url, string AnchorText);

public sealed record CrawlQueueEntry(string Url, Guid? ParentUrlId, int Depth);

public sealed record CrawlPageResult(
    CrawlUrl Page,
    IReadOnlyList<CrawlUrl> DiscoveredUrls,
    IReadOnlyList<CrawlLink> Links,
    IReadOnlyList<CrawlIssue> Issues,
    IReadOnlyList<string> QueueUrls);

public sealed record CrawlJobSummary(
    CrawlJob Job,
    int VisitedUrls,
    int PendingUrls,
    int IssueCount)
{
    public string StatusLabel => Job.Status switch
    {
        CrawlJobStatus.Pending => "Chờ chạy",
        CrawlJobStatus.Running => "Đang chạy",
        CrawlJobStatus.Paused => "Tạm dừng",
        CrawlJobStatus.Completed => "Hoàn tất",
        CrawlJobStatus.Failed => "Thất bại",
        CrawlJobStatus.Cancelled => "Đã dừng",
        _ => "Không xác định"
    };
}

public sealed record CrawlSchedule(
    Guid WebsiteId,
    int IntervalHours,
    bool Enabled,
    DateTime? NextRunAtUtc);

public sealed record CrawlSnapshot(
    Guid Id,
    Guid? WebsiteId,
    string SiteKey,
    Guid JobId,
    DateTime CreatedAtUtc,
    int TotalUrls,
    int IssueCount);

public sealed record CrawlSnapshotComparison(
    Guid CurrentJobId,
    Guid? PreviousJobId,
    int CurrentUrlCount,
    int PreviousUrlCount,
    int CurrentIssueCount,
    int PreviousIssueCount,
    int AddedUrlCount,
    int RemovedUrlCount,
    int ChangedMetadataCount);

public sealed class CrawlProgressEventArgs(CrawlProgress progress) : EventArgs
{
    public CrawlProgress Progress { get; } = progress;
}
