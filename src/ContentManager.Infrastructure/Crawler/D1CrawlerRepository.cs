using System.Globalization;
using System.Text.Json;
using ContentManager.Application.Settings;
using ContentManager.Crawler.Abstractions;
using ContentManager.Crawler.Models;
using ContentManager.Infrastructure.Settings;

namespace ContentManager.Infrastructure.Crawler;

public sealed class D1CrawlerRepository(ICloudflareD1Client client) : ICrawlRepository
{
    private const int BatchSize = 100;
    private static readonly string[] CreateSchema =
    [
        """
        CREATE TABLE IF NOT EXISTS crawl_jobs (
            id TEXT NOT NULL PRIMARY KEY,
            website_id TEXT NULL,
            name TEXT NOT NULL,
            root_url TEXT NOT NULL,
            status TEXT NOT NULL,
            started_at_utc TEXT NOT NULL,
            completed_at_utc TEXT NULL,
            total_urls INTEGER NOT NULL DEFAULT 0,
            error_count INTEGER NOT NULL DEFAULT 0
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS crawl_urls (
            id TEXT NOT NULL PRIMARY KEY,
            job_id TEXT NOT NULL,
            parent_url_id TEXT NULL,
            url TEXT NOT NULL,
            path TEXT NOT NULL,
            depth INTEGER NOT NULL,
            status_code INTEGER NULL,
            content_type TEXT NULL,
            title TEXT NULL,
            meta_description TEXT NULL,
            canonical_url TEXT NULL,
            h1 TEXT NULL,
            is_visited INTEGER NOT NULL DEFAULT 0,
            discovered_at_utc TEXT NOT NULL,
            last_crawled_at_utc TEXT NULL,
            UNIQUE(job_id, url)
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS crawl_links (
            id TEXT NOT NULL PRIMARY KEY,
            job_id TEXT NOT NULL,
            source_url_id TEXT NOT NULL,
            target_url_id TEXT NOT NULL,
            anchor_text TEXT NOT NULL,
            created_at_utc TEXT NOT NULL,
            UNIQUE(job_id, source_url_id, target_url_id)
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS crawl_issues (
            id TEXT NOT NULL PRIMARY KEY,
            job_id TEXT NOT NULL,
            url_id TEXT NOT NULL,
            issue_type TEXT NOT NULL,
            severity TEXT NOT NULL,
            message TEXT NOT NULL,
            created_at_utc TEXT NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS crawl_snapshots (
            id TEXT NOT NULL PRIMARY KEY,
            website_id TEXT NULL,
            site_key TEXT NOT NULL,
            job_id TEXT NOT NULL UNIQUE,
            created_at_utc TEXT NOT NULL,
            total_urls INTEGER NOT NULL,
            issue_count INTEGER NOT NULL
        )
        """,
        """
        CREATE TABLE IF NOT EXISTS crawl_schedules (
            website_id TEXT NOT NULL PRIMARY KEY,
            interval_hours INTEGER NOT NULL,
            enabled INTEGER NOT NULL,
            next_run_at_utc TEXT NULL,
            updated_at_utc TEXT NOT NULL
        )
        """,
        "CREATE INDEX IF NOT EXISTS idx_crawl_urls_job ON crawl_urls(job_id)",
        "CREATE INDEX IF NOT EXISTS idx_crawl_urls_url ON crawl_urls(url)",
        "CREATE INDEX IF NOT EXISTS idx_crawl_urls_status ON crawl_urls(status_code)",
        "CREATE INDEX IF NOT EXISTS idx_crawl_urls_parent ON crawl_urls(parent_url_id)",
        "CREATE INDEX IF NOT EXISTS idx_crawl_links_source ON crawl_links(source_url_id)",
        "CREATE INDEX IF NOT EXISTS idx_crawl_links_target ON crawl_links(target_url_id)",
        "CREATE INDEX IF NOT EXISTS idx_crawl_issues_url ON crawl_issues(url_id)",
        "CREATE INDEX IF NOT EXISTS idx_crawl_issues_type ON crawl_issues(issue_type)",
        "CREATE INDEX IF NOT EXISTS idx_crawl_snapshots_site ON crawl_snapshots(site_key, created_at_utc)"
    ];

    private const string CreateJobSql = """
        INSERT INTO crawl_jobs (
            id, website_id, name, root_url, status, started_at_utc, completed_at_utc, total_urls, error_count
        )
        VALUES (?, NULLIF(?, ''), ?, ?, ?, ?, NULL, ?, ?)
        """;

    private const string UpdateJobSql = """
        UPDATE crawl_jobs
        SET status = ?,
            completed_at_utc = ?,
            total_urls = ?,
            error_count = ?
        WHERE id = ?
        """;

