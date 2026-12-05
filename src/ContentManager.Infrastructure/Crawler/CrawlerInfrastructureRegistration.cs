using System.Net;
using ContentManager.Crawler.Abstractions;
using ContentManager.Crawler.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ContentManager.Infrastructure.Crawler;

public static class CrawlerInfrastructureRegistration
{
    public static IServiceCollection AddCrawlerInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<PublicWebAddressPolicy>();
        services.AddSingleton<HtmlPageParser>();
        services.AddSingleton<ICrawlRepository, D1CrawlerRepository>();
        services.AddHttpClient("ContentManager.Crawler", client =>
            client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip
                    | DecompressionMethods.Deflate
                    | DecompressionMethods.Brotli
            });
        services.AddSingleton<ICrawlerEngine>(serviceProvider =>
            new CrawlerEngine(
                serviceProvider
                    .GetRequiredService<IHttpClientFactory>()
                    .CreateClient("ContentManager.Crawler"),
                serviceProvider.GetRequiredService<ICrawlRepository>(),
                serviceProvider.GetRequiredService<PublicWebAddressPolicy>(),
                serviceProvider.GetRequiredService<HtmlPageParser>()));
        services.AddHostedService<CrawlSchedulerHostedService>();
        return services;
    }
}
