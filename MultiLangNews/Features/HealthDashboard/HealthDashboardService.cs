using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Localization;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Features.HealthDashboard;

public sealed class HealthDashboardService(
    INewsRepository repo,
    IConfiguration config,
    IServiceProvider serviceProvider)
{
    public async Task<SystemHealthSnapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var isCosmos = serviceProvider.GetService<CosmosClient>() is not null;
        var storageMode = isCosmos ? "Azure Cosmos DB" : "In-Memory Fallback";

        var apiKey = config["Gemini:ApiKey"];
        var geminiModel = config["Gemini:Model"] ?? "gemini-2.5-flash";
        var syncIntervalMinutes = config.GetValue("Gemini:IntervalMinutes", 30);
        var configuredFeedCount = config.GetSection("NewsFeeds").GetChildren().Count();

        try
        {
            var latest = await repo.GetLatestAsync(category: null, limit: 200, ct: ct);
            sw.Stop();

            var counts = EditorialLabels.Categories
                .Select(cat => new CategoryCount(
                    cat,
                    latest.Count(a => a.Category.Equals(cat, StringComparison.OrdinalIgnoreCase))))
                .ToList();

            var latestPublishedAt = latest.Count > 0
                ? latest.Max(a => a.PublishedAt)
                : (DateTimeOffset?)null;

            return new SystemHealthSnapshot(
                IsHealthy: true,
                StorageMode: storageMode,
                QueryLatencyMs: sw.ElapsedMilliseconds,
                TotalArticles: latest.Count,
                LatestArticlePublishedAt: latestPublishedAt,
                IsGeminiConfigured: !string.IsNullOrWhiteSpace(apiKey),
                GeminiModel: geminiModel,
                ConfiguredFeedCount: configuredFeedCount,
                SyncIntervalMinutes: syncIntervalMinutes,
                CategoryCounts: counts,
                ErrorMessage: null);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new SystemHealthSnapshot(
                IsHealthy: false,
                StorageMode: storageMode,
                QueryLatencyMs: sw.ElapsedMilliseconds,
                TotalArticles: 0,
                LatestArticlePublishedAt: null,
                IsGeminiConfigured: !string.IsNullOrWhiteSpace(apiKey),
                GeminiModel: geminiModel,
                ConfiguredFeedCount: configuredFeedCount,
                SyncIntervalMinutes: syncIntervalMinutes,
                CategoryCounts: [],
                ErrorMessage: ex.Message);
        }
    }
}

public sealed record CategoryCount(string Category, int Count);

public sealed record SystemHealthSnapshot(
    bool IsHealthy,
    string StorageMode,
    long QueryLatencyMs,
    int TotalArticles,
    DateTimeOffset? LatestArticlePublishedAt,
    bool IsGeminiConfigured,
    string GeminiModel,
    int ConfiguredFeedCount,
    int SyncIntervalMinutes,
    IReadOnlyList<CategoryCount> CategoryCounts,
    string? ErrorMessage);
