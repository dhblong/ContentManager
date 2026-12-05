using ContentManager.Crawler.Services;

namespace ContentManager.UnitTests.Crawler;

public sealed class HtmlPageParserTests
{
    [Fact]
    public void Parse_ExtractsMetadataAndInternalLinksWithoutTreatingLinkTagsAsAnchors()
    {
        const string html = """
            <html>
              <head>
                <title>  Article title </title>
                <meta name="description" content="Article summary">
                <link rel="canonical" href="/article">
                <link rel="next" href="/next">
              </head>
              <body>
                <h1>Heading</h1>
                <a href="/article">Read <strong>this</strong></a>
                <a href="https://outside.example/page">External</a>
              </body>
            </html>
            """;

        var pageUri = new Uri("https://example.com");
        var result = new HtmlPageParser().Parse(html, pageUri, pageUri, 200, "text/html", 0);

        Assert.Equal("Article title", result.Title);
        Assert.Equal("Article summary", result.MetaDescription);
        Assert.Equal("https://example.com/article", result.CanonicalUrl);
        Assert.Equal(["Heading"], result.Headings);
        Assert.Collection(
            result.Links,
            link =>
            {
                Assert.Equal("https://example.com/next", link.Url);
                Assert.Empty(link.AnchorText);
            },
            link =>
            {
                Assert.Equal("https://example.com/article", link.Url);
                Assert.Equal("Read this", link.AnchorText);
            });
    }
}