    private const string UpsertUrlSql = """
        INSERT INTO crawl_urls (
            id, job_id, parent_url_id, url, path, depth, status_code, content_type, title,
            meta_description, canonical_url, h1, is_visited, discovered_at_utc, last_crawled_at_utc
        )
        VALUES (?, ?, NULLIF(?, ''), ?, ?, ?, NULLIF(?, ''), NULLIF(?, ''), NULLIF(?, ''), NULLIF(?, ''),
            NULLIF(?, ''), NULLIF(?, ''), ?, ?, ?)
        ON CONFLICT(job_id, url) DO UPDATE SET
            parent_url_id = COALESCE(crawl_urls.parent_url_id, excluded.parent_url_id),
            path = excluded.path,
            depth = MIN(crawl_urls.depth, excluded.depth),
            status_code = CASE WHEN excluded.is_visited = 1 THEN excluded.status_code
                               ELSE COALESCE(excluded.status_code, crawl_urls.status_code) END,
            content_type = CASE WHEN excluded.is_visited = 1 THEN excluded.content_type
                                ELSE COALESCE(excluded.content_type, crawl_urls.content_type) END,
            title = CASE WHEN excluded.is_visited = 1 THEN excluded.title
                         ELSE COALESCE(excluded.title, crawl_urls.title) END,
            meta_description = CASE WHEN excluded.is_visited = 1 THEN excluded.meta_description
                                    ELSE COALESCE(excluded.meta_description, crawl_urls.meta_description) END,
            canonical_url = CASE WHEN excluded.is_visited = 1 THEN excluded.canonical_url
                                 ELSE COALESCE(excluded.canonical_url, crawl_urls.canonical_url) END,
            h1 = CASE WHEN excluded.is_visited = 1 THEN excluded.h1
                      ELSE COALESCE(excluded.h1, crawl_urls.h1) END,
            is_visited = MAX(crawl_urls.is_visited, excluded.is_visited),
            last_crawled_at_utc = CASE WHEN excluded.is_visited = 1
                                       THEN excluded.last_crawled_at_utc
                                       ELSE crawl_urls.last_crawled_at_utc END
        """;

    private const string UpsertLinkSql = """
        INSERT INTO crawl_links (id, job_id, source_url_id, target_url_id, anchor_text, created_at_utc)
        VALUES (?, ?, ?, ?, ?, ?)
        ON CONFLICT(job_id, source_url_id, target_url_id) DO UPDATE SET
            anchor_text = excluded.anchor_text
        """;

    private const string InsertIssueSql = """
        INSERT OR IGNORE INTO crawl_issues (
            id, job_id, url_id, issue_type, severity, message, created_at_utc
        )
        VALUES (?, ?, ?, ?, ?, ?, ?)
        """;

    private const string RecentJobsSql = """
        SELECT j.id AS Id,
               j.website_id AS WebsiteId,
               j.name AS Name,
               j.root_url AS RootUrl,
               j.status AS Status,
               j.started_at_utc AS StartedAtUtc,
               j.completed_at_utc AS CompletedAtUtc,
               j.total_urls AS TotalUrls,
               j.error_count AS ErrorCount,
               (SELECT COUNT(*) FROM crawl_urls u
                WHERE u.job_id = j.id AND u.is_visited = 1) AS VisitedUrls,
               MAX(j.total_urls - (SELECT COUNT(*) FROM crawl_urls u
                   WHERE u.job_id = j.id AND u.is_visited = 1), 0) AS PendingUrls,
               (SELECT COUNT(*) FROM crawl_issues i WHERE i.job_id = j.id) AS IssueCount
        FROM crawl_jobs j
        ORDER BY j.started_at_utc DESC
        LIMIT ?
        """;

    private const string JobByIdSql = """
        SELECT id AS Id, website_id AS WebsiteId, name AS Name, root_url AS RootUrl,
               status AS Status, started_at_utc AS StartedAtUtc, completed_at_utc AS CompletedAtUtc,
               total_urls AS TotalUrls, error_count AS ErrorCount
        FROM crawl_jobs
        WHERE id = ?
        LIMIT 1
        """;

    private const string UrlsSql = """
        SELECT id AS Id, job_id AS JobId, parent_url_id AS ParentUrlId, url AS Url, path AS Path,
               depth AS Depth, status_code AS StatusCode, content_type AS ContentType, title AS Title,
               meta_description AS MetaDescription, canonical_url AS CanonicalUrl, h1 AS H1,
               is_visited AS IsVisited, discovered_at_utc AS DiscoveredAtUtc,
               last_crawled_at_utc AS LastCrawledAtUtc
        FROM crawl_urls
        WHERE job_id = ?
        ORDER BY depth, url
        LIMIT ?
        OFFSET ?
        """;

