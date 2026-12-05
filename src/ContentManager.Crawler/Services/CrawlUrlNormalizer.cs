using System.Globalization;
using System.Net;

namespace ContentManager.Crawler.Services;

public static class CrawlUrlNormalizer
{
    private static readonly HashSet<string> TrackingParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid",
        "gclid",
        "msclkid",
        "_ga"
    };

    public static bool TryNormalize(Uri baseUri, string? value, out Uri normalized)
    {
        normalized = baseUri;
        if (string.IsNullOrWhiteSpace(value)
            || !Uri.TryCreate(baseUri, WebUtility.HtmlDecode(value.Trim()), out var candidate)
            || !IsHttpUri(candidate))
        {
            return false;
        }

        var builder = new UriBuilder(candidate)
        {
            Fragment = string.Empty,
            Host = candidate.IdnHost.ToLowerInvariant(),
            Scheme = candidate.Scheme.ToLowerInvariant()
        };
        if (builder.Path.Length > 1)
        {
            builder.Path = builder.Path.TrimEnd('/');
        }

        builder.Query = string.Join(
            "&",
            candidate.Query.TrimStart('?')
                .Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Where(parameter =>
                {
                    var separatorIndex = parameter.IndexOf('=');
                    var key = separatorIndex < 0 ? parameter : parameter[..separatorIndex];
                    var decodedKey = Uri.UnescapeDataString(key.Replace("+", " ", StringComparison.Ordinal));
                    return !decodedKey.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)
                        && !TrackingParameters.Contains(decodedKey);
                }));
        normalized = builder.Uri;
        return true;
    }

    public static bool IsHttpUri(Uri uri) =>
        (uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            || uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        && string.IsNullOrEmpty(uri.UserInfo)
        && !string.IsNullOrWhiteSpace(uri.Host);
}
