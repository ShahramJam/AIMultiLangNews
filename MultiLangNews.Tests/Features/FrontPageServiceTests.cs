using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MultiLangNews.Features.FrontPage;
using MultiLangNews.Tests.TestHelpers;
using Xunit;

namespace MultiLangNews.Tests.Features.FrontPage;

public sealed class FrontPageServiceTests
{
    [Fact]
    public async Task GetLatestHeadlinesAsync_WithoutCategory_DoesNotSetPartitionKey()
    {
        var dto = new FrontPageArticleDto(
            "1",
            "world",
            DateTimeOffset.UtcNow,
            "https://img.test/hero.jpg",
            new Dictionary<string, FrontPageEditionDto?>
            {
                ["en"] = new("World Headline", "Summary", "world-headline")
            });

        var container = new FakeArticlesContainer<FrontPageArticleDto>([dto]);
        var sut = new FrontPageService(container);

        var results = await sut.GetLatestHeadlinesAsync(category: null, limit: 30, ct: TestContext.Current.CancellationToken);

        Assert.Single(results);
        Assert.Null(container.LastRequestOptions?.PartitionKey);
        Assert.Equal(30, container.LastRequestOptions?.MaxItemCount);
        Assert.DoesNotContain("WHERE c.category = @category", container.LastQuery!.QueryText);
    }

    [Fact]
    public async Task GetLatestHeadlinesAsync_WithCategory_ScopesQueryToPartitionKey()
    {
        var container = new FakeArticlesContainer<FrontPageArticleDto>([]);
        var sut = new FrontPageService(container);

        await sut.GetLatestHeadlinesAsync(category: "Technology", limit: 15, ct: TestContext.Current.CancellationToken);

        Assert.Equal("technology", container.LastRequestOptions?.PartitionKey?.ToString().Trim('[', ']', '"'));
        Assert.Contains("WHERE c.category = @category", container.LastQuery!.QueryText);
    }

    [Fact]
    public void GetEditionOrFallback_FallsBackToEnglish_WhenRequestedLanguageMissing()
    {
        var dto = new FrontPageArticleDto(
            "1",
            "world",
            DateTimeOffset.UtcNow,
            null,
            new Dictionary<string, FrontPageEditionDto?>
            {
                ["en"] = new("English Title", "English Summary", "english-title"),
                ["fa"] = null
            });

        var edition = dto.GetEditionOrFallback("fa");

        Assert.Equal("English Title", edition.Title);
        Assert.Equal("english-title", edition.Slug);
    }
}
