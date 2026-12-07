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
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Models;

namespace MultiLangNews.Features.AiIngestion;

public sealed partial class GeminiNewsWorker(
    IHttpClientFactory httpFactory,
    INewsRepository repo,
    IOutputCacheStore cacheStore,
    IConfiguration config,
    ILogger<GeminiNewsWorker> logger) : BackgroundService
{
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

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

        var intervalMinutes = config.GetValue("Gemini:IntervalMinutes", 30);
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
            logger.LogInformation("AI sync is already in progress. Skipping duplicate trigger.");
            return 0;
        }

        try
        {
            var added = await RunIngestionCycleAsync(ct);

            if (added > 0)
            {
                await cacheStore.EvictByTagAsync("news-all", ct);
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
        var apiKey = config["Gemini:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            logger.LogWarning("Gemini:ApiKey is not configured. Skipping AI news ingestion cycle.");
            return 0;
        }

        var feeds = config.GetSection("NewsFeeds").Get<List<FeedSource>>() ?? [];
        var maxArticles = config.GetValue("Gemini:MaxNewArticlesPerCycle", 6);
        var createdCount = 0;

        logger.LogInformation("Starting round-robin AI news ingestion across {Count} feeds...", feeds.Count);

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
                logger.LogError(ex, "Error fetching feed {Source} ({Url})", feed.SourceName, feed.Url);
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
                    if (await repo.ExistsBySourceHashAsync(hash, ct))
                        continue;

                    var rawSummary = StripHtml(item.Summary?.Text ?? string.Empty);

                    // Step 1: Write crisp English + idiomatic journalistic Persian (fa)
                    var enFa = await GenerateEnglishAndPersianAsync(
                        apiKey, feed.Category, feed.SourceName, rawTitle, rawSummary, ct);

                    if (enFa is null)
                        break;

                    var normalizedFa = NormalizePersianTypography(enFa.Fa);

                    // Step 2: Dedicated vocalized transliteration from Persian (fa) -> UniPers (fa-latn)
                    var faLatn = await TransliteratePersianToUniPersAsync(apiKey, normalizedFa, ct);
                    if (faLatn is null)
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
                            ["en"] = enFa.En with
                            {
                                Slug = EnsureSafeSlug(enFa.En.Slug, enFa.En.Title)
                            },
                            ["fa"] = normalizedFa with
                            {
                                Slug = EnsureSafeSlug(normalizedFa.Slug, normalizedFa.Title)
                            },
                            ["fa-latn"] = faLatn with
                            {
                                Slug = EnsureSafeUniPersSlug(faLatn.Slug, faLatn.Title)
                            }
                        }
                    };

                    await repo.UpsertArticleAsync(article, ct);
                    createdCount++;

                    logger.LogInformation(
                        "Published [{Category}] story ({ImageStatus}): {Title}",
                        article.Category,
                        string.IsNullOrWhiteSpace(imageUrl) ? "no image" : "with image",
                        article.Editions["en"].Title);

                    await Task.Delay(TimeSpan.FromSeconds(4), ct);
                    break;
                }
            }
        }

        logger.LogInformation("AI ingestion cycle complete. Added {Count} new multi-language articles.", createdCount);
        return createdCount;
    }

    private async Task<EnFaPayload?> GenerateEnglishAndPersianAsync(
        string apiKey,
        string category,
        string sourceName,
        string rawTitle,
        string rawSummary,
        CancellationToken ct)
    {
        var prompt = $"""
            You are a senior bilingual news editor for a prestigious international public broadcaster (similar to BBC World & BBC Persian).
            Rewrite the following news item into an objective, factual, well-structured journalistic article in TWO editions:

            1. "en" — Crisp, authoritative international English journalism.
            2. "fa" — Idiomatic, natural journalistic Persian (فارسی معیار خبری).

            STRICT PERSIAN ("fa") EDITORIAL RULES:
            - Do NOT translate word-for-word from English ("translationese"). Adapt idioms and sentence structure into natural Persian journalism.
            - Prefer active voice over English-style passive constructions (e.g., write «پلیس او را بازداشت کرد» instead of «او توسط پلیس دستگیر شد»).
            - Use authentic Persian journalistic vocabulary (e.g., «بر اساس گزارش‌ها», «مقام‌های محلی», «سخنگوی دولت», «ابراز نگرانی کرد»).
            - Always use the Persian half-space (نیم‌فاصله / ZWNJ) in prefixes and suffixes: «می‌شود», «می‌کنند», «نمی‌تواند», «کشورها», «برنامه‌های», «خانه‌ای».
            - Use Persian quotation marks («...») and Persian commas (،).
            - Keep summary to 1–2 crisp sentences and bodyMarkdown to 2–3 well-structured Markdown paragraphs.
            - Do NOT invent any facts beyond the provided source item.

            Category: {category}
            Source: {sourceName}
            Original Headline: {rawTitle}
            Original Summary: {rawSummary}
            """;

        var editionSchema = BuildEditionSchema();
        var responseSchema = new
        {
            type = "OBJECT",
            properties = new
            {
                en = editionSchema,
                fa = editionSchema
            },
            required = new[] { "en", "fa" }
        };

        var jsonText = await CallGeminiWithFallbackAsync(apiKey, prompt, responseSchema, temperature: 0.3, ct);
        if (string.IsNullOrWhiteSpace(jsonText))
            return null;

        return JsonSerializer.Deserialize<EnFaPayload>(jsonText, JsonOpts);
    }

    private async Task<LocalizedEdition?> TransliteratePersianToUniPersAsync(
        string apiKey,
        LocalizedEdition persianEdition,
        CancellationToken ct)
    {
        var prompt = $"""
            You are an expert Persian linguist specializing in the official UniPers (Universal Persian / الفبای یونیپرس) Latin orthography.
            Convert the following Persian ("fa") news article into exact, natural UniPers ("fa-latn") script.

            STRICT UNIPERS ORTHOGRAPHY RULES:
            1. Vowels:
               - Long vowels: â (آ / ا کشیده), u (او / و), i (ای / ی)
               - Short vowels (MUST be written explicitly according to standard Tehrani/literary pronunciation): a (فتحه), e (کسره), o (ضمه)
            2. Consonants:
               - š for ش
               - ž for ژ
               - č for چ
               - ğ for غ and ق
               - x for خ
               - ' (apostrophe) for internal glottal stop ع / همزه (e.g., e'lâm, ba'd, mas'ul, jâm'e)
               - Standard Latin letters for remaining consonants: b, p, t, s, j, h, d, z, r, z, s, f, k, g, l, m, n, v, y
            3. Ezâfe & Grammar Connectors (CRITICAL):
               - Write the spoken ezâfe explicitly as "-e" after consonants (e.g., "vezârat-e xâreje", "ra'is-e jomhur") and "-ye" after vowels (e.g., "jâm'e-ye jahâni", "dâneshgâh-e Tehrân" -> "dânešgâh-e Tehrân").
               - Write verb prefixes and plural/indefinite suffixes naturally in UniPers: "mišavad" (می‌شود), "mikonand" (می‌کنند), "kešvarhâ" (کشورها), "barnâmehâ-ye" (برنامه‌های).
            4. Formatting & Slug:
               - Preserve all Markdown headings (##) and paragraph breaks from the Persian input.
               - Do NOT translate into English—every word must be the exact UniPers rendering of the Persian text.
               - For "slug", provide a URL-safe lowercase ASCII slug with hyphens only (no diacritics or apostrophes in slug).

            FEW-SHOT EXAMPLE:
            Persian Input:
            Title: «وزارت امور خارجه سوئد از آغاز مذاکرات جدید در استکهلم خبر داد»
            Summary: «سخنگوی دولت سوئد اعلام کرد که نمایندگان کشورهای اروپایی هفته آینده درباره امنیت سایبری گفت‌وگو می‌کنند.»
            UniPers Output:
            Title: "Vezârat-e omur-e xâreje-ye Su'ed az âğâz-e mozâkerât-e jadid dar Estokholm xabar dâd"
            Summary: "Soxangu-ye dowlat-e Su'ed e'lâm kard ke namâyandegân-e kešvarhâ-ye Orupâyi hafte-ye âyande darbâre-ye amniyat-e sâyberi goftogu mikonand."
            Slug: "vezarat-e-omur-e-khareje-ye-sued-az-aghaz-e-mozakerat-e-jadid"

            PERSIAN ARTICLE TO CONVERT:
            Title: {persianEdition.Title}
            Summary: {persianEdition.Summary}
            BodyMarkdown:
            {persianEdition.BodyMarkdown}
            """;

        var responseSchema = BuildEditionSchema();
        var jsonText = await CallGeminiWithFallbackAsync(apiKey, prompt, responseSchema, temperature: 0.15, ct);
        if (string.IsNullOrWhiteSpace(jsonText))
            return null;

        return JsonSerializer.Deserialize<LocalizedEdition>(jsonText, JsonOpts);
    }

    private async Task<string?> CallGeminiWithFallbackAsync(
        string apiKey,
        string prompt,
        object responseSchema,
        double temperature,
        CancellationToken ct)
    {
        var primaryModel = config["Gemini:Model"] ?? "gemini-2.5-flash";
        var fallbackModel = config["Gemini:FallbackModel"] ?? "gemini-2.5-flash-lite";

        string[] modelsToTry = string.Equals(primaryModel, fallbackModel, StringComparison.OrdinalIgnoreCase) ? [primaryModel] : [primaryModel, fallbackModel];


        var requestBody = new
        {
            contents = new[]
            {
                new { parts = new[] { new { text = prompt } } }
            },
            generationConfig = new
            {
                temperature,
                responseMimeType = "application/json",
                responseSchema
            }
        };

        var client = httpFactory.CreateClient("GeminiClient");

        foreach (var model in modelsToTry)
        {
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                if (ct.IsCancellationRequested)
                    return null;

                var endpoint = "https://generativelanguage" + ".googleapis.com"
                             + $"/v1beta/models/{model}:generateContent?key={Uri.EscapeDataString(apiKey)}";

                using var response = await client.PostAsJsonAsync(endpoint, requestBody, ct);

                if (response.IsSuccessStatusCode)
                {
                    var geminiResponse = await response.Content.ReadFromJsonAsync<GeminiApiResponse>(JsonOpts, ct);
                    return geminiResponse?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;
                }

                var status = (int)response.StatusCode;
                if (status is 429 or 503)
                {
                    logger.LogWarning(
                        "Gemini model {Model} returned {Status} on attempt {Attempt}. Retrying...",
                        model, status, attempt);
                    await Task.Delay(TimeSpan.FromSeconds(3 * attempt), ct);
                    continue;
                }

                var errBody = await response.Content.ReadAsStringAsync(ct);
                logger.LogWarning("Gemini API returned {Status} for {Model}: {Error}", response.StatusCode, model, errBody);
                break;
            }
        }

        return null;
    }

    private static object BuildEditionSchema() => new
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

    private static LocalizedEdition NormalizePersianTypography(LocalizedEdition fa) =>
        fa with
        {
            Title = FixPersianHalfSpaces(fa.Title),
            Summary = FixPersianHalfSpaces(fa.Summary),
            BodyMarkdown = FixPersianHalfSpaces(fa.BodyMarkdown)
        };

    private static string FixPersianHalfSpaces(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return text;

        const string zwnj = "‌";

        // Normalize Arabic Kaf/Yeh to standard Persian characters
        var normalized = text
            .Replace('ك', 'ک') // ك -> ک
            .Replace('ي', 'ی'); // ي -> ی

        // Enforce ZWNJ after می / نمی verb prefixes
        normalized = PersianMiPrefixRegex().Replace(normalized, $"$1{zwnj}");

        // Enforce ZWNJ before plural ها / های / هایی suffixes
        normalized = PersianHaSuffixRegex().Replace(normalized, $"{zwnj}$1");

        return normalized;
    }

    private static string EnsureSafeUniPersSlug(string candidate, string fallbackTitle)
    {
        var raw = string.IsNullOrWhiteSpace(candidate) ? fallbackTitle : candidate;
        var ascii = raw.Trim().ToLowerInvariant()
            .Replace("â", "a")
            .Replace("š", "sh")
            .Replace("ž", "zh")
            .Replace("č", "ch")
            .Replace("ğ", "gh")
            .Replace("x", "kh")
            .Replace("'", string.Empty)
            .Replace("’", string.Empty);

        var cleaned = AsciiSlugCleanRegex().Replace(ascii, "-");
        return cleaned.Trim('-');
    }

    private async Task<List<SyndicationItem>> FetchRssItemsAsync(string feedUrl, CancellationToken ct)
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

    private async Task<string?> ResolveImageUrlAsync(SyndicationItem item, string articleUrl, CancellationToken ct)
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

    [GeneratedRegex(@"(نمی|می)\s+(?=[آابپتثجچحخدذرزژسشصضطظعغفقکگلمنوهی])")]
    private static partial Regex PersianMiPrefixRegex();

    [GeneratedRegex(@"(?<=[آابپتثجچحخدذرزژسشصضطظعغفقکگلمنوهی])\s+(هایی|های|ها)")]
    private static partial Regex PersianHaSuffixRegex();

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

    private sealed record EnFaPayload(
        [property: JsonPropertyName("en")] LocalizedEdition En,
        [property: JsonPropertyName("fa")] LocalizedEdition Fa);

    private sealed record GeminiApiResponse(List<GeminiCandidate>? Candidates);
    private sealed record GeminiCandidate(GeminiContent? Content);
    private sealed record GeminiContent(List<GeminiPart>? Parts);
    private sealed record GeminiPart(string? Text);
}
