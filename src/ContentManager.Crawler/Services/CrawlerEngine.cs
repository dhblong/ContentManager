using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using ContentManager.Crawler.Abstractions;
using ContentManager.Crawler.Models;

namespace ContentManager.Crawler.Services;

public sealed class CrawlerEngine(
    HttpClient httpClient,
    ICrawlRepository repository,
    PublicWebAddressPolicy addressPolicy,
    HtmlPageParser htmlParser) : ICrawlerEngine
{
    private const int MaximumRedirects = 5;
    private readonly SemaphoreSlim _runGate = new(1, 1);

    public event EventHandler<CrawlProgressEventArgs>? ProgressChanged;

    public bool IsRunning => _runGate.CurrentCount == 0;

    public async Task<CrawlJob> StartAsync(
        Uri rootUri,
        CrawlOptions options,
        CancellationToken cancellationToken = default)
    {
        ValidateOptions(options);
        if (!CrawlUrlNormalizer.IsHttpUri(rootUri))
        {
            throw new InvalidOperationException("Vui lòng nhập URL website bắt đầu hợp lệ bằng HTTP hoặc HTTPS.");
        }

        if (IsSitemap(rootUri.AbsoluteUri))
        {
            throw new InvalidOperationException("Sitemap XML không được crawler xử lý.");
        }

        if (!await _runGate.WaitAsync(0, cancellationToken))
        {
            throw new InvalidOperationException("Đang có một tác vụ crawler khác chạy.");
        }

        CrawlJob? job = null;
        try
        {
            await addressPolicy.EnsurePublicAsync(rootUri, cancellationToken);
            await repository.InitializeAsync(cancellationToken);
            if (!CrawlUrlNormalizer.TryNormalize(rootUri, rootUri.AbsoluteUri, out var normalizedRoot))
            {
                throw new InvalidOperationException("Vui lòng nhập URL website bắt đầu hợp lệ.");
            }

            job = new CrawlJob(
                Guid.NewGuid(),
                options.WebsiteId,
                normalizedRoot.IdnHost,
                normalizedRoot.AbsoluteUri,
                CrawlJobStatus.Running,
                DateTime.UtcNow,
                null,
                1,
                0);
            await repository.CreateJobAsync(job, cancellationToken);

            var rootEntry = new CrawlQueueEntry(normalizedRoot.AbsoluteUri, null, 0);
            return await RunCrawlAsync(
                job,
                normalizedRoot,
                options,
                [rootEntry],
                [],
                cancellationToken);
        }
        finally
        {
            _runGate.Release();
        }
    }

    public async Task<CrawlJob> ResumeAsync(
        Guid jobId,
        CrawlOptions options,
        CancellationToken cancellationToken = default)
    {
        ValidateOptions(options);
        if (!await _runGate.WaitAsync(0, cancellationToken))
        {
            throw new InvalidOperationException("Đang có một tác vụ crawler khác chạy.");
        }

        try
        {
            var job = await repository.GetJobAsync(jobId, cancellationToken)
                ?? throw new InvalidOperationException("Không tìm thấy tác vụ crawler cần tiếp tục.");
            if (job.Status == CrawlJobStatus.Completed)
            {
                throw new InvalidOperationException("Tác vụ đã hoàn tất, không thể tiếp tục.");
            }

            var rootUri = new Uri(job.RootUrl, UriKind.Absolute);
            await addressPolicy.EnsurePublicAsync(rootUri, cancellationToken);
            var storedUrls = await repository.GetUrlsAsync(jobId, 100_000, cancellationToken: cancellationToken);
            if (storedUrls.Count > options.MaximumUrls)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(options),
                    "Giới hạn URL mới nhỏ hơn số URL đã lưu của tác vụ.");
            }

            var pending = storedUrls
                .Where(url => !url.IsVisited)
                .OrderBy(url => url.Depth)
                .ThenBy(url => url.Url, StringComparer.Ordinal)
                .Select(url => new CrawlQueueEntry(url.Url, url.ParentUrlId, url.Depth))
                .ToArray();
            if (pending.Length == 0
                && (storedUrls.Count == 0 || job.Status == CrawlJobStatus.Failed && job.ErrorCount > 0))
            {
                pending = [new CrawlQueueEntry(job.RootUrl, null, 0)];
            }

            var resumedJob = job with
            {
                Status = CrawlJobStatus.Running,
                CompletedAtUtc = null
            };
            await repository.UpdateJobAsync(resumedJob, cancellationToken);
            return await RunCrawlAsync(
                resumedJob,
                rootUri,
                options with { WebsiteId = job.WebsiteId },
                pending,
                storedUrls,
                cancellationToken);
        }
        finally
        {
            _runGate.Release();
        }
    }

    private async Task<CrawlJob> RunCrawlAsync(
        CrawlJob job,
        Uri rootUri,
        CrawlOptions options,
        IReadOnlyCollection<CrawlQueueEntry> initialFrontier,
        IReadOnlyCollection<CrawlUrl> existingUrls,
        CancellationToken cancellationToken)
    {
        var visitedUrls = existingUrls
            .Where(url => url.IsVisited)
            .Select(url => url.Url)
            .ToHashSet(StringComparer.Ordinal);
        var crawledPages = existingUrls.Where(url => url.IsVisited).ToList();
        var totalDiscovered = existingUrls.Count == 0 ? 1 : existingUrls.Count;
        var frontier = initialFrontier.ToList();
        var errorCount = job.ErrorCount;
        var pageCount = crawledPages.Count;

        try
        {
            if (existingUrls.Count == 0)
            {
                var rootEntry = frontier.Single();
                var rootUrl = CreateUrl(job.Id, rootEntry, false);
                await repository.SaveBatchAsync(
                    [rootUrl],
                    [],
                    [],
                    cancellationToken);
                OnProgress(new CrawlProgress(
                    job.Id,
                    totalDiscovered,
                    pageCount,
                    frontier.Count,
                    errorCount,
                    rootUrl.Url)
                {
                    PersistedUrls = [rootUrl]
                });
            }

            while (frontier.Count > 0 && pageCount < options.MaximumUrls)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var layerResults = new ConcurrentBag<CrawlPageResult>();
                await Parallel.ForEachAsync(
                    frontier,
                    new ParallelOptions
                    {
                        CancellationToken = cancellationToken,
                        MaxDegreeOfParallelism = options.ConcurrentRequests
                    },
                    async (entry, token) =>
                    {
                        var result = await CrawlPageAsync(
                            job.Id,
                            entry,
                            rootUri,
                            options,
                            token);
                        layerResults.Add(result);
                    });

                var results = layerResults.ToArray();
                visitedUrls.UnionWith(frontier.Select(entry => entry.Url));
                pageCount += results.Length;
                errorCount += results.Count(result =>
                    result.Page.StatusCode is >= 400
                    || result.Issues.Any(issue => issue.IssueType is "FetchError" or "RedirectLoop"));
                crawledPages.AddRange(results.Select(result => result.Page));

                var currentIds = results.Select(result => result.Page.Id).ToHashSet();
                var candidateLinks = results
                    .SelectMany(result => result.Links)
                    .DistinctBy(link => (link.SourceUrlId, link.TargetUrlId))
                    .ToArray();
                var discoveredUrls = results
                    .SelectMany(result => result.DiscoveredUrls)
                    .GroupBy(url => url.Id)
                    .Select(group => group.First())
                    .Where(url => !visitedUrls.Contains(url.Url))
                    .Where(url => url.Depth <= options.MaximumDepth)
                    .OrderBy(url => url.Depth)
                    .ThenBy(url => url.Url, StringComparer.Ordinal)
                    .Take(Math.Max(0, options.MaximumUrls - totalDiscovered))
                    .ToArray();
                totalDiscovered += discoveredUrls.Length;
                var knownIds = visitedUrls
                    .Select(url => CreateScopedId(job.Id, url))
                    .Concat(discoveredUrls.Select(url => url.Id))
                    .ToHashSet();
                var linksToSave = candidateLinks
                    .Where(link => knownIds.Contains(link.SourceUrlId)
                        && knownIds.Contains(link.TargetUrlId))
                    .ToArray();
                var pagesToSave = results.Select(result => result.Page).ToArray();
                var pageIssues = results.SelectMany(result => result.Issues).ToList();
                var newUrls = discoveredUrls
                    .Where(url => !currentIds.Contains(url.Id))
                    .ToArray();
                var persistedUrls = pagesToSave.Concat(newUrls).ToArray();
                if (pagesToSave.Length > 0 || newUrls.Length > 0 || linksToSave.Length > 0 || pageIssues.Count > 0)
                {
                    await repository.SaveBatchAsync(
                        persistedUrls,
                        linksToSave,
                        pageIssues,
                        cancellationToken);
                }

                job = job with { TotalUrls = totalDiscovered, ErrorCount = errorCount };
                await repository.UpdateJobAsync(job, cancellationToken);
                frontier = discoveredUrls
                    .Select(url => new CrawlQueueEntry(url.Url, url.ParentUrlId, url.Depth))
                    .ToList();
                OnProgress(new CrawlProgress(
                    job.Id,
                    totalDiscovered,
                    pageCount,
                    frontier.Count,
                    errorCount,
                    results.LastOrDefault()?.Page.Url ?? rootUri.AbsoluteUri)
                {
                    PersistedUrls = persistedUrls
                });
            }

            var duplicateIssues = DetectDuplicateMetadata(job.Id, crawledPages);
            if (duplicateIssues.Count > 0)
            {
                await repository.SaveBatchAsync([], [], duplicateIssues, cancellationToken);
            }

            var rootPage = crawledPages.LastOrDefault(page => page.Depth == 0);
            var finalStatus = rootPage is null
                || rootPage.StatusCode is null or >= 400
                ? CrawlJobStatus.Failed
                : CrawlJobStatus.Completed;
            job = job with
            {
                Status = finalStatus,
                CompletedAtUtc = DateTime.UtcNow,
                TotalUrls = totalDiscovered,
                ErrorCount = errorCount
            };
            await repository.UpdateJobAsync(job, cancellationToken);
            if (job.Status == CrawlJobStatus.Completed)
            {
                var issueCount = await repository.GetIssueCountAsync(job.Id, cancellationToken);
                var siteKey = rootUri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
                await repository.SaveSnapshotAsync(
                    new CrawlSnapshot(
                        Guid.NewGuid(),
                        job.WebsiteId,
                        siteKey,
                        job.Id,
                        DateTime.UtcNow,
                        totalDiscovered,
                        issueCount),
                    cancellationToken);
            }

            OnProgress(new CrawlProgress(job.Id, job.TotalUrls, pageCount, 0, errorCount, rootUri.AbsoluteUri));
            return job;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            job = job with
            {
                Status = CrawlJobStatus.Cancelled,
                CompletedAtUtc = DateTime.UtcNow,
                TotalUrls = totalDiscovered,
                ErrorCount = errorCount
            };
            await repository.UpdateJobAsync(job, CancellationToken.None);
            throw;
        }
        catch
        {
            job = job with
            {
                Status = CrawlJobStatus.Failed,
                CompletedAtUtc = DateTime.UtcNow,
                TotalUrls = totalDiscovered,
                ErrorCount = errorCount
            };
            await repository.UpdateJobAsync(job, CancellationToken.None);
            throw;
        }
    }

    public Task<IReadOnlyList<CrawlJobSummary>> GetRecentJobsAsync(CancellationToken cancellationToken = default) =>
        repository.GetRecentJobsAsync(cancellationToken: cancellationToken);

    private async Task<CrawlPageResult> CrawlPageAsync(
        Guid jobId,
        CrawlQueueEntry entry,
        Uri rootUri,
        CrawlOptions options,
        CancellationToken cancellationToken)
    {
        var pageId = CreateScopedId(jobId, entry.Url);
        var initialUrl = new Uri(entry.Url, UriKind.Absolute);
        try
        {
            var data = await FetchPageAsync(initialUrl, rootUri, options, cancellationToken);
            var now = DateTime.UtcNow;
            var page = new CrawlUrl(
                pageId,
                jobId,
                entry.ParentUrlId,
                initialUrl.AbsoluteUri,
                initialUrl.AbsolutePath,
                entry.Depth,
                data.StatusCode,
                data.ContentType,
                data.Title,
                data.MetaDescription,
                data.CanonicalUrl,
                data.Headings.FirstOrDefault(),
                true,
                now,
                now);
            var children = data.Links
                .Where(link => !IsSitemap(link.Url))
                .Select(link => new CrawlUrl(
                    CreateScopedId(jobId, link.Url),
                    jobId,
                    pageId,
                    link.Url,
                    new Uri(link.Url).AbsolutePath,
                    entry.Depth + 1,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    false,
                    now,
                    null))
                .ToArray();
            var childIds = children.Select(url => url.Id).ToHashSet();
            var links = data.Links
                .Where(link => !IsSitemap(link.Url))
                .Select(link => new CrawlLink(
                    CreateScopedId(pageId, link.Url),
                    jobId,
                    pageId,
                    CreateScopedId(jobId, link.Url),
                    Truncate(link.AnchorText, 500),
                    now))
                .Where(link => childIds.Contains(link.TargetUrlId))
                .ToArray();
            var issues = DetectPageIssues(jobId, page, data);
            return new CrawlPageResult(
                page,
                children,
                links,
                issues,
                children.Select(url => url.Url).ToArray());
        }
        catch (Exception exception) when (
            exception is HttpRequestException or IOException or InvalidOperationException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            var now = DateTime.UtcNow;
            var page = new CrawlUrl(
                pageId,
                jobId,
                entry.ParentUrlId,
                initialUrl.AbsoluteUri,
                initialUrl.AbsolutePath,
                entry.Depth,
                null,
                null,
                null,
                null,
                null,
                null,
                true,
                now,
                now);
            var issueType = exception.Message.StartsWith(
                "Phát hiện vòng lặp chuyển hướng",
                StringComparison.Ordinal)
                ? "RedirectLoop"
                : "FetchError";
            return new CrawlPageResult(
                page,
                [],
                [],
                [
                    CreateIssue(
                        jobId,
                        pageId,
                        issueType,
                        issueType == "RedirectLoop"
                            ? CrawlIssueSeverity.Critical
                            : CrawlIssueSeverity.Warning,
                        Truncate(exception.Message, 1000))
                ],
                []);
        }
    }

    private async Task<CrawlPageData> FetchPageAsync(
        Uri initialUri,
        Uri rootUri,
        CrawlOptions options,
        CancellationToken cancellationToken)
    {
        var currentUri = initialUri;
        var redirectTargets = new HashSet<string>(StringComparer.Ordinal);
        for (var redirectCount = 0; redirectCount <= MaximumRedirects; redirectCount++)
        {
            if (!redirectTargets.Add(currentUri.AbsoluteUri))
            {
                throw new InvalidOperationException("Phát hiện vòng lặp chuyển hướng của trang.");
            }

            await addressPolicy.EnsurePublicAsync(currentUri, cancellationToken);
            if (!IsSameOrigin(rootUri, currentUri))
            {
                throw new InvalidOperationException("Crawler chỉ truy cập liên kết cùng nguồn gốc với URL gốc.");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.EffectiveRequestTimeout);
            using var request = new HttpRequestMessage(HttpMethod.Get, currentUri);
            request.Headers.UserAgent.ParseAdd("ContentManagerCrawler/1.0 (+site audit)");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);

            if (IsRedirect(response.StatusCode))
            {
                if (redirectCount == MaximumRedirects
                    || response.Headers.Location is null
                    || !Uri.TryCreate(currentUri, response.Headers.Location, out currentUri))
                {
                    throw new InvalidOperationException("Chuỗi chuyển hướng quá dài hoặc không hợp lệ.");
                }

                if (!CrawlUrlNormalizer.IsHttpUri(currentUri) || !IsSameOrigin(rootUri, currentUri))
                {
                    throw new InvalidOperationException("Từ chối chuyển hướng ra ngoài website đang crawl.");
                }

                continue;
            }

            var contentType = response.Content.Headers.ContentType?.MediaType;
            if (contentType is null
                || !(contentType.Equals("text/html", StringComparison.OrdinalIgnoreCase)
                    || contentType.Equals("application/xhtml+xml", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("URL không trả về nội dung HTML.");
            }

            var html = await ReadLimitedAsync(
                response.Content,
                options.MaximumResponseBytes,
                timeout.Token);
            var encoding = response.Content.Headers.ContentType?.CharSet;
            return htmlParser.Parse(
                DecodeHtml(html, encoding),
                currentUri,
                rootUri,
                (int)response.StatusCode,
                contentType,
                redirectCount);
        }

        throw new InvalidOperationException("Không thể theo dõi chuyển hướng của trang.");
    }

    private static async Task<byte[]> ReadLimitedAsync(
        HttpContent content,
        int maximumBytes,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is > 0 and var contentLength
            && contentLength > maximumBytes)
        {
            throw new InvalidOperationException($"Trang vượt quá giới hạn {maximumBytes / 1024} KB.");
        }

        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream(Math.Min(maximumBytes, 64 * 1024));
        var chunk = new byte[16 * 1024];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > maximumBytes)
            {
                throw new InvalidOperationException($"Trang vượt quá giới hạn {maximumBytes / 1024} KB.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
    }

    private static string DecodeHtml(byte[] bytes, string? charset)
    {
        if (!string.IsNullOrWhiteSpace(charset))
        {
            try
            {
                return Encoding.GetEncoding(charset.Trim('"')).GetString(bytes);
            }
            catch (ArgumentException)
            {
            }
        }

        return Encoding.UTF8.GetString(bytes);
    }

    private static List<CrawlIssue> DetectPageIssues(
        Guid jobId,
        CrawlUrl page,
        CrawlPageData data)
    {
        var issues = new List<CrawlIssue>();
        if (page.StatusCode is >= 400 and < 500)
        {
            var issueType = page.StatusCode == 404 ? "404" : "4xx";
            issues.Add(CreateIssue(jobId, page.Id, issueType, CrawlIssueSeverity.Warning,
                $"Trang trả về HTTP {page.StatusCode}."));
        }
        else if (page.StatusCode >= 500)
        {
            var issueType = page.StatusCode == 500 ? "500" : "5xx";
            issues.Add(CreateIssue(jobId, page.Id, issueType, CrawlIssueSeverity.Critical,
                $"Trang trả về HTTP {page.StatusCode}."));
        }

        if (string.IsNullOrWhiteSpace(data.Title))
        {
            issues.Add(CreateIssue(jobId, page.Id, "MissingTitle", CrawlIssueSeverity.Warning,
                "Trang chưa có thẻ title."));
        }

        if (string.IsNullOrWhiteSpace(data.MetaDescription))
        {
            issues.Add(CreateIssue(jobId, page.Id, "MissingDescription", CrawlIssueSeverity.Warning,
                "Trang chưa có meta description."));
        }

        if (string.IsNullOrWhiteSpace(data.CanonicalUrl))
        {
            issues.Add(CreateIssue(jobId, page.Id, "MissingCanonical", CrawlIssueSeverity.Info,
                "Trang chưa khai báo canonical URL nội bộ."));
        }

        if (data.Headings.Count > 1)
        {
            issues.Add(CreateIssue(jobId, page.Id, "MultipleH1", CrawlIssueSeverity.Warning,
                $"Trang có {data.Headings.Count} thẻ H1."));
        }

        if (data.RedirectCount > 1)
        {
            issues.Add(CreateIssue(jobId, page.Id, "RedirectChain", CrawlIssueSeverity.Warning,
                $"Trang có chuỗi chuyển hướng gồm {data.RedirectCount} bước."));
        }

        return issues;
    }

    private static List<CrawlIssue> DetectDuplicateMetadata(Guid jobId, IReadOnlyList<CrawlUrl> pages)
    {
        var issues = new List<CrawlIssue>();
        var uniquePages = pages
            .GroupBy(page => page.Id)
            .Select(group => group.Last())
            .ToArray();
        AddDuplicateIssues(uniquePages, page => page.Title, "DuplicateTitle", "title", issues, jobId);
        AddDuplicateIssues(
            uniquePages,
            page => page.MetaDescription,
            "DuplicateDescription",
            "meta description",
            issues,
            jobId);
        return issues;
    }

    private static void AddDuplicateIssues(
        IReadOnlyList<CrawlUrl> pages,
        Func<CrawlUrl, string?> selector,
        string issueType,
        string label,
        List<CrawlIssue> issues,
        Guid jobId)
    {
        foreach (var group in pages
            .Where(page => !string.IsNullOrWhiteSpace(selector(page)))
            .GroupBy(page => selector(page)!.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1))
        {
            foreach (var page in group)
            {
                issues.Add(CreateIssue(
                    jobId,
                    page.Id,
                    issueType,
                    CrawlIssueSeverity.Warning,
                    $"Nội dung {label} bị trùng trên {group.Count()} trang."));
            }
        }
    }

    private static CrawlUrl CreateUrl(Guid jobId, CrawlQueueEntry entry, bool visited)
    {
        var uri = new Uri(entry.Url, UriKind.Absolute);
        var now = DateTime.UtcNow;
        return new CrawlUrl(
            CreateScopedId(jobId, entry.Url),
            jobId,
            entry.ParentUrlId,
            entry.Url,
            uri.AbsolutePath,
            entry.Depth,
            null,
            null,
            null,
            null,
            null,
            null,
            visited,
            now,
            visited ? now : null);
    }

    private static CrawlIssue CreateIssue(
        Guid jobId,
        Guid urlId,
        string issueType,
        CrawlIssueSeverity severity,
        string message) =>
        new(
            CreateScopedId(jobId, $"{urlId:D}:{issueType}:{message}"),
            jobId,
            urlId,
            issueType,
            severity,
            message,
            DateTime.UtcNow);

    private static Guid CreateScopedId(Guid scope, string value) =>
        CreateId(scope, Encoding.UTF8.GetBytes(value));

    private static Guid CreateId(Guid scope, byte[] value)
    {
        var scopeBytes = scope.ToByteArray();
        var input = new byte[scopeBytes.Length + value.Length];
        scopeBytes.CopyTo(input, 0);
        value.CopyTo(input, scopeBytes.Length);
        return new Guid(SHA256.HashData(input)[..16]);
    }

    private static bool IsSameOrigin(Uri rootUri, Uri candidate) =>
        rootUri.Scheme.Equals(candidate.Scheme, StringComparison.OrdinalIgnoreCase)
        && rootUri.IdnHost.Equals(candidate.IdnHost, StringComparison.OrdinalIgnoreCase)
        && rootUri.Port == candidate.Port;

    private static bool IsRedirect(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Redirect
            or HttpStatusCode.RedirectMethod
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;

    private static bool IsSitemap(string url) =>
        Path.GetFileName(new Uri(url).AbsolutePath)
            .Equals("sitemap.xml", StringComparison.OrdinalIgnoreCase);

    private static string Truncate(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];

    private static void ValidateOptions(CrawlOptions options)
    {
        if (options.MaximumDepth is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Độ sâu crawl phải từ 0 đến 100.");
        }

        if (options.MaximumUrls is < 1 or > 100_000)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Số URL tối đa phải từ 1 đến 100.000.");
        }

        if (options.ConcurrentRequests is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Số yêu cầu đồng thời phải từ 1 đến 5.");
        }

        if (options.EffectiveRequestTimeout <= TimeSpan.Zero
            || options.EffectiveRequestTimeout > TimeSpan.FromSeconds(30))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Thời gian chờ yêu cầu tối đa là 30 giây.");
        }

        if (options.MaximumResponseBytes is < 1_024 or > 20 * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Dung lượng HTML tối đa phải từ 1 KB đến 20 MB.");
        }
    }

    private void OnProgress(CrawlProgress progress) =>
        ProgressChanged?.Invoke(this, new CrawlProgressEventArgs(progress));
}
