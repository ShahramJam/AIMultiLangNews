using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MultiLangNews.Common.Models;

namespace MultiLangNews.Features.AiIngestion;

public sealed partial class GeminiEditorialClient(
    IHttpClientFactory httpFactory,
    IOptions<GeminiIngestionOptions> options,
    ILogger<GeminiEditorialClient> logger)
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<Dictionary<string, LocalizedEdition>?> GenerateAllEditionsAsync(
        string category,
        string sourceName,
        string rawTitle,
        string rawSummary,
        CancellationToken ct)
    {
        var apiKey = options.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
            return null;

        var enFa = await GenerateEnglishAndPersianAsync(
            apiKey, category, sourceName, rawTitle, rawSummary, ct);

        if (enFa is null)
            return null;

        var normalizedFa = NormalizePersianTypography(enFa.Fa);

        var faLatn = await TransliteratePersianToUniPersAsync(apiKey, normalizedFa, ct);
        if (faLatn is null)
            return null;

        return new Dictionary<string, LocalizedEdition>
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
        };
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
        return string.IsNullOrWhiteSpace(jsonText)
            ? null
            : JsonSerializer.Deserialize<EnFaPayload>(jsonText, JsonOpts);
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
               - Standard Latin letters for remaining consonants: b, p, t, s, j, h, d, z, r, s, f, k, g, l, m, n, v, y
            3. Ezâfe & Grammar Connectors (CRITICAL):
               - Write the spoken ezâfe explicitly as "-e" after consonants (e.g., "vezârat-e xâreje", "ra'is-e jomhur") and "-ye" after vowels (e.g., "jâm'e-ye jahâni", "dânešgâh-e Tehrân").
               - Write verb prefixes and plural/indefinite suffixes naturally in UniPers: "mišavad" (می‌شود), "mikonand" (می‌کنند), "kešvarhâ" (کشورها), "barnâmehâ-ye" (برنامه‌های).
            4. Formatting & Slug:
               - Preserve all Markdown headings (##) and paragraph breaks from the Persian input.
               - Do NOT translate into English—every word must be the exact UniPers rendering of the Persian text.
               - For "slug", provide a URL-safe lowercase ASCII slug with hyphens only using standard ASCII digraphs (kh, sh, zh, ch, gh) and no diacritics or apostrophes.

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
        return string.IsNullOrWhiteSpace(jsonText)
            ? null
            : JsonSerializer.Deserialize<LocalizedEdition>(jsonText, JsonOpts);
    }

    private async Task<string?> CallGeminiWithFallbackAsync(
        string apiKey,
        string prompt,
        object responseSchema,
        double temperature,
        CancellationToken ct)
    {
        var modelsToTry = new[] { options.Value.Model }
            .Concat(options.Value.FallbackModels ?? [])
            .Where(m => !string.IsNullOrWhiteSpace(m))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var client = httpFactory.CreateClient("GeminiClient");
        const int maxAttemptsPerModel = 2;

        foreach (var model in modelsToTry)
        {
            var supportsThinkingBudget = model.Contains("3.8-flash", StringComparison.OrdinalIgnoreCase)
                || model.Contains("3.6-flash", StringComparison.OrdinalIgnoreCase);

            object generationConfig = supportsThinkingBudget
                ? new
                {
                    temperature,
                    responseMimeType = "application/json",
                    responseSchema,
                    thinkingConfig = new
                    {
                        thinkingBudget = 0
                    }
                }
                : new
                {
                    temperature,
                    responseMimeType = "application/json",
                    responseSchema
                };

            var requestBody = new
            {
                contents = new[]
                {
                    new { parts = new[] { new { text = prompt } } }
                },
                generationConfig
            };

            for (var attempt = 1; attempt <= maxAttemptsPerModel; attempt++)
            {
                if (ct.IsCancellationRequested)
                    return null;

                var endpoint = $"models/{model}:generateContent?key={Uri.EscapeDataString(apiKey)}";

                try
                {
                    using var response = await client.PostAsJsonAsync(endpoint, requestBody, ct);

                    if (response.IsSuccessStatusCode)
                    {
                        var geminiResponse = await response.Content.ReadFromJsonAsync<GeminiApiResponse>(JsonOpts, ct);
                        return geminiResponse?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;
                    }

                    var status = (int)response.StatusCode;
                    if (status is 429 or 503)
                    {
                        if (attempt < maxAttemptsPerModel)
                        {
                            var jitterMs = Random.Shared.Next(250, 1200);
                            var delay = TimeSpan.FromSeconds(2 * attempt) + TimeSpan.FromMilliseconds(jitterMs);
                            LogModelOverloadedRetrying(model, status, attempt, maxAttemptsPerModel, (int)delay.TotalMilliseconds);
                            await Task.Delay(delay, ct);
                        }
                        else
                        {
                            LogModelOverloadedSwitching(model, status);
                        }
                        continue;
                    }

                    var errBody = await response.Content.ReadAsStringAsync(ct);
                    LogGeminiApiError(response.StatusCode.ToString(), model, errBody);
                    break;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex) when (ex is TaskCanceledException or HttpRequestException)
                {
                    LogModelTimedOut(ex, model, attempt, maxAttemptsPerModel);
                    if (ex is TaskCanceledException)
                    {
                        break;
                    }
                }
            }
        }

        return null;
    }

    internal static LocalizedEdition NormalizePersianTypography(LocalizedEdition fa) =>
        fa with
        {
            Title = FixPersianHalfSpaces(fa.Title),
            Summary = FixPersianHalfSpaces(fa.Summary),
            BodyMarkdown = FixPersianHalfSpaces(fa.BodyMarkdown)
        };

    internal static string FixPersianHalfSpaces(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return text;

        const string zwnj = "\u200C";

        var normalized = text
            .Replace('ك', 'ک')
            .Replace('ي', 'ی');

        normalized = PersianMiPrefixRegex().Replace(normalized, $"$1{zwnj}");
        normalized = PersianHaSuffixRegex().Replace(normalized, $"{zwnj}$1");

        return normalized;
    }

    internal static string EnsureSafeSlug(string candidate, string fallbackTitle)
    {
        var raw = string.IsNullOrWhiteSpace(candidate) ? fallbackTitle : candidate;
        var cleaned = SlugCleanRegex().Replace(raw.Trim().ToLowerInvariant(), "-");
        return cleaned.Trim('-');
    }

    internal static string EnsureSafeUniPersSlug(string candidate, string fallbackTitle)
    {
        var raw = string.IsNullOrWhiteSpace(candidate) ? fallbackTitle : candidate;
        var ascii = raw.Trim().ToLowerInvariant()
            .Replace("â", "a")
            .Replace("š", "sh")
            .Replace("ž", "zh")
            .Replace("č", "ch")
            .Replace("ğ", "gh")
            .Replace("'", string.Empty)
            .Replace("’", string.Empty);

        var cleaned = AsciiSlugCleanRegex().Replace(ascii, "-");
        return cleaned.Trim('-');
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gemini model {Model} returned {Status} on attempt {Attempt}/{Max}. Retrying in {DelayMs}ms...")]
    private partial void LogModelOverloadedRetrying(string model, int status, int attempt, int max, int delayMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gemini model {Model} returned {Status} on final attempt. Switching to next fallback model...")]
    private partial void LogModelOverloadedSwitching(string model, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gemini API returned {Status} for {Model}: {Error}")]
    private partial void LogGeminiApiError(string status, string model, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gemini model {Model} timed out or failed on attempt {Attempt}/{Max}. Switching/retrying...")]
    private partial void LogModelTimedOut(Exception ex, string model, int attempt, int max);

    [GeneratedRegex(@"\b(نمی|می)\s+(?=[آابپتثجچحخدذرزژسشصضطظعغفقکگلمنوهی])")]
    private static partial Regex PersianMiPrefixRegex();

    [GeneratedRegex(@"(?<=[آابپتثجچحخدذرزژسشصضطظعغفقکگلمنوهی])\s+(هایی|های|ها)\b")]
    private static partial Regex PersianHaSuffixRegex();

    [GeneratedRegex(@"[^\p{L}\p{N}\-]+")]
    private static partial Regex SlugCleanRegex();

    [GeneratedRegex(@"[^a-z0-9\-]+")]
    private static partial Regex AsciiSlugCleanRegex();

    private sealed record EnFaPayload(
        [property: JsonPropertyName("en")] LocalizedEdition En,
        [property: JsonPropertyName("fa")] LocalizedEdition Fa);

    private sealed record GeminiApiResponse(List<GeminiCandidate>? Candidates);
    private sealed record GeminiCandidate(GeminiContent? Content);
    private sealed record GeminiContent(List<GeminiPart>? Parts);
    private sealed record GeminiPart(string? Text);
}
