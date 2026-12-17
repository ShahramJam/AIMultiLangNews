using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using MultiLangNews.Common.Localization;

namespace MultiLangNews.Features.HealthDashboard;

public sealed class HealthDashboardService(
    Container articlesContainer,
    IConfiguration config)
{
    public async Task<SystemHealthSnapshot> GetSnapshotAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        var apiKey = config["Gemini:ApiKey"];
        var geminiModel = config["Gemini:Model"] ?? "gemini-3.6-flash";
        var syncIntervalMinutes = config.GetValue("Gemini:IntervalMinutes", 30);
        var configuredFeedCount = config.GetSection("NewsFeeds").GetChildren().Count();

        try
        {
            var query = new QueryDefinition(
                "SELECT c.category AS category, COUNT(1) AS count, MAX(c.publishedAt) AS latestPublishedAt FROM c GROUP BY c.category");

            var rows = new List<CategoryAggregateRow>();
            using var iterator = articlesContainer.GetItemQueryIterator<CategoryAggregateRow>(query);

            while (iterator.HasMoreResults)
            {
                var page = await iterator.ReadNextAsync(ct);
                rows.AddRange(page);
            }

            sw.Stop();

            var rowLookup = rows
                .Where(r => !string.IsNullOrWhiteSpace(r.Category))
                .GroupBy(r => r.Category!.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Count), StringComparer.OrdinalIgnoreCase);

            var counts = EditorialLabels.Categories
                .Select(cat => new CategoryCount(
                    cat,
                    rowLookup.TryGetValue(cat, out var count) ? count : 0))
                .ToList();

            var totalArticles = rows.Sum(r => r.Count);
            var latestPublishedAt = rows
                .Where(r => r.LatestPublishedAt.HasValue)
                .Select(r => r.LatestPublishedAt!.Value)
                .DefaultIfEmpty()
                .Max();

            return new SystemHealthSnapshot(
                IsHealthy: true,
                StorageMode: "Azure Cosmos DB",
                QueryLatencyMs: sw.ElapsedMilliseconds,
                TotalArticles: totalArticles,
                LatestArticlePublishedAt: totalArticles > 0 ? latestPublishedAt : null,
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
                StorageMode: "Azure Cosmos DB",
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

    internal sealed record CategoryAggregateRow(
        string? Category,
        int Count,
        DateTimeOffset? LatestPublishedAt);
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
