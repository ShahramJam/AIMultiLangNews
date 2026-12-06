using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.ServiceModel.Syndication;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;

namespace MultiLangNews.Features.AiIngestion;

public sealed partial class GeminiNewsWorker : BackgroundService
{
    private readonly IHttpClientFactory _httpFactory;
    private readonly INewsRepository _repo;
    private readonly IOutputCacheStore _cacheStore;
    private readonly IConfiguration _config;
    private readonly ILogger<GeminiNewsWorker> _logger;
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly string[] RoundupPrefixes =
    [
        "nyheter från dagen",
        "morning briefing",
        "evening briefing",
        "daily digest",
        "sammanfattning:"
    ];

    public GeminiNewsWorker(
        IHttpClientFactory httpFactory,
        INewsRepository repo,
        IOutputCacheStore cacheStore,
        IConfiguration config,
        ILogger<GeminiNewsWorker> logger)
    {
        _httpFactory = httpFactory;
        _repo = repo;
        _cacheStore = cacheStore;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Wait 5 seconds so Kestrel & NewsSeeder finish initializing first
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

        var intervalMinutes = _config.GetValue("Gemini:IntervalMinutes", 30);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));

        do
        {
            await TriggerSyncAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> TriggerSyncAsync(CancellationToken ct = default)
    {
        if (!await _syncLock.WaitAsync(0, ct))
        {
            _logger.LogInformation("AI sync is already in progress. Skipping duplicate trigger.");
            return 0;
        }

        try
        {
            var added = await RunIngestionCycleAsync(ct);

            if (added > 0)
            {
                await _cacheStore.EvictByTagAsync("news-all", ct);
            }

            return added;
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task<int> RunIngestionCycleAsync(CancellationToken ct)
    {
        var apiKey = _config["Gemini:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            _logger.LogWarning("Gemini:ApiKey is not configured. Skipping AI news ingestion cycle.");
            return 0;
        }

        var feeds = _config.GetSection("NewsFeeds").Get<List<FeedSource>>() ?? [];
        var maxArticles = _config.GetValue("Gemini:MaxNewArticlesPerCycle", 6);
        var createdCount = 0;

        _logger.LogInformation("Starting round-robin AI news ingestion across {Count} feeds...", feeds.Count);

        var feedQueues = new List<(FeedSource Feed, Queue<SyndicationItem> Items)>();
        foreach (var feed in feeds)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                var items = await FetchRssItemsAsync(feed.Url, ct);
                feedQueues.Add((feed, new Queue<SyndicationItem>(items.Take(6))));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching feed {Source} ({Url})", feed.SourceName, feed.Url);
            }
        }

        while (createdCount < maxArticles && feedQueues.Any(fq => fq.Items.Count > 0) && !ct.IsCancellationRequested)
        {
            foreach (var (feed, queue) in feedQueues)
            {
                if (createdCount >= maxArticles || ct.IsCancellationRequested)
                    break;

                while (queue.Count > 0)
                {
                    var item = queue.Dequeue();
                    var link = item.Links.FirstOrDefault()?.Uri?.ToString();
                    if (string.IsNullOrWhiteSpace(link))
                        continue;

                    var rawTitle = (item.Title?.Text ?? string.Empty).Trim();
                    if (string.IsNullOrWhiteSpace(rawTitle) || IsRoundupTitle(rawTitle))
                        continue;

                    var hash = ComputeSha256(link);
                    if (await _repo.ExistsBySourceHashAsync(hash))
                        continue;

                    var rawSummary = StripHtml(item.Summary?.Text ?? string.Empty);

                    var localized = await GenerateMultiLanguageArticleAsync(
                        apiKey, feed.Category, feed.SourceName, rawTitle, rawSummary, ct);

                    if (localized is null)
                        break;

                    var imageUrl = await ResolveImageUrlAsync(item, link, ct);

                    var article = new NewsArticle
                    {
                        Category = feed.Category.ToLowerInvariant(),
                        SourceUrlHash = hash,
                        SourceName = feed.SourceName,
                        PublishedAt = item.PublishDate != DateTimeOffset.MinValue
                            ? item.PublishDate
                            : DateTimeOffset.UtcNow,
                        ImageUrl = imageUrl,
                        Editions = new Dictionary<string, LocalizedEdition>
                        {
                            ["en"] = localized.En with { Slug = EnsureSafeSlug(localized.En.Slug, localized.En.Title) },
                            ["fa"] = localized.Fa with { Slug = EnsureSafeSlug(localized.Fa.Slug, localized.Fa.Title) },
                            ["fa-latn"] = localized.FaLatn with { Slug = EnsureAsciiSlug(localized.FaLatn.Slug, localized.FaLatn.Title) }
                        }
                    };

                    await _repo.UpsertArticleAsync(article);
                    createdCount++;

                    _logger.LogInformation(
                        "Published [{Category}] story ({ImageStatus}): {Title}",
                        article.Category,
                        string.IsNullOrWhiteSpace(imageUrl) ? "no image" : "with image",
                        article.Editions["en"].Title);

                    await Task.Delay(TimeSpan.FromSeconds(4), ct);
                    break;
                }
            }
        }

        _logger.LogInformation("AI ingestion cycle complete. Added {Count} new multi-language articles.", createdCount);
        return createdCount;
    }

    private async Task<List<SyndicationItem>> FetchRssItemsAsync(string feedUrl, CancellationToken ct)
    {
        var client = _httpFactory.CreateClient("RssClient");
        using var response = await client.GetAsync(feedUrl, ct);
        response.EnsureSuccessStatusCode();

        var mediaType = response.Content.Headers.ContentType?.MediaType;
        if (mediaType is not null && mediaType.Contains("html", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Feed URL {Url} returned HTML instead of RSS XML.", feedUrl);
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

    private async Task<string?> ResolveImageUrlAsync(SyndicationItem item, string articleUrl, CancellationToken ct)
    {
        var rssImage = ExtractImageFromRssXml(item);
        if (!string.IsNullOrWhiteSpace(rssImage))
            return UpgradeImageResolution(rssImage);

        try
        {
            var client = _httpFactory.CreateClient("RssClient");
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
            _logger.LogDebug(ex, "Could not extract og:image from {Url}", articleUrl);
        }

        return null;
    }

    private static string UpgradeImageResolution(string imageUrl)
    {
        if (imageUrl.Contains("ichef.bbci.co.uk/ace/standard/240/", StringComparison.OrdinalIgnoreCase))
        {
            return imageUrl.Replace("/ace/standard/240/", "/ace/standard/976/", StringComparison.OrdinalIgnoreCase);
        }
        return imageUrl;
    }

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

    private async Task<GeminiMultiLangPayload?> GenerateMultiLanguageArticleAsync(
        string apiKey,
        string category,
        string sourceName,
        string rawTitle,
        string rawSummary,
        CancellationToken ct)
    {
        var primaryModel = _config["Gemini:Model"] ?? "gemini-2.5-flash";
        var fallbackModel = _config["Gemini:FallbackModel"] ?? "gemini-2.5-flash-lite";

        var modelsToTry = new List<string> { primaryModel };
        if (!string.IsNullOrWhiteSpace(fallbackModel) &&
            !fallbackModel.Equals(primaryModel, StringComparison.OrdinalIgnoreCase))
        {
            modelsToTry.Add(fallbackModel);
        }

        var prompt = $"""
            You are a senior international news editor for a neutral, factual public news organization.
            Rewrite the following news item into a clear, objective, well-structured journalistic article in THREE editions:
            1. English ("en")
            2. Persian in Perso-Arabic script ("fa") — natural, formal journalistic Persian (Farsi)
            3. Persian in UniPers Latin script ("fa_latn") — exact transliteration of the Persian ("fa") edition using the UniPers alphabet:
               - Vowels: â (for آ / long a), a (short a / fathe), e (short e / kasre), o (short o / zamme), u (long u / او), i (long i / ای)
               - Consonants: š (ش), ž (ژ), č (چ), ğ (غ and ق), x (خ), ' (ع / hamze), and standard Latin consonants (b, p, t, s, j, h, d, z, r, f, k, g, l, m, n, v, y)

            Rules:
            - Do not invent facts beyond the provided source information.
            - Write 2 to 3 concise Markdown paragraphs for bodyMarkdown (you may use ## subheadings or bullet points if helpful).
            - Keep summary to 1–2 crisp sentences.
            - Create a URL-friendly slug for each edition (words separated by hyphens). For "fa_latn", use plain ASCII lowercase letters a-z, digits 0-9, and hyphens only (no diacritics in the slug).

            Category: {category}
            Source: {sourceName}
            Original Headline: {rawTitle}
            Original Summary: {rawSummary}
            """;

        var editionSchema = new
        {
            type = "OBJECT",
            properties = new
            {
                title = new { type = "STRING" },
                summary = new { type = "STRING" },
                bodyMarkdown = new { type = "STRING" },
                slug = new { type = "STRING" }
            },
            required = new[] { "title", "summary", "bodyMarkdown", "slug" }
        };

        var requestBody = new
        {
            contents = new[]
            {
                new { parts = new[] { new { text = prompt } } }
            },
            generationConfig = new
            {
                temperature = 0.3,
                responseMimeType = "application/json",
                responseSchema = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        en = editionSchema,
                        fa = editionSchema,
                        fa_latn = editionSchema
                    },
                    required = new[] { "en", "fa", "fa_latn" }
                }
            }
        };

        var client = _httpFactory.CreateClient("GeminiClient");

        foreach (var model in modelsToTry)
        {
            var endpoint = "https://generativelanguage" + ".googleapis.com"
                         + $"/v1beta/models/{model}:generateContent?key={Uri.EscapeDataString(apiKey)}";

            for (var attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    using var response = await client.PostAsJsonAsync(endpoint, requestBody, ct);

                    if (response.IsSuccessStatusCode)
                    {
                        var geminiResponse = await response.Content.ReadFromJsonAsync<GeminiApiResponse>(JsonOpts, ct);
                        var jsonText = geminiResponse?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;

                        if (string.IsNullOrWhiteSpace(jsonText))
                            return null;

                        return JsonSerializer.Deserialize<GeminiMultiLangPayload>(jsonText, JsonOpts);
                    }

                    var statusCode = (int)response.StatusCode;
                    var errBody = await response.Content.ReadAsStringAsync(ct);

                    if ((statusCode == 503 || statusCode == 429) && attempt == 1)
                    {
                        _logger.LogWarning("Gemini model {Model} returned {Status}. Retrying in 3 seconds...", model, response.StatusCode);
                        await Task.Delay(TimeSpan.FromSeconds(3), ct);
                        continue;
                    }

                    _logger.LogWarning("Gemini model {Model} failed with {Status}: {Error}", model, response.StatusCode, errBody);
                    break;
                }
                catch (Exception ex) when (attempt == 1 && !ct.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Transient error calling Gemini model {Model}. Retrying...", model);
                    await Task.Delay(TimeSpan.FromSeconds(2), ct);
                }
            }
        }

        return null;
    }

    private static bool IsRoundupTitle(string title) =>
        RoundupPrefixes.Any(prefix => title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private static string ComputeSha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input.Trim()));
        return Convert.ToHexStringLower(bytes);
    }

    private static string StripHtml(string html) =>
        HtmlTagRegex().Replace(html, string.Empty).Trim();

    private static string EnsureSafeSlug(string candidate, string fallbackTitle)
    {
        var raw = string.IsNullOrWhiteSpace(candidate) ? fallbackTitle : candidate;
        var cleaned = SlugCleanRegex().Replace(raw.Trim().ToLowerInvariant(), "-");
        return cleaned.Trim('-');
    }

    private static string EnsureAsciiSlug(string candidate, string fallbackTitle)
    {
        var raw = (string.IsNullOrWhiteSpace(candidate) ? fallbackTitle : candidate)
            .Trim()
            .ToLowerInvariant()
            .Replace("â", "a")
            .Replace("š", "sh")
            .Replace("ž", "zh")
            .Replace("č", "ch")
            .Replace("ğ", "gh");

        var cleaned = AsciiSlugCleanRegex().Replace(raw, "-");
        return cleaned.Trim('-');
    }

    [GeneratedRegex(@"<meta[^>]+(?:property|name)=[""']og:image[""'][^>]+content=[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex OgImagePropertyFirstRegex();

    [GeneratedRegex(@"<meta[^>]+content=[""']([^""']+)[""'][^>]+(?:property|name)=[""']og:image[""']", RegexOptions.IgnoreCase)]
    private static partial Regex OgImageContentFirstRegex();

    [GeneratedRegex("<.*?>")]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"[^\p{L}\p{N}\-]+")]
    private static partial Regex SlugCleanRegex();

    [GeneratedRegex(@"[^a-z0-9\-]+")]
    private static partial Regex AsciiSlugCleanRegex();

    private sealed record FeedSource(string Category, string SourceName, string Url);

    private sealed record GeminiMultiLangPayload(
        [property: JsonPropertyName("en")] LocalizedEdition En,
        [property: JsonPropertyName("fa")] LocalizedEdition Fa,
        [property: JsonPropertyName("fa_latn")] LocalizedEdition FaLatn);

    private sealed record GeminiApiResponse(List<GeminiCandidate>? Candidates);
    private sealed record GeminiCandidate(GeminiContent? Content);
    private sealed record GeminiContent(List<GeminiPart>? Parts);
    private sealed record GeminiPart(string? Text);
}