    private const string SearchUrlsSql = """
        SELECT id AS Id, job_id AS JobId, parent_url_id AS ParentUrlId, url AS Url, path AS Path,
               depth AS Depth, status_code AS StatusCode, content_type AS ContentType, title AS Title,
               meta_description AS MetaDescription, canonical_url AS CanonicalUrl, h1 AS H1,
               is_visited AS IsVisited, discovered_at_utc AS DiscoveredAtUtc,
               last_crawled_at_utc AS LastCrawledAtUtc
        FROM crawl_urls
        WHERE job_id = ? AND (url LIKE '%' || ? || '%' OR title LIKE '%' || ? || '%')
        ORDER BY depth, url
        LIMIT ?
        OFFSET ?
        """;

    private const string PendingUrlsSql = """
        SELECT id AS Id, job_id AS JobId, parent_url_id AS ParentUrlId, url AS Url, path AS Path,
               depth AS Depth, status_code AS StatusCode, content_type AS ContentType, title AS Title,
               meta_description AS MetaDescription, canonical_url AS CanonicalUrl, h1 AS H1,
               is_visited AS IsVisited, discovered_at_utc AS DiscoveredAtUtc,
               last_crawled_at_utc AS LastCrawledAtUtc
        FROM crawl_urls
        WHERE job_id = ? AND is_visited = 0
        ORDER BY depth, url
        """;

    private const string IssuesSql = """
        SELECT issues.id AS Id, issues.job_id AS JobId, urls.url AS Url,
               issues.issue_type AS IssueType, issues.severity AS Severity,
               issues.message AS Message, issues.created_at_utc AS CreatedAtUtc
        FROM crawl_issues issues
        JOIN crawl_urls urls ON urls.id = issues.url_id AND urls.job_id = issues.job_id
        WHERE issues.job_id = ?
        ORDER BY CASE severity WHEN 'Critical' THEN 0 WHEN 'Warning' THEN 1 ELSE 2 END,
                 created_at_utc DESC
        LIMIT ?
        OFFSET ?
        """;

    private const string LinksSql = """
        SELECT links.id AS Id, links.job_id AS JobId,
               source.url AS SourceUrl, target.url AS TargetUrl,
               links.anchor_text AS AnchorText, links.created_at_utc AS CreatedAtUtc
        FROM crawl_links links
        JOIN crawl_urls source ON source.id = links.source_url_id AND source.job_id = links.job_id
        JOIN crawl_urls target ON target.id = links.target_url_id AND target.job_id = links.job_id
        WHERE links.job_id = ?
        ORDER BY source.url, target.url
        LIMIT ?
        OFFSET ?
        """;

    private const string IssueCountSql = "SELECT COUNT(*) AS IssueCount FROM crawl_issues WHERE job_id = ?";

    private const string SnapshotComparisonSql = """
        SELECT current_snapshot.job_id AS CurrentJobId,
               current_snapshot.total_urls AS CurrentUrlCount,
               current_snapshot.issue_count AS CurrentIssueCount,
               previous_snapshot.job_id AS PreviousJobId,
               COALESCE(previous_snapshot.total_urls, 0) AS PreviousUrlCount,
               COALESCE(previous_snapshot.issue_count, 0) AS PreviousIssueCount
        FROM crawl_snapshots current_snapshot
        LEFT JOIN crawl_snapshots previous_snapshot ON previous_snapshot.id = (
            SELECT prior.id
            FROM crawl_snapshots prior
            WHERE prior.site_key = current_snapshot.site_key
              AND prior.created_at_utc < current_snapshot.created_at_utc
            ORDER BY prior.created_at_utc DESC
            LIMIT 1
        )
        WHERE current_snapshot.job_id = ?
        LIMIT 1
        """;

    private const string SnapshotUrlChangesSql = """
        SELECT
            (SELECT COUNT(*) FROM crawl_urls current
             LEFT JOIN crawl_urls previous
               ON previous.job_id = ? AND previous.url = current.url
             WHERE current.job_id = ? AND previous.id IS NULL) AS AddedUrlCount,
            (SELECT COUNT(*) FROM crawl_urls previous
             LEFT JOIN crawl_urls current
               ON current.job_id = ? AND current.url = previous.url
             WHERE previous.job_id = ? AND current.id IS NULL) AS RemovedUrlCount,
            (SELECT COUNT(*) FROM crawl_urls current
             JOIN crawl_urls previous
               ON previous.job_id = ? AND previous.url = current.url
             WHERE current.job_id = ?
               AND (current.status_code IS NOT previous.status_code
                    OR current.title IS NOT previous.title
                    OR current.meta_description IS NOT previous.meta_description
                    OR current.canonical_url IS NOT previous.canonical_url
                    OR current.h1 IS NOT previous.h1)) AS ChangedMetadataCount
        """;

