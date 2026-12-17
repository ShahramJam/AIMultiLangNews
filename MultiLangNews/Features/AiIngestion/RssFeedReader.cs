using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.ServiceModel.Syndication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace MultiLangNews.Features.AiIngestion;

public sealed partial class RssFeedReader(
    IHttpClientFactory httpFactory,
    ILogger<RssFeedReader> logger)
{
    private static readonly string[] RoundupPrefixes =
    [
        "nyheter från dagen",
        "morning briefing",
        "evening briefing",
        "daily digest",
        "sammanfattning:"
    ];

    public async Task<List<SyndicationItem>> FetchItemsAsync(string feedUrl, CancellationToken ct)
    {
        var client = httpFactory.CreateClient("RssClient");
        using var response = await client.GetAsync(feedUrl, ct);
        response.EnsureSuccessStatusCode();

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null && mediaType.Contains("html", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Feed URL {Url} returned HTML instead of RSS XML.", feedUrl);
            return [];
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var settings = new XmlReaderSettings
        {
            Async = true,
            DtdProcessing = DtdProcessing.Ignore
        };

        using var xmlReader = XmlReader.Create(stream, settings);
        var feed = SyndicationFeed.Load(xmlReader);
        return feed?.Items.ToList() ?? [];
    }

    public async Task<string?> ResolveImageUrlAsync(SyndicationItem item, string articleUrl, CancellationToken ct)
    {
        var rssImage = ExtractImageFromRssXml(item);
        if (!string.IsNullOrWhiteSpace(rssImage))
            return UpgradeImageResolution(rssImage);

        try
        {
            var client = httpFactory.CreateClient("RssClient");
            using var response = await client.GetAsync(articleUrl, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            var buffer = new char[40960];
            var charsRead = await reader.ReadBlockAsync(buffer, 0, buffer.Length);
            var headHtml = new string(buffer, 0, charsRead);

            var match = OgImagePropertyFirstRegex().Match(headHtml);
            if (!match.Success)
                match = OgImageContentFirstRegex().Match(headHtml);

            if (match.Success)
            {
                var rawUrl = WebUtility.HtmlDecode(match.Groups[1].Value.Trim());
                if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var validUri) &&
                    (validUri.Scheme == Uri.UriSchemeHttp || validUri.Scheme == Uri.UriSchemeHttps))
                {
                    return UpgradeImageResolution(validUri.ToString());
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not extract og:image from {Url}", articleUrl);
        }

        return null;
    }

    public static bool IsRoundupTitle(string title) =>
        RoundupPrefixes.Any(prefix => title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    public static string StripHtml(string html) =>
        HtmlTagRegex().Replace(html, string.Empty).Trim();

    private static string? ExtractImageFromRssXml(SyndicationItem item)
    {
        var enclosure = item.Links.FirstOrDefault(l =>
            l.RelationshipType == "enclosure" &&
            (l.MediaType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ?? false));

        if (enclosure?.Uri is not null)
            return enclosure.Uri.ToString();

        foreach (var ext in item.ElementExtensions)
        {
            if (ext.OuterName is "thumbnail" or "content")
            {
                var element = ext.GetObject<XElement>();
                var url = element?.Attribute("url")?.Value;
                if (!string.IsNullOrWhiteSpace(url))
                    return url;
            }
        }

        return null;
    }

    private static string UpgradeImageResolution(string url) =>
        url.Replace("/ace/standard/240/", "/ace/standard/976/", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"<meta[^>]+(?:property|name)=[""']og:image[""'][^>]+content=[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex OgImagePropertyFirstRegex();

    [GeneratedRegex(@"<meta[^>]+content=[""']([^""']+)[""'][^>]+(?:property|name)=[""']og:image[""']", RegexOptions.IgnoreCase)]
    private static partial Regex OgImageContentFirstRegex();

    [GeneratedRegex("<.*?>")]
    private static partial Regex HtmlTagRegex();
}
