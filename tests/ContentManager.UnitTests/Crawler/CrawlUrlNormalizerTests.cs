using ContentManager.Crawler.Services;

namespace ContentManager.UnitTests.Crawler;

public sealed class CrawlUrlNormalizerTests
{
    [Fact]
    public void TryNormalize_RemovesFragmentTrailingSlashAndTrackingParameters()
    {
        var baseUri = new Uri("https://example.com");

        var succeeded = CrawlUrlNormalizer.TryNormalize(
            baseUri,
            "/articles/?page=1&utm_source=newsletter#section",
            out var normalized);

        Assert.True(succeeded);
        Assert.Equal("https://example.com/articles?page=1", normalized.AbsoluteUri);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("mailto:hello@example.com")]
    public void TryNormalize_RejectsNonHttpSchemes(string value)
    {
        var succeeded = CrawlUrlNormalizer.TryNormalize(
            new Uri("https://example.com"),
            value,
            out _);

        Assert.False(succeeded);
    }

    [Fact]
    public async Task PublicWebAddressPolicy_RejectsLoopbackAddresses()
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PublicWebAddressPolicy().EnsurePublicAsync(new Uri("http://127.0.0.1")));

        Assert.Contains("địa chỉ IP công khai", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
