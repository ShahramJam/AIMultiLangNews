using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Models;
using MultiLangNews.Features.AiIngestion;
using Xunit;

namespace MultiLangNews.Tests.Features.AiIngestion;

public sealed class GeminiNewsWorkerTests
{
    [Fact]
    public async Task TriggerSyncAsync_IngestsRssAndTwoStepGemini_PublishesAndNormalizesArticle()
    {
        var handler = new FakeRoutingHttpMessageHandler();
        var httpFactory = new SingleHandlerHttpClientFactory(handler);
        var repo = new InMemoryTestNewsRepository();
        var cacheStore = new SpyOutputCacheStore();

        var options = Options.Create(new GeminiIngestionOptions
        {
            ApiKey = "test-api-key",
            Model = "gemini-3.8-flash",
            FallbackModels = ["gemini-3.6-flash", "gemini-4-hydrogen", "gemini-3.5-flash-lite"]
        });

        var feedOptions = Options.Create(new List<FeedSource>
        {
            new("world", "Test Wire", "https://feed.test")
        });

        var feedReader = new RssFeedReader(
            httpFactory,
            NullLogger<RssFeedReader>.Instance);

        var editorialClient = new GeminiEditorialClient(
            httpFactory,
            options,
            NullLogger<GeminiEditorialClient>.Instance);

        var worker = new GeminiNewsWorker(
            feedReader,
            editorialClient,
            repo,
            cacheStore,
            options,
            feedOptions,
            NullLogger<GeminiNewsWorker>.Instance);

        await worker.TriggerSyncAsync(TestContext.Current.CancellationToken);

        var saved = Assert.Single(repo.SavedArticles);
        Assert.Equal("world", saved.Category);
        Assert.Contains("می\u200Cشود", saved.Editions["fa"].BodyMarkdown);
        Assert.Equal("mozakerat-e-jadid", saved.Editions["fa-latn"].Slug);
        Assert.Contains("news-all", cacheStore.EvictedTags);
    }

    private sealed class FakeRoutingHttpMessageHandler : HttpMessageHandler
    {
        private static readonly JsonSerializerOptions Utf8JsonOptions = new()
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private int _geminiCalls;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var host = request.RequestUri!.Host;

            if (host.Equals("feed.test", StringComparison.OrdinalIgnoreCase))
            {
                const string rss = """
                    <?xml version="1.0" encoding="utf-8"?>
                    <rss version="2.0">
                      <channel>
                        <title>Test Wire</title>
                        <item>
                          <title>Talks Begin in Stockholm</title>
                          <link>https://article.test</link>
                          <description>Diplomats gather for new talks.</description>
                          <pubDate>Mon, 07 Dec 2026 08:00:00 GMT</pubDate>
                        </item>
                      </channel>
                    </rss>
                    """;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(rss, Encoding.UTF8, "application/rss+xml")
                });
            }

            if (host.Contains("gemini.test", StringComparison.OrdinalIgnoreCase))
            {
                _geminiCalls++;
                var innerJson = _geminiCalls == 1
                    ? JsonSerializer.Serialize(new
                    {
                        en = new
                        {
                            title = "Talks Begin in Stockholm",
                            summary = "Diplomats gather for new talks.",
                            bodyMarkdown = "Diplomats gathered in Stockholm on Monday.",
                            slug = "talks-begin-in-stockholm"
                        },
                        fa = new
                        {
                            title = "آغاز مذاکرات جدید در استکهلم",
                            summary = "دیپلمات‌ها برای گفتگوهای تازه گرد هم آمدند.",
                            bodyMarkdown = "این نشست از دوشنبه آغاز می شود و ادامه دارد.",
                            slug = "aghaz-mozakerat-stockholm"
                        }
                    }, Utf8JsonOptions)
                    : JsonSerializer.Serialize(new
                    {
                        title = "Âğâz-e mozâkerât-e jadid dar Estokholm",
                        summary = "Diplomâthâ barâ-ye goftoguhâ-ye tâze gerd ham âmadand.",
                        bodyMarkdown = "In nešast az došambe âğâz mišavad va edâme dârad.",
                        slug = "mozakerat-e-jadid"
                    }, Utf8JsonOptions);

                var envelope = JsonSerializer.Serialize(new
                {
                    candidates = new[]
                    {
                        new
                        {
                            content = new
                            {
                                parts = new[] { new { text = innerJson } }
                            }
                        }
                    }
                }, Utf8JsonOptions);

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(envelope, Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private sealed class SingleHandlerHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://gemini.test/v1beta/")
        };
    }

    private sealed class InMemoryTestNewsRepository : INewsRepository
    {
        public List<NewsArticle> SavedArticles { get; } = [];

        public Task<bool> ExistsBySourceHashAsync(string sourceUrlHash, CancellationToken ct = default) =>
            Task.FromResult(SavedArticles.Any(a => a.SourceUrlHash == sourceUrlHash));

        public Task UpsertArticleAsync(NewsArticle article, CancellationToken ct = default)
        {
            SavedArticles.Add(article);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<NewsArticle>> GetLatestAsync(string? category = null, int limit = 20, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<NewsArticle>>(SavedArticles);

        public Task<NewsArticle?> GetBySlugAsync(string category, string lang, string slug, CancellationToken ct = default) =>
            Task.FromResult<NewsArticle?>(null);
    }

    private sealed class SpyOutputCacheStore : IOutputCacheStore
    {
        public List<string> EvictedTags { get; } = [];

        public ValueTask EvictByTagAsync(string tag, CancellationToken cancellationToken)
        {
            EvictedTags.Add(tag);
            return ValueTask.CompletedTask;
        }

        public ValueTask<byte[]?> GetAsync(string key, CancellationToken cancellationToken) =>
            ValueTask.FromResult<byte[]?>(null);

        public ValueTask SetAsync(string key, byte[] value, string[]? tags, TimeSpan validFor, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;
    }
}
