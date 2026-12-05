using System.Net.Http;
using ContentManager.Application.Settings;
using ContentManager.Crawler.Abstractions;
using ContentManager.Crawler.Models;
using ContentManager.Crawler.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContentManager.Infrastructure.Crawler;

public sealed class CrawlSchedulerHostedService(
    ICrawlRepository repository,
    ICrawlerEngine crawler,
    IConfigurationCenter configurationCenter,
    ILogger<CrawlSchedulerHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ErrorRetryDelay = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(StartupDelay, stoppingToken);
        var firstSuccessfulPoll = true;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = DateTime.UtcNow;
                var dueSchedules = await repository.GetDueSchedulesAsync(now, stoppingToken);
                if (firstSuccessfulPoll)
                {
                    foreach (var schedule in dueSchedules)
                    {
                        await AdvanceScheduleAsync(schedule, DateTime.UtcNow, stoppingToken);
                    }

                    firstSuccessfulPoll = false;
                }
                else
                {
                    foreach (var schedule in dueSchedules)
                    {
                        await RunScheduledCrawlAsync(schedule, stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (
                exception is SettingsStoreException
                    or InvalidOperationException
                    or HttpRequestException
                    or IOException)
            {
                logger.LogWarning(exception, "Không thể kiểm tra lịch crawler; sẽ thử lại sau {Delay}.", ErrorRetryDelay);
                await Task.Delay(ErrorRetryDelay, stoppingToken);
                continue;
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task RunScheduledCrawlAsync(
        CrawlSchedule schedule,
        CancellationToken cancellationToken)
    {
        if (crawler.IsRunning)
        {
            var deferred = schedule with { NextRunAtUtc = DateTime.UtcNow.AddMinutes(5) };
            await repository.SaveScheduleAsync(deferred, cancellationToken);
            logger.LogInformation(
                "Lùi lịch crawler website {WebsiteId} vì một tác vụ khác đang chạy.",
                schedule.WebsiteId);
            return;
        }

        var website = configurationCenter.Websites.FirstOrDefault(item => item.Id == schedule.WebsiteId);
        if (website is null
            || !Uri.TryCreate(website.BaseUrl, UriKind.Absolute, out var rootUri)
            || !CrawlUrlNormalizer.IsHttpUri(rootUri))
        {
            await repository.SaveScheduleAsync(
                schedule with { Enabled = false, NextRunAtUtc = null },
                cancellationToken);
            logger.LogWarning(
                "Đã tắt lịch crawler cho website {WebsiteId} vì website không còn cấu hình URL hợp lệ.",
                schedule.WebsiteId);
            return;
        }

        try
        {
            var job = await crawler.StartAsync(
                rootUri,
                new CrawlOptions(WebsiteId: website.Id),
                cancellationToken);
            logger.LogInformation(
                "Lịch crawler website {WebsiteName} hoàn tất với trạng thái {Status}.",
                website.Name,
                job.Status);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is SettingsStoreException
                or InvalidOperationException
                or ArgumentException
                or HttpRequestException
                or IOException)
        {
            logger.LogError(
                exception,
                "Lịch crawler website {WebsiteName} thất bại.",
                website.Name);
        }
        finally
        {
            await AdvanceScheduleAsync(schedule, DateTime.UtcNow, cancellationToken);
        }
    }

    private async Task AdvanceScheduleAsync(
        CrawlSchedule schedule,
        DateTime fromUtc,
        CancellationToken cancellationToken)
    {
        await repository.SaveScheduleAsync(
            schedule with
            {
                NextRunAtUtc = fromUtc.AddHours(schedule.IntervalHours)
            },
            cancellationToken);
    }
}
