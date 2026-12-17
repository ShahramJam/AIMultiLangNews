using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using MultiLangNews.Common.Localization;
using MultiLangNews.Features.HealthDashboard;
using MultiLangNews.Tests.TestHelpers;
using Xunit;

namespace MultiLangNews.Tests.Features.HealthDashboard;

public sealed class HealthDashboardServiceTests
{
    [Fact]
    public async Task GetSnapshotAsync_AggregatesCategoryCountsAndLatestTimestamp()
    {
        var latestTech = new DateTimeOffset(2026, 12, 17, 14, 30, 0, TimeSpan.Zero);
        var olderWorld = new DateTimeOffset(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

        var rows = new[]
        {
            new HealthDashboardService.CategoryAggregateRow("technology", 5, latestTech),
            new HealthDashboardService.CategoryAggregateRow("world", 3, olderWorld)
        };

        var container = new FakeArticlesContainer<HealthDashboardService.CategoryAggregateRow>(rows);

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Gemini:ApiKey"] = "test-key",
                ["Gemini:Model"] = "gemini-3.6-flash",
                ["Gemini:IntervalMinutes"] = "15",
                ["NewsFeeds:0:Category"] = "world",
                ["NewsFeeds:1:Category"] = "technology"
            })
            .Build();

        var sut = new HealthDashboardService(container, config);

        var snapshot = await sut.GetSnapshotAsync(TestContext.Current.CancellationToken);

        Assert.True(snapshot.IsHealthy, snapshot.ErrorMessage);
        Assert.Equal(8, snapshot.TotalArticles);
        Assert.Equal((DateTimeOffset?)latestTech, snapshot.LatestArticlePublishedAt);
        Assert.True(snapshot.IsGeminiConfigured);
        Assert.Equal("gemini-3.6-flash", snapshot.GeminiModel);
        Assert.Equal(2, snapshot.ConfiguredFeedCount);
        Assert.Equal(15, snapshot.SyncIntervalMinutes);

        var techCount = snapshot.CategoryCounts.Single(c => c.Category == "technology").Count;
        var worldCount = snapshot.CategoryCounts.Single(c => c.Category == "world").Count;
        var unseededCategory = EditorialLabels.Categories.First(c => c is not ("technology" or "world"));
        var unseededCount = snapshot.CategoryCounts.Single(c => c.Category == unseededCategory).Count;

        Assert.Equal(5, techCount);
        Assert.Equal(3, worldCount);
        Assert.Equal(0, unseededCount);
    }

    [Fact]
    public async Task GetSnapshotAsync_ReturnsUnhealthySnapshot_WhenCosmosThrows()
    {
        var container = new FakeArticlesContainer<HealthDashboardService.CategoryAggregateRow>(
            (_, _) => throw new InvalidOperationException("Cosmos connection failed"));

        var config = new ConfigurationBuilder().Build();
        var sut = new HealthDashboardService(container, config);

        var snapshot = await sut.GetSnapshotAsync(TestContext.Current.CancellationToken);

        Assert.False(snapshot.IsHealthy);
        Assert.Equal(0, snapshot.TotalArticles);
        Assert.Null(snapshot.LatestArticlePublishedAt);
        Assert.False(snapshot.IsGeminiConfigured);
        Assert.Contains("Cosmos connection failed", snapshot.ErrorMessage);
    }
}
