using System.Net;
using System.Text.RegularExpressions;
using ContentManager.Crawler.Models;

namespace ContentManager.Crawler.Services;

public sealed partial class HtmlPageParser
{
    private static readonly Regex NonContentBlocks = new(
        @"<!--.*?-->|<(script|style|iframe)\b[^>]*>.*?</\1\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Tags = new(
        @"<(?<tag>[a-z][a-z0-9:-]*)\b(?<attributes>[^>]*)>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Attribute = new(
        """(?<name>[^\s=/>]+)\s*=\s*(?:"(?<double>[^"]*)"|'(?<single>[^']*)'|(?<unquoted>[^\s>]+))""",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Title = new(
        @"<title\b[^>]*>(?<text>.*?)</title\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Heading = new(
        @"<h1\b[^>]*>(?<text>.*?)</h1\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex InnerTags = new(
        @"<[^>]+>",
        RegexOptions.Compiled);

    public CrawlPageData Parse(string html, Uri pageUri, Uri rootUri, int statusCode, string? contentType, int redirectCount)
    {
        var sanitizedHtml = NonContentBlocks.Replace(html, string.Empty);
        var title = Title.Match(sanitizedHtml);
        var headingMatches = Heading.Matches(sanitizedHtml);
        var headings = headingMatches
            .Select(match => CleanText(match.Groups["text"].Value))
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .ToArray();

        string? description = null;
        string? canonical = null;
        var links = new List<CrawlDiscoveredLink>();
        foreach (Match tagMatch in Tags.Matches(sanitizedHtml))
        {
            var tagName = tagMatch.Groups["tag"].Value;
            var attributes = ReadAttributes(tagMatch.Groups["attributes"].Value);
            if (tagName.Equals("meta", StringComparison.OrdinalIgnoreCase)
                && attributes.TryGetValue("name", out var metaName)
                && metaName.Equals("description", StringComparison.OrdinalIgnoreCase)
                && attributes.TryGetValue("content", out var metaContent))
            {
                description ??= CleanText(metaContent);
            }

            if (!attributes.TryGetValue("href", out var href))
            {
                continue;
            }

            var isAnchor = tagName.Equals("a", StringComparison.OrdinalIgnoreCase);
            if (tagName.Equals("link", StringComparison.OrdinalIgnoreCase))
            {
                if (!attributes.TryGetValue("rel", out var relation))
                {
                    continue;
                }

                var relations = relation.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (relations.Any(value => value.Equals("canonical", StringComparison.OrdinalIgnoreCase)))
                {
                    if (CrawlUrlNormalizer.TryNormalize(pageUri, href, out var canonicalUri)
                        && IsSameOrigin(rootUri, canonicalUri))
                    {
                        canonical = canonicalUri.AbsoluteUri;
                    }
                }

                if (!relations.Any(value =>
                        value.Equals("alternate", StringComparison.OrdinalIgnoreCase)
                        || value.Equals("prev", StringComparison.OrdinalIgnoreCase)
                        || value.Equals("next", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
            }
            else if (!isAnchor)
            {
                continue;
            }

            if (CrawlUrlNormalizer.TryNormalize(pageUri, href, out var targetUri)
                && IsSameOrigin(rootUri, targetUri))
            {
                links.Add(new CrawlDiscoveredLink(
                    targetUri.AbsoluteUri,
                    isAnchor ? GetAnchorText(tagMatch.Index, sanitizedHtml) : string.Empty));
            }
        }

        return new CrawlPageData(
            statusCode,
            contentType,
            title.Success ? CleanText(title.Groups["text"].Value) : null,
            description,
            canonical,
            headings,
            links.DistinctBy(link => link.Url, StringComparer.Ordinal).ToArray(),
            redirectCount);
    }

    private static Dictionary<string, string> ReadAttributes(string source)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Attribute.Matches(source))
        {
            var value = match.Groups["double"].Success
                ? match.Groups["double"].Value
                : match.Groups["single"].Success
                    ? match.Groups["single"].Value
                    : match.Groups["unquoted"].Value;
            result.TryAdd(match.Groups["name"].Value, WebUtility.HtmlDecode(value));
        }

        return result;
    }

    private static string CleanText(string value) =>
        WebUtility.HtmlDecode(InnerTags.Replace(value, string.Empty))
            .Replace('\u00A0', ' ')
            .Trim();

    private static string GetAnchorText(int tagStart, string html)
    {
        var endOfStartTag = html.IndexOf('>', tagStart);
        if (endOfStartTag < 0)
        {
            return string.Empty;
        }

        var endTag = html.IndexOf("</a", endOfStartTag, StringComparison.OrdinalIgnoreCase);
        if (endTag < 0)
        {
            return string.Empty;
        }

        return CleanText(html[(endOfStartTag + 1)..endTag]);
    }

    private static bool IsSameOrigin(Uri rootUri, Uri candidate) =>
        string.Equals(rootUri.Scheme, candidate.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(rootUri.IdnHost, candidate.IdnHost, StringComparison.OrdinalIgnoreCase)
        && rootUri.Port == candidate.Port;
}
