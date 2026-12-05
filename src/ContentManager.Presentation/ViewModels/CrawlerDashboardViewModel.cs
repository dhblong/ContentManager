using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentManager.Application.Settings;
using ContentManager.Controllers;
using ContentManager.Crawler.Models;
using ContentManager.Crawler.Services;
using ContentManager.Presentation.Services;

namespace ContentManager.Presentation.ViewModels;

public partial class CrawlerDashboardViewModel(
    CrawlerController crawlerController,
    ISettingsStore settingsStore,
    ToastNotificationService toastNotifications) : ObservableObject
{
    private const int DetailsPageSize = 500;
    private CancellationTokenSource? _crawlCancellation;
    private Guid? _activeJobId;
    private int _urlsOffset;
    private int _issuesOffset;
    private int _linksOffset;
    private int _activeDatabaseFetches;
    private readonly Dictionary<Guid, CrawlSchedule> _schedules = [];

    [ObservableProperty]
    private string rootUrl = settingsStore.Current.Business.Website.BaseUrl;

    [ObservableProperty]
    private string urlSearchText = string.Empty;

    [ObservableProperty]
    private WebsiteSettings? selectedWebsite = settingsStore.Current.Business.Websites
        .FirstOrDefault(website =>
            website.Id != Guid.Empty && !string.IsNullOrWhiteSpace(website.BaseUrl));

    [ObservableProperty]
    private CrawlJobSummary? selectedJob;

    [ObservableProperty]
    private int maximumDepth = 10;

    [ObservableProperty]
    private int maximumUrls = 100_000;

    [ObservableProperty]
    private int concurrentRequests = 5;

    [ObservableProperty]
    private bool isRunning;

    [ObservableProperty]
    private bool isFetchingDatabase;

    [ObservableProperty]
    private int selectedResultsTabIndex;

    [ObservableProperty]
    private int totalUrls;

    [ObservableProperty]
    private int visitedUrls;

    [ObservableProperty]
    private int pendingUrls;

    [ObservableProperty]
    private int errorCount;

    [ObservableProperty]
    private string currentUrl = string.Empty;

    [ObservableProperty]
    private string statusMessage = "Sẵn sàng quét website.";

    [ObservableProperty]
    private bool isScheduleEnabled;

    [ObservableProperty]
    private int scheduleIntervalHours = 24;

    [ObservableProperty]
    private string scheduleStatus = "Lịch tự động đang tắt.";

    [ObservableProperty]
    private CrawlSnapshotComparison? snapshotComparison;

    public ObservableCollection<WebsiteSettings> Websites { get; } =
        new(settingsStore.Current.Business.Websites
            .Where(website => website.Id != Guid.Empty && !string.IsNullOrWhiteSpace(website.BaseUrl)));

    public ObservableCollection<CrawlJobSummary> RecentJobs { get; } = [];

    public ObservableCollection<CrawlUrl> Urls { get; } = [];

    public ObservableCollection<CrawlIssueDetails> Issues { get; } = [];

    public ObservableCollection<CrawlLinkDetails> Links { get; } = [];

    public bool CanResumeSelectedJob =>
        !IsRunning
        && SelectedJob is not null
        && SelectedJob.Job.Status != CrawlJobStatus.Completed;

    public string ProgressText =>
        $"Đã quét {VisitedUrls:N0} / {TotalUrls:N0} URL · Còn {PendingUrls:N0} · Lỗi {ErrorCount:N0}";

    public double ProgressValue => TotalUrls == 0 ? 0 : (double)VisitedUrls / TotalUrls * 100;

    public string SnapshotComparisonText => SnapshotComparison is null
        ? "Chọn một tác vụ hoàn tất để xem so sánh snapshot."
        : SnapshotComparison.PreviousJobId is null
            ? $"Snapshot đầu tiên: {SnapshotComparison.CurrentUrlCount:N0} URL, "
                + $"{SnapshotComparison.CurrentIssueCount:N0} vấn đề."
            : $"Thêm {SnapshotComparison.AddedUrlCount:N0} · Xóa {SnapshotComparison.RemovedUrlCount:N0}"
                + $" · Metadata thay đổi {SnapshotComparison.ChangedMetadataCount:N0} URL"
                + $" · Vấn đề: {SnapshotComparison.PreviousIssueCount:N0} → "
                + $"{SnapshotComparison.CurrentIssueCount:N0}.";

    [RelayCommand]
    private async Task LoadAsync()
    {
        BeginDatabaseFetch();
        try
        {
            RefreshWebsiteProfiles();
            await RefreshRecentJobsAsync();
            var schedules = await crawlerController.GetSchedulesAsync();
            _schedules.Clear();
            foreach (var schedule in schedules)
            {
                _schedules[schedule.WebsiteId] = schedule;
            }

            ApplySelectedWebsiteSettings();
        }
        catch (SettingsStoreException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        finally
        {
            EndDatabaseFetch();
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartCrawl))]
    private Task StartCrawlAsync()
    {
        if (!TryCreateTarget(RootUrl, out var target))
        {
            return Task.CompletedTask;
        }

        return RunTargetsAsync([new CrawlTarget(SelectedWebsite, target.RootUri.AbsoluteUri)]);
    }

    [RelayCommand(CanExecute = nameof(CanStartCrawl))]
    private Task StartAllWebsitesAsync()
    {
        var targets = Websites
            .Where(website => Uri.TryCreate(website.BaseUrl, UriKind.Absolute, out var uri)
                && CrawlUrlNormalizer.IsHttpUri(uri))
            .Select(website => new CrawlTarget(website, website.BaseUrl))
            .ToArray();
        if (targets.Length == 0)
        {
            StatusMessage = "Chưa có website nào được cấu hình URL HTTP hoặc HTTPS hợp lệ.";
            toastNotifications.Show(StatusMessage, true);
            return Task.CompletedTask;
        }

        return RunTargetsAsync(targets);
    }

    [RelayCommand(CanExecute = nameof(CanResumeSelectedJob))]
    private Task ResumeSelectedJobAsync()
    {
        if (SelectedJob is null)
        {
            return Task.CompletedTask;
        }

        return RunTargetsAsync(
            [new CrawlTarget(null, SelectedJob.Job.RootUrl)],
            SelectedJob.Job.Id);
    }

    [RelayCommand]
    private async Task LoadSelectedJobDetailsAsync()
    {
        if (SelectedJob is null)
        {
            return;
        }

        BeginDatabaseFetch();
        try
        {
            var jobId = SelectedJob.Job.Id;
            var urls = await crawlerController.GetUrlsAsync(jobId, DetailsPageSize, UrlSearchText);
            var issues = await crawlerController.GetIssuesAsync(jobId, DetailsPageSize);
            var links = await crawlerController.GetLinksAsync(jobId, DetailsPageSize);
            var comparison = await crawlerController.GetSnapshotComparisonAsync(jobId);
            Replace(Urls, urls);
            Replace(Issues, issues);
            Replace(Links, links);
            _urlsOffset = urls.Count;
            _issuesOffset = issues.Count;
            _linksOffset = links.Count;
            SnapshotComparison = comparison;
            OnPropertyChanged(nameof(SnapshotComparisonText));
        }
        catch (SettingsStoreException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        finally
        {
            EndDatabaseFetch();
        }
    }

    [RelayCommand]
    private async Task LoadMoreUrlsAsync()
    {
        if (SelectedJob is null)
        {
            return;
        }

        BeginDatabaseFetch();
        try
        {
            var page = await crawlerController.GetUrlsAsync(
                SelectedJob.Job.Id,
                DetailsPageSize,
                UrlSearchText,
                _urlsOffset);
            Append(Urls, page);
            _urlsOffset += page.Count;
            if (page.Count == 0)
            {
                StatusMessage = "Đã tải hết danh sách URL phù hợp.";
            }
        }
        catch (SettingsStoreException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        finally
        {
            EndDatabaseFetch();
        }
    }

    [RelayCommand]
    private async Task SearchUrlsAsync()
    {
        if (SelectedJob is null)
        {
            return;
        }

        BeginDatabaseFetch();
        try
        {
            var page = await crawlerController.GetUrlsAsync(
                SelectedJob.Job.Id,
                DetailsPageSize,
                UrlSearchText);
            Replace(Urls, page);
            _urlsOffset = page.Count;
        }
        catch (SettingsStoreException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        finally
        {
            EndDatabaseFetch();
        }
    }

    [RelayCommand]
    private async Task LoadMoreIssuesAsync()
    {
        if (SelectedJob is null)
        {
            return;
        }

        BeginDatabaseFetch();
        try
        {
            var page = await crawlerController.GetIssuesAsync(
                SelectedJob.Job.Id,
                DetailsPageSize,
                _issuesOffset);
            Append(Issues, page);
            _issuesOffset += page.Count;
            if (page.Count == 0)
            {
                StatusMessage = "Đã tải hết danh sách vấn đề SEO.";
            }
        }
        catch (SettingsStoreException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        finally
        {
            EndDatabaseFetch();
        }
    }

    [RelayCommand]
    private async Task LoadMoreLinksAsync()
    {
        if (SelectedJob is null)
        {
            return;
        }

        BeginDatabaseFetch();
        try
        {
            var page = await crawlerController.GetLinksAsync(
                SelectedJob.Job.Id,
                DetailsPageSize,
                _linksOffset);
            Append(Links, page);
            _linksOffset += page.Count;
            if (page.Count == 0)
            {
                StatusMessage = "Đã tải hết danh sách liên kết nội bộ.";
            }
        }
        catch (SettingsStoreException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        finally
        {
            EndDatabaseFetch();
        }
    }

    [RelayCommand]
    private async Task SaveScheduleAsync()
    {
        if (SelectedWebsite is null)
        {
            StatusMessage = "Chọn một website đã cấu hình trước khi lưu lịch.";
            toastNotifications.Show(StatusMessage, true);
            return;
        }

        if (IsScheduleEnabled && (ScheduleIntervalHours is < 1 or > 720))
        {
            StatusMessage = "Chu kỳ lịch phải từ 1 đến 720 giờ.";
            toastNotifications.Show(StatusMessage, true);
            return;
        }

        if (IsScheduleEnabled
            && (!Uri.TryCreate(SelectedWebsite.BaseUrl, UriKind.Absolute, out var scheduleRoot)
                || !CrawlUrlNormalizer.IsHttpUri(scheduleRoot)))
        {
            StatusMessage = "Website cần có URL HTTP hoặc HTTPS hợp lệ để bật lịch.";
            toastNotifications.Show(StatusMessage, true);
            return;
        }

        var intervalHours = IsScheduleEnabled
            ? ScheduleIntervalHours
            : _schedules.TryGetValue(SelectedWebsite.Id, out var savedSchedule)
                ? savedSchedule.IntervalHours
                : 24;
        var schedule = new CrawlSchedule(
            SelectedWebsite.Id,
            intervalHours,
            IsScheduleEnabled,
            IsScheduleEnabled ? DateTime.UtcNow.AddHours(intervalHours) : null);
        try
        {
            await crawlerController.SaveScheduleAsync(schedule);
            _schedules[SelectedWebsite.Id] = schedule;
            ScheduleStatus = schedule.Enabled
                ? $"Lịch đã bật; lần quét tiếp theo sau {schedule.IntervalHours} giờ."
                : "Lịch tự động đang tắt.";
            toastNotifications.Show("Đã lưu lịch crawler.", false);
        }
        catch (SettingsStoreException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        catch (ArgumentException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void CancelCrawl() => _crawlCancellation?.Cancel();

    partial void OnIsRunningChanged(bool value)
    {
        StartCrawlCommand.NotifyCanExecuteChanged();
        StartAllWebsitesCommand.NotifyCanExecuteChanged();
        ResumeSelectedJobCommand.NotifyCanExecuteChanged();
        CancelCrawlCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanResumeSelectedJob));
    }

    partial void OnSelectedWebsiteChanged(WebsiteSettings? value) =>
        ApplySelectedWebsiteSettings();

    partial void OnSelectedJobChanged(CrawlJobSummary? value) =>
        OnPropertyChanged(nameof(CanResumeSelectedJob));

    partial void OnVisitedUrlsChanged(int value)
    {
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(ProgressValue));
    }

    partial void OnTotalUrlsChanged(int value)
    {
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(ProgressValue));
    }

    partial void OnPendingUrlsChanged(int value) => OnPropertyChanged(nameof(ProgressText));

    partial void OnErrorCountChanged(int value) => OnPropertyChanged(nameof(ProgressText));

    partial void OnSnapshotComparisonChanged(CrawlSnapshotComparison? value) =>
        OnPropertyChanged(nameof(SnapshotComparisonText));

    private bool CanStartCrawl() => !IsRunning;

    private void BeginDatabaseFetch()
    {
        _activeDatabaseFetches++;
        IsFetchingDatabase = true;
    }

    private void EndDatabaseFetch()
    {
        _activeDatabaseFetches--;
        IsFetchingDatabase = _activeDatabaseFetches > 0;
    }

    private async Task RunTargetsAsync(
        IReadOnlyList<CrawlTarget> targets,
        Guid? resumeJobId = null)
    {
        if (IsRunning)
        {
            return;
        }

        _crawlCancellation?.Dispose();
        _crawlCancellation = new CancellationTokenSource();
        IsRunning = true;
        TotalUrls = 0;
        VisitedUrls = 0;
        PendingUrls = 0;
        ErrorCount = 0;
        CurrentUrl = string.Empty;
        SelectedResultsTabIndex = 1;
        if (resumeJobId is null)
        {
            Urls.Clear();
            Issues.Clear();
            Links.Clear();
            SnapshotComparison = null;
            _urlsOffset = 0;
            _issuesOffset = 0;
            _linksOffset = 0;
        }

        crawlerController.ProgressChanged += OnProgressChanged;
        var failures = new List<string>();
        try
        {
            foreach (var target in targets)
            {
                _crawlCancellation.Token.ThrowIfCancellationRequested();
                if (!TryCreateTarget(target.RootUrl, out var validatedTarget))
                {
                    continue;
                }

                CurrentUrl = validatedTarget.RootUri.AbsoluteUri;
                StatusMessage = $"Đang quét {target.Website?.Name ?? validatedTarget.RootUri.IdnHost}...";
                var options = new CrawlOptions(
                    MaximumDepth,
                    MaximumUrls,
                    ConcurrentRequests,
                    WebsiteId: target.Website?.Id);
                CrawlJob job;
                try
                {
                    job = resumeJobId is { } id
                        ? await crawlerController.ResumeAsync(id, options, _crawlCancellation.Token)
                        : await crawlerController.StartAsync(
                            validatedTarget.RootUri,
                            options,
                            _crawlCancellation.Token);
                }
                catch (OperationCanceledException) when (_crawlCancellation.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception) when (
                    exception is InvalidOperationException
                        or ArgumentException
                        or HttpRequestException
                        or IOException)
                {
                    var message = $"{target.Website?.Name ?? validatedTarget.RootUri.IdnHost}: {exception.Message}";
                    failures.Add(message);
                    StatusMessage = message;
                    toastNotifications.Show(message, true);
                    if (resumeJobId is not null)
                    {
                        break;
                    }

                    continue;
                }

                _activeJobId = job.Id;
                StatusMessage = job.Status == CrawlJobStatus.Completed
                    ? $"Hoàn tất {job.Name}: {job.TotalUrls:N0} URL, {job.ErrorCount:N0} lỗi."
                    : $"Crawler kết thúc với trạng thái {new CrawlJobSummary(job, 0, 0, 0).StatusLabel}.";
                await RefreshRecentJobsAsync(job.Id);
                await LoadSelectedJobDetailsAsync();
                if (resumeJobId is not null)
                {
                    resumeJobId = null;
                }
            }

            if (failures.Count > 0)
            {
                StatusMessage = $"Một số website không thể quét: {string.Join(" | ", failures)}";
                toastNotifications.Show(StatusMessage, true);
            }
            else
            {
                toastNotifications.Show(StatusMessage, false);
            }
        }
        catch (OperationCanceledException) when (_crawlCancellation?.IsCancellationRequested == true)
        {
            StatusMessage = "Đã dừng crawler theo yêu cầu. Có thể tiếp tục tác vụ từ lịch sử.";
            toastNotifications.Show(StatusMessage, false);
            await RefreshRecentJobsAsync(_activeJobId ?? SelectedJob?.Job.Id);
        }
        catch (SettingsStoreException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        catch (InvalidOperationException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        catch (ArgumentException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        catch (HttpRequestException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        catch (IOException exception)
        {
            StatusMessage = exception.Message;
            toastNotifications.Show(exception.Message, true);
        }
        finally
        {
            crawlerController.ProgressChanged -= OnProgressChanged;
            IsRunning = false;
            _crawlCancellation?.Dispose();
            _crawlCancellation = null;
            _activeJobId = null;
        }
    }

    private async Task RefreshRecentJobsAsync(Guid? selectJobId = null)
    {
        BeginDatabaseFetch();
        try
        {
            var selectedId = selectJobId ?? SelectedJob?.Job.Id;
            var jobs = await crawlerController.GetRecentJobsAsync();
            RecentJobs.Clear();
            foreach (var job in jobs)
            {
                RecentJobs.Add(job);
            }

            SelectedJob = RecentJobs.FirstOrDefault(job => job.Job.Id == selectedId)
                ?? RecentJobs.FirstOrDefault();
        }
        finally
        {
            EndDatabaseFetch();
        }
    }

    private void RefreshWebsiteProfiles()
    {
        var configuredWebsites = settingsStore.Current.Business.Websites
            .Where(website => website.Id != Guid.Empty && !string.IsNullOrWhiteSpace(website.BaseUrl))
            .ToArray();
        Websites.Clear();
        foreach (var website in configuredWebsites)
        {
            Websites.Add(website);
        }

        if (SelectedWebsite is null || Websites.All(website => website.Id != SelectedWebsite.Id))
        {
            SelectedWebsite = Websites.FirstOrDefault();
        }
    }

    private void ApplySelectedWebsiteSettings()
    {
        if (SelectedWebsite is null)
        {
            return;
        }

        RootUrl = SelectedWebsite.BaseUrl;
        if (_schedules.TryGetValue(SelectedWebsite.Id, out var schedule))
        {
            IsScheduleEnabled = schedule.Enabled;
            ScheduleIntervalHours = schedule.IntervalHours;
            ScheduleStatus = schedule.Enabled && schedule.NextRunAtUtc is { } nextRun
                ? $"Lần quét tiếp theo: {nextRun.ToLocalTime():g}"
                : "Lịch tự động đang tắt.";
        }
        else
        {
            IsScheduleEnabled = false;
            ScheduleIntervalHours = 24;
            ScheduleStatus = "Lịch tự động đang tắt.";
        }
    }

    private bool TryCreateTarget(string? value, out ValidatedCrawlTarget target)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var rootUri)
            && CrawlUrlNormalizer.IsHttpUri(rootUri))
        {
            target = new ValidatedCrawlTarget(rootUri);
            return true;
        }

        StatusMessage = "Nhập URL bắt đầu hợp lệ, ví dụ https://example.com.";
        toastNotifications.Show(StatusMessage, true);
        target = default;
        return false;
    }

    private void OnProgressChanged(object? sender, CrawlProgressEventArgs args)
    {
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        if (dispatcher.CheckAccess())
        {
            ApplyProgress(args.Progress);
        }
        else
        {
            dispatcher.BeginInvoke(() => ApplyProgress(args.Progress));
        }
    }

    private void ApplyProgress(CrawlProgress progress)
    {
        if (_activeJobId != progress.JobId)
        {
            Urls.Clear();
            _urlsOffset = 0;
        }

        _activeJobId = progress.JobId;
        TotalUrls = progress.TotalUrls;
        VisitedUrls = progress.VisitedUrls;
        PendingUrls = progress.PendingUrls;
        ErrorCount = progress.ErrorCount;
        CurrentUrl = progress.CurrentUrl;
        StatusMessage = "Đang quét website...";
        AppendOrUpdateUrls(progress.PersistedUrls);
    }

    private void AppendOrUpdateUrls(IReadOnlyList<CrawlUrl> urls)
    {
        foreach (var url in urls)
        {
            if (!string.IsNullOrWhiteSpace(UrlSearchText)
                && !url.Url.Contains(UrlSearchText, StringComparison.OrdinalIgnoreCase)
                && !(url.Title?.Contains(UrlSearchText, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                continue;
            }

            var existingIndex = -1;
            for (var index = 0; index < Urls.Count; index++)
            {
                if (Urls[index].Id == url.Id)
                {
                    existingIndex = index;
                    break;
                }
            }

            if (existingIndex >= 0)
            {
                Urls[existingIndex] = url;
            }
            else if (Urls.Count < DetailsPageSize)
            {
                Urls.Add(url);
            }
        }

        _urlsOffset = Urls.Count;
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    private static void Append<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    private sealed record CrawlTarget(WebsiteSettings? Website, string RootUrl);

    private readonly record struct ValidatedCrawlTarget(Uri RootUri);
}
