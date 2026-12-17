using System;
using System.Threading.Tasks;
using MultiLangNews.Common.Models;
using MultiLangNews.Features.RelatedArticles;
using MultiLangNews.Tests.TestHelpers;
using Xunit;

namespace MultiLangNews.Tests.Features.RelatedArticles;

public sealed class RelatedArticlesServiceTests
{
    [Fact]
    public async Task GetRelatedAsync_ReturnsEmpty_WhenCategoryIsBlank()
    {
        var container = new FakeArticlesContainer<NewsArticle>([]);
        var sut = new RelatedArticlesService(container);

        var results = await sut.GetRelatedAsync("   ", "article-1", ct: TestContext.Current.CancellationToken);

        Assert.Empty(results);
        Assert.Null(container.LastQuery);
    }

    [Fact]
    public async Task GetRelatedAsync_ExcludesCurrentArticle_AndScopesToPartitionKey()
    {
        var related = new NewsArticle { Id = "article-2", Category = "culture", PublishedAt = DateTimeOffset.UtcNow };
        var container = new FakeArticlesContainer<NewsArticle>([related]);
        var sut = new RelatedArticlesService(container);

        var results = await sut.GetRelatedAsync("Culture", excludeArticleId: "article-1", count: 3, ct: TestContext.Current.CancellationToken);

        var single = Assert.Single(results);
        Assert.Equal("article-2", single.Id);
        Assert.Equal("culture", container.LastRequestOptions?.PartitionKey?.ToString().Trim('[', ']', '"'));
        Assert.Contains("c.id != @excludeId", container.LastQuery!.QueryText);
    }
}
