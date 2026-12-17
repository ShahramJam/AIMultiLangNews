using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.ServiceModel.Syndication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Models;

namespace MultiLangNews.Features.AiIngestion;

public sealed partial class GeminiNewsWorker(
    RssFeedReader feedReader,
    GeminiEditorialClient editorialClient,
    INewsRepository repo,
    IOutputCacheStore cacheStore,
    IOptions<GeminiIngestionOptions> options,
    IOptions<List<FeedSource>> feedOptions,
    ILogger<GeminiNewsWorker> logger) : BackgroundService
{
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);

        var intervalMinutes = Math.Max(1, options.Value.IntervalMinutes);
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));

        do
        {
            try
            {
                await TriggerSyncAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogUnhandledSyncError(ex);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<int> TriggerSyncAsync(CancellationToken ct = default)
    {
        if (!await _syncLock.WaitAsync(0, ct))
        {
            LogSyncAlreadyInProgress();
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
        if (string.IsNullOrWhiteSpace(options.Value.ApiKey))
        {
            LogMissingApiKey();
            return 0;
        }

        var feeds = feedOptions.Value;
        var maxArticles = options.Value.MaxNewArticlesPerCycle;
        var createdCount = 0;

        LogIngestionStarting(feeds.Count);

        var feedQueues = new List<(FeedSource Feed, Queue<SyndicationItem> Items)>();
        foreach (var feed in feeds)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                var items = await feedReader.FetchItemsAsync(feed.Url, ct);
                feedQueues.Add((feed, new Queue<SyndicationItem>(items.Take(6))));
            }
            catch (Exception ex)
            {
                LogFetchFeedError(ex, feed.SourceName, feed.Url);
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
                    if (string.IsNullOrWhiteSpace(rawTitle) || RssFeedReader.IsRoundupTitle(rawTitle))
                        continue;

                    var hash = ComputeSha256(link);
                    if (await repo.ExistsBySourceHashAsync(hash, ct))
                        continue;

                    var rawSummary = RssFeedReader.StripHtml(item.Summary?.Text ?? string.Empty);

                    var editions = await editorialClient.GenerateAllEditionsAsync(
                        feed.Category, feed.SourceName, rawTitle, rawSummary, ct);

                    if (editions is null)
                        break;

                    var imageUrl = await feedReader.ResolveImageUrlAsync(item, link, ct);

                    var article = new NewsArticle
                    {
                        Category = feed.Category.ToLowerInvariant(),
                        SourceUrlHash = hash,
                        SourceName = feed.SourceName,
                        PublishedAt = item.PublishDate != DateTimeOffset.MinValue
                            ? item.PublishDate
                            : DateTimeOffset.UtcNow,
                        ImageUrl = imageUrl,
                        Editions = editions
                    };

                    await repo.UpsertArticleAsync(article, ct);
                    createdCount++;

                    if (logger.IsEnabled(LogLevel.Information))
                    {
                        LogStoryPublished(
                            article.Category,
                            string.IsNullOrWhiteSpace(imageUrl) ? "no image" : "with image",
                            article.Editions["en"].Title);
                    }

                    await Task.Delay(TimeSpan.FromSeconds(4), ct);
                    break;
                }
            }
        }

        LogIngestionComplete(createdCount);
        return createdCount;
    }

    private static string ComputeSha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input.Trim()));
        return Convert.ToHexStringLower(bytes);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "AI sync is already in progress. Skipping duplicate trigger.")]
    private partial void LogSyncAlreadyInProgress();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gemini:ApiKey is not configured. Skipping AI news ingestion cycle.")]
    private partial void LogMissingApiKey();

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting round-robin AI news ingestion across {Count} feeds...")]
    private partial void LogIngestionStarting(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Error fetching feed {Source} ({Url})")]
    private partial void LogFetchFeedError(Exception ex, string source, string url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Published [{Category}] story ({ImageStatus}): {Title}")]
    private partial void LogStoryPublished(string category, string imageStatus, string title);

    [LoggerMessage(Level = LogLevel.Information, Message = "AI ingestion cycle complete. Added {Count} new multi-language articles.")]
    private partial void LogIngestionComplete(int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled error during scheduled AI news ingestion cycle.")]
    private partial void LogUnhandledSyncError(Exception ex);
}