    private const string SchedulesSql = """
        SELECT website_id AS WebsiteId, interval_hours AS IntervalHours,
               enabled AS Enabled, next_run_at_utc AS NextRunAtUtc
        FROM crawl_schedules
        ORDER BY website_id
        """;

    private const string DueSchedulesSql = """
        SELECT website_id AS WebsiteId, interval_hours AS IntervalHours,
               enabled AS Enabled, next_run_at_utc AS NextRunAtUtc
        FROM crawl_schedules
        WHERE enabled = 1 AND next_run_at_utc <= ?
        ORDER BY next_run_at_utc
        """;

    private const string SaveScheduleSql = """
        INSERT INTO crawl_schedules (
            website_id, interval_hours, enabled, next_run_at_utc, updated_at_utc
        )
        VALUES (?, ?, ?, ?, ?)
        ON CONFLICT(website_id) DO UPDATE SET
            interval_hours = excluded.interval_hours,
            enabled = excluded.enabled,
            next_run_at_utc = excluded.next_run_at_utc,
            updated_at_utc = excluded.updated_at_utc
        """;

    private const string SaveSnapshotSql = """
        INSERT OR IGNORE INTO crawl_snapshots (
            id, website_id, site_key, job_id, created_at_utc, total_urls, issue_count
        )
        VALUES (?, NULLIF(?, ''), ?, ?, ?, ?, ?)
        """;

    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private bool _initialized;

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        await _schemaGate.WaitAsync(cancellationToken);
        try
        {
            if (!_initialized)
            {
                using var response = await client.BatchAsync(
                    CreateSchema.Select(sql => new D1Statement(sql, Array.Empty<string>())).ToArray(),
                    cancellationToken);
                ValidateBatchResponse(response, CreateSchema.Length);

                _initialized = true;
            }
        }
        finally
        {
            _schemaGate.Release();
        }
    }

    public async Task CreateJobAsync(CrawlJob job, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        await ExecuteBatchAsync(
            [new D1Statement(CreateJobSql, CreateJobParameters(job))],
            cancellationToken);
    }

    public async Task SaveBatchAsync(
        IReadOnlyCollection<CrawlUrl> urls,
        IReadOnlyCollection<CrawlLink> links,
        IReadOnlyCollection<CrawlIssue> issues,
        CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        foreach (var batch in urls.Chunk(BatchSize))
        {
            await ExecuteBatchAsync(
                batch.Select(url => new D1Statement(UpsertUrlSql, CreateUrlParameters(url))).ToArray(),
                cancellationToken);
        }

        foreach (var batch in links.Chunk(BatchSize))
        {
            await ExecuteBatchAsync(
                batch.Select(link => new D1Statement(UpsertLinkSql, CreateLinkParameters(link))).ToArray(),
                cancellationToken);
        }

        foreach (var batch in issues.Chunk(BatchSize))
        {
            await ExecuteBatchAsync(
                batch.Select(issue => new D1Statement(InsertIssueSql, CreateIssueParameters(issue))).ToArray(),
                cancellationToken);
        }
    }

    public async Task UpdateJobAsync(CrawlJob job, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        await ExecuteBatchAsync(
            [
                new D1Statement(
                    UpdateJobSql,
                    [
                        job.Status.ToString(),
                        FormatNullableDate(job.CompletedAtUtc),
                        job.TotalUrls.ToString(CultureInfo.InvariantCulture),
                        job.ErrorCount.ToString(CultureInfo.InvariantCulture),
                        job.Id.ToString("D")
                    ])
            ],
            cancellationToken);
    }

    public async Task<CrawlJob?> GetJobAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        using var response = await client.QueryAsync(
            JobByIdSql,
            [jobId.ToString("D")],
            cancellationToken);
        var rows = ReadRows(response);
        return rows.GetArrayLength() == 0 ? null : ReadJob(rows[0]);
    }

    public async Task<IReadOnlyList<CrawlUrl>> GetUrlsAsync(
        Guid jobId,
        int limit = 500,
        string? search = null,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit, 100_000);
        ValidateOffset(offset);
        await InitializeAsync(cancellationToken);
        var parameters = string.IsNullOrWhiteSpace(search)
            ? new[]
            {
                jobId.ToString("D"),
                limit.ToString(CultureInfo.InvariantCulture),
                offset.ToString(CultureInfo.InvariantCulture)
            }
            : new[]
            {
                jobId.ToString("D"),
                search.Trim(),
                search.Trim(),
                limit.ToString(CultureInfo.InvariantCulture),
                offset.ToString(CultureInfo.InvariantCulture)
            };
        using var response = await client.QueryAsync(
            string.IsNullOrWhiteSpace(search) ? UrlsSql : SearchUrlsSql,
            parameters,
            cancellationToken);
        return ReadRows(response).EnumerateArray().Select(ReadUrl).ToArray();
    }

    public async Task<IReadOnlyList<CrawlUrl>> GetPendingUrlsAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        using var response = await client.QueryAsync(
            PendingUrlsSql,
            [jobId.ToString("D")],
            cancellationToken);
        return ReadRows(response).EnumerateArray().Select(ReadUrl).ToArray();
    }

    public async Task<IReadOnlyList<CrawlIssueDetails>> GetIssuesAsync(
        Guid jobId,
        int limit = 500,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit, 5_000);
        ValidateOffset(offset);
        await InitializeAsync(cancellationToken);
        using var response = await client.QueryAsync(
            IssuesSql,
            [
                jobId.ToString("D"),
                limit.ToString(CultureInfo.InvariantCulture),
                offset.ToString(CultureInfo.InvariantCulture)
            ],
            cancellationToken);
        var issues = new List<CrawlIssueDetails>();
        foreach (var row in ReadRows(response).EnumerateArray())
        {
            if (!Enum.TryParse<CrawlIssueSeverity>(ReadRequiredString(row, "Severity"), out var severity)
                || !Enum.IsDefined(severity))
            {
                throw new SettingsStoreException("Cloudflare D1 trả về mức độ crawler không hợp lệ.");
            }

            var severityLabel = severity switch
            {
                CrawlIssueSeverity.Info => "Thông tin",
                CrawlIssueSeverity.Warning => "Cảnh báo",
                CrawlIssueSeverity.Critical => "Nghiêm trọng",
                _ => "Không xác định"
            };
            issues.Add(new CrawlIssueDetails(
                ReadGuid(row, "Id"),
                ReadGuid(row, "JobId"),
                ReadRequiredString(row, "Url"),
                ReadRequiredString(row, "IssueType"),
                severity,
                severityLabel,
                ReadRequiredString(row, "Message"),
                ReadDate(row, "CreatedAtUtc")));
        }

        return issues;
    }

    public async Task<IReadOnlyList<CrawlLinkDetails>> GetLinksAsync(
        Guid jobId,
        int limit = 500,
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit, 5_000);
        ValidateOffset(offset);
        await InitializeAsync(cancellationToken);
        using var response = await client.QueryAsync(
            LinksSql,
            [
                jobId.ToString("D"),
                limit.ToString(CultureInfo.InvariantCulture),
                offset.ToString(CultureInfo.InvariantCulture)
            ],
            cancellationToken);
        return ReadRows(response)
            .EnumerateArray()
            .Select(row => new CrawlLinkDetails(
                ReadGuid(row, "Id"),
                ReadGuid(row, "JobId"),
                ReadRequiredString(row, "SourceUrl"),
                ReadRequiredString(row, "TargetUrl"),
                ReadRequiredString(row, "AnchorText"),
                ReadDate(row, "CreatedAtUtc")))
            .ToArray();
    }

    public async Task<int> GetIssueCountAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        using var response = await client.QueryAsync(
            IssueCountSql,
            [jobId.ToString("D")],
            cancellationToken);
        var rows = ReadRows(response);
        return rows.GetArrayLength() == 0 ? 0 : ReadInt32(rows[0], "IssueCount");
    }

    public async Task SaveSnapshotAsync(CrawlSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        await ExecuteBatchAsync(
            [
                new D1Statement(
                    SaveSnapshotSql,
                    [
                        snapshot.Id.ToString("D"),
                        snapshot.WebsiteId?.ToString("D") ?? string.Empty,
                        snapshot.SiteKey,
                        snapshot.JobId.ToString("D"),
                        FormatDate(snapshot.CreatedAtUtc),
                        snapshot.TotalUrls.ToString(CultureInfo.InvariantCulture),
                        snapshot.IssueCount.ToString(CultureInfo.InvariantCulture)
                    ])
            ],
            cancellationToken);
    }

    public async Task<CrawlSnapshotComparison?> GetSnapshotComparisonAsync(
        Guid jobId,
        CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        using var snapshotResponse = await client.QueryAsync(
            SnapshotComparisonSql,
            [jobId.ToString("D")],
            cancellationToken);
        var snapshots = ReadRows(snapshotResponse);
        if (snapshots.GetArrayLength() == 0)
        {
            return null;
        }

        var snapshot = snapshots[0];
        var currentJobId = ReadGuid(snapshot, "CurrentJobId");
        var previousJobIdText = ReadString(snapshot, "PreviousJobId");
        if (previousJobIdText is null)
        {
            return new CrawlSnapshotComparison(
                currentJobId,
                null,
                ReadInt32(snapshot, "CurrentUrlCount"),
                0,
                ReadInt32(snapshot, "CurrentIssueCount"),
                0,
                0,
                0,
                0);
        }

        if (!Guid.TryParse(previousJobIdText, out var previousJobId))
        {
            throw new SettingsStoreException("Cloudflare D1 trả về snapshot crawler không hợp lệ.");
        }

        using var changesResponse = await client.QueryAsync(
            SnapshotUrlChangesSql,
            [
                previousJobId.ToString("D"),
                currentJobId.ToString("D"),
                currentJobId.ToString("D"),
                previousJobId.ToString("D"),
                previousJobId.ToString("D"),
                currentJobId.ToString("D")
            ],
            cancellationToken);
        var changes = ReadRows(changesResponse);
        if (changes.GetArrayLength() == 0)
        {
            throw new SettingsStoreException("Cloudflare D1 không trả về kết quả so sánh snapshot.");
        }

        var changeCounts = changes[0];
        return new CrawlSnapshotComparison(
            currentJobId,
            previousJobId,
            ReadInt32(snapshot, "CurrentUrlCount"),
            ReadInt32(snapshot, "PreviousUrlCount"),
            ReadInt32(snapshot, "CurrentIssueCount"),
            ReadInt32(snapshot, "PreviousIssueCount"),
            ReadInt32(changeCounts, "AddedUrlCount"),
            ReadInt32(changeCounts, "RemovedUrlCount"),
            ReadInt32(changeCounts, "ChangedMetadataCount"));
    }

    public async Task<IReadOnlyList<CrawlSchedule>> GetSchedulesAsync(
        CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        using var response = await client.QueryAsync(SchedulesSql, [], cancellationToken);
        return ReadSchedules(ReadRows(response));
    }

    public async Task<IReadOnlyList<CrawlSchedule>> GetDueSchedulesAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        await InitializeAsync(cancellationToken);
        using var response = await client.QueryAsync(
            DueSchedulesSql,
            [FormatDate(utcNow)],
            cancellationToken);
        return ReadSchedules(ReadRows(response));
    }

    public async Task SaveScheduleAsync(
        CrawlSchedule schedule,
        CancellationToken cancellationToken = default)
    {
        if (schedule.WebsiteId == Guid.Empty || schedule.IntervalHours is < 1 or > 720)
        {
            throw new ArgumentOutOfRangeException(nameof(schedule), "Lịch phải có website hợp lệ và chu kỳ từ 1 đến 720 giờ.");
        }

        if (schedule.Enabled && schedule.NextRunAtUtc is null)
        {
            throw new ArgumentException("Lịch đang bật phải có thời điểm chạy tiếp theo.", nameof(schedule));
        }

        await InitializeAsync(cancellationToken);
        await ExecuteBatchAsync(
            [
                new D1Statement(
                    SaveScheduleSql,
                    [
                        schedule.WebsiteId.ToString("D"),
                        schedule.IntervalHours.ToString(CultureInfo.InvariantCulture),
                        schedule.Enabled ? "1" : "0",
                        FormatNullableDate(schedule.NextRunAtUtc),
                        FormatDate(DateTime.UtcNow)
                    ])
            ],
            cancellationToken);
    }

    public async Task<IReadOnlyList<CrawlJobSummary>> GetRecentJobsAsync(
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), "Số tác vụ hiển thị phải từ 1 đến 100.");
        }

        await InitializeAsync(cancellationToken);
        using var response = await client.QueryAsync(
            RecentJobsSql,
            [limit.ToString(CultureInfo.InvariantCulture)],
            cancellationToken);
        var rows = ReadRows(response);
        var jobs = new List<CrawlJobSummary>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            var job = ReadJob(row);
            jobs.Add(new CrawlJobSummary(
                job,
                ReadInt32(row, "VisitedUrls"),
                ReadInt32(row, "PendingUrls"),
                ReadInt32(row, "IssueCount")));
        }

        return jobs;
    }

    private async Task ExecuteBatchAsync(
        IReadOnlyList<D1Statement> statements,
        CancellationToken cancellationToken)
    {
        if (statements.Count == 0)
        {
            return;
        }

        using var response = await client.BatchAsync(statements, cancellationToken);
        ValidateBatchResponse(response, statements.Count);
    }

    private static void ValidateBatchResponse(JsonDocument response, int expectedCount)
    {
        if (!response.RootElement.TryGetProperty("result", out var results)
            || results.ValueKind != JsonValueKind.Array
            || results.GetArrayLength() != expectedCount)
        {
            throw new SettingsStoreException("Cloudflare D1 chưa xác nhận tất cả thay đổi crawler.");
        }

        var index = 0;
        foreach (var statementResult in results.EnumerateArray())
        {
            index++;
            var failed = statementResult.TryGetProperty("success", out var success)
                && success.ValueKind == JsonValueKind.False;
            var errorMessage = statementResult.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.String
                    ? error.GetString()
                    : null;
            if (failed || !string.IsNullOrWhiteSpace(errorMessage))
            {
                var detail = string.IsNullOrWhiteSpace(errorMessage)
                    ? "Cloudflare D1 không trả về chi tiết lỗi."
                    : errorMessage;
                throw new SettingsStoreException(
                    $"Cloudflare D1 từ chối câu lệnh crawler {index}/{expectedCount}: {detail}");
            }
        }
    }

    private static string[] CreateJobParameters(CrawlJob job) =>
    [
        job.Id.ToString("D"),
        job.WebsiteId?.ToString("D") ?? string.Empty,
        job.Name,
        job.RootUrl,
        job.Status.ToString(),
        FormatDate(job.StartedAtUtc),
        job.TotalUrls.ToString(CultureInfo.InvariantCulture),
        job.ErrorCount.ToString(CultureInfo.InvariantCulture)
    ];

    private static CrawlJob ReadJob(JsonElement row)
    {
        var completedText = ReadString(row, "CompletedAtUtc");
        DateTime? completedAt = completedText is null ? null : ReadDate(row, "CompletedAtUtc");
        var websiteText = ReadString(row, "WebsiteId");
        Guid? websiteId = null;
        if (websiteText is not null)
        {
            if (!Guid.TryParse(websiteText, out var parsedWebsiteId))
            {
                throw new SettingsStoreException("Cloudflare D1 trả về website ID crawler không hợp lệ.");
            }

            websiteId = parsedWebsiteId;
        }

        var statusText = ReadRequiredString(row, "Status");
        if (!Enum.TryParse<CrawlJobStatus>(statusText, out var status) || !Enum.IsDefined(status))
        {
            throw new SettingsStoreException("Cloudflare D1 trả về trạng thái crawler không hợp lệ.");
        }

        return new CrawlJob(
            ReadGuid(row, "Id"),
            websiteId,
            ReadRequiredString(row, "Name"),
            ReadRequiredString(row, "RootUrl"),
            status,
            ReadDate(row, "StartedAtUtc"),
            completedAt,
            ReadInt32(row, "TotalUrls"),
            ReadInt32(row, "ErrorCount"));
    }

    private static CrawlUrl ReadUrl(JsonElement row)
    {
        var parentUrlIdText = ReadString(row, "ParentUrlId");
        Guid? parentUrlId = null;
        if (parentUrlIdText is not null)
        {
            if (!Guid.TryParse(parentUrlIdText, out var parsedParentId))
            {
                throw new SettingsStoreException("Cloudflare D1 trả về liên kết cha của URL không hợp lệ.");
            }

            parentUrlId = parsedParentId;
        }

        var visitedValue = ReadInt32(row, "IsVisited");
        if (visitedValue is not (0 or 1))
        {
            throw new SettingsStoreException("Cloudflare D1 trả về trạng thái URL crawler không hợp lệ.");
        }

        return new CrawlUrl(
            ReadGuid(row, "Id"),
            ReadGuid(row, "JobId"),
            parentUrlId,
            ReadRequiredString(row, "Url"),
            ReadRequiredString(row, "Path"),
            ReadInt32(row, "Depth"),
            ReadNullableInt32(row, "StatusCode"),
            ReadString(row, "ContentType"),
            ReadString(row, "Title"),
            ReadString(row, "MetaDescription"),
            ReadString(row, "CanonicalUrl"),
            ReadString(row, "H1"),
            visitedValue == 1,
            ReadDate(row, "DiscoveredAtUtc"),
            ReadNullableDate(row, "LastCrawledAtUtc"));
    }

    private static IReadOnlyList<CrawlSchedule> ReadSchedules(JsonElement rows)
    {
        var schedules = new List<CrawlSchedule>(rows.GetArrayLength());
        foreach (var row in rows.EnumerateArray())
        {
            var enabledValue = ReadInt32(row, "Enabled");
            if (enabledValue is not (0 or 1))
            {
                throw new SettingsStoreException("Cloudflare D1 trả về trạng thái lịch crawler không hợp lệ.");
            }

            schedules.Add(new CrawlSchedule(
                ReadGuid(row, "WebsiteId"),
                ReadInt32(row, "IntervalHours"),
                enabledValue == 1,
                ReadNullableDate(row, "NextRunAtUtc")));
        }

        return schedules;
    }

    private static Guid ReadGuid(JsonElement row, string propertyName)
    {
        if (!Guid.TryParse(ReadString(row, propertyName), out var value))
        {
            throw new SettingsStoreException(
                $"Cloudflare D1 trả về trường {propertyName} crawler không hợp lệ.");
        }

        return value;
    }

    private static DateTime ReadDate(JsonElement row, string propertyName)
    {
        if (!DateTime.TryParse(
            ReadRequiredString(row, propertyName),
            CultureInfo.InvariantCulture,
            DateTimeStyles.RoundtripKind,
            out var value))
        {
            throw new SettingsStoreException(
                $"Cloudflare D1 trả về thời gian {propertyName} crawler không hợp lệ.");
        }

        return DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    private static DateTime? ReadNullableDate(JsonElement row, string propertyName) =>
        ReadString(row, propertyName) is null ? null : ReadDate(row, propertyName);

    private static int? ReadNullableInt32(JsonElement row, string propertyName)
    {
        if (!row.TryGetProperty(propertyName, out var value)
            || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
            || value.ValueKind == JsonValueKind.String && value.GetString() == string.Empty)
        {
            return null;
        }

        if (!TryReadNonNegativeInt32(value, out var result))
        {
            throw new SettingsStoreException(
                $"Cloudflare D1 trả về trường {propertyName} crawler không hợp lệ.");
        }

        return result;
    }

    private static void ValidateLimit(int limit, int maximum)
    {
        if (limit is < 1 || limit > maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), $"Số bản ghi phải từ 1 đến {maximum}.");
        }
    }

    private static void ValidateOffset(int offset)
    {
        if (offset is < 0 or > 100_000)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), "Vị trí bản ghi phải từ 0 đến 100.000.");
        }
    }

    private static string[] CreateUrlParameters(CrawlUrl url) =>
    [
        url.Id.ToString("D"),
        url.JobId.ToString("D"),
        url.ParentUrlId?.ToString("D") ?? string.Empty,
        url.Url,
        url.Path,
        url.Depth.ToString(CultureInfo.InvariantCulture),
        url.StatusCode?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
        url.ContentType ?? string.Empty,
        url.Title ?? string.Empty,
        url.MetaDescription ?? string.Empty,
        url.CanonicalUrl ?? string.Empty,
        url.H1 ?? string.Empty,
        url.IsVisited ? "1" : "0",
        FormatDate(url.DiscoveredAtUtc),
        FormatNullableDate(url.LastCrawledAtUtc)
    ];

    private static string[] CreateLinkParameters(CrawlLink link) =>
    [
        link.Id.ToString("D"),
        link.JobId.ToString("D"),
        link.SourceUrlId.ToString("D"),
        link.TargetUrlId.ToString("D"),
        link.AnchorText,
        FormatDate(link.CreatedAtUtc)
    ];

    private static string[] CreateIssueParameters(CrawlIssue issue) =>
    [
        issue.Id.ToString("D"),
        issue.JobId.ToString("D"),
        issue.UrlId.ToString("D"),
        issue.IssueType,
        issue.Severity.ToString(),
        issue.Message,
        FormatDate(issue.CreatedAtUtc)
    ];

    private static JsonElement ReadRows(JsonDocument document)
    {
        try
        {
            var results = document.RootElement.GetProperty("result");
            if (results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0)
            {
                throw new SettingsStoreException("Cloudflare D1 không trả về kết quả crawler.");
            }

            return results[0].GetProperty("results");
        }
        catch (KeyNotFoundException exception)
        {
            throw new SettingsStoreException("Cloudflare D1 trả về dữ liệu crawler không hợp lệ.", exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new SettingsStoreException("Cloudflare D1 trả về dữ liệu crawler không hợp lệ.", exception);
        }
    }

    private static string? ReadString(JsonElement row, string propertyName)
    {
        if (!row.TryGetProperty(propertyName, out var value)
            || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return null;
        }

        return value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : value.ToString();
    }

    private static string ReadRequiredString(JsonElement row, string propertyName) =>
        ReadString(row, propertyName)
        ?? throw new SettingsStoreException(
            $"Cloudflare D1 không trả về trường {propertyName} của tác vụ crawler.");

    private static int ReadInt32(JsonElement row, string propertyName)
    {
        if (!row.TryGetProperty(propertyName, out var value)
            || !TryReadNonNegativeInt32(value, out var result))
        {
            throw new SettingsStoreException(
                $"Cloudflare D1 trả về trường {propertyName} của tác vụ crawler không hợp lệ.");
        }

        return result;
    }

    private static bool TryReadNonNegativeInt32(JsonElement value, out int result)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.TryGetInt32(out result) && result >= 0;
            case JsonValueKind.String:
                return int.TryParse(
                    value.GetString(),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out result) && result >= 0;
            default:
                result = default;
                return false;
        }
    }

    private static string FormatDate(DateTime value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static string FormatNullableDate(DateTime? value) =>
        value is null ? string.Empty : FormatDate(value.Value);
}
