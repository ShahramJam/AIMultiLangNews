using System;
using System.Threading.Tasks;
using MultiLangNews.Common.Models;
using MultiLangNews.Features.CategoryPagination;
using MultiLangNews.Tests.TestHelpers;
using Xunit;

namespace MultiLangNews.Tests.Features.CategoryPagination;

public sealed class CategoryPaginationServiceTests
{
    [Fact]
    public async Task GetPageAsync_NormalizesCategory_SetsPartitionKey_AndReturnsContinuationToken()
    {
        var articles = new[]
        {
            new NewsArticle { Id = "sci-1", Category = "science", PublishedAt = DateTimeOffset.UtcNow }
        };
        var container = new FakeArticlesContainer<NewsArticle>(articles, nextContinuationToken: "page-2-token");
        var sut = new CategoryPaginationService(container);

        var result = await sut.GetPageAsync("  Science ", continuationToken: null, pageSize: 12, ct: TestContext.Current.CancellationToken);

        var item = Assert.Single(result.Items);
        Assert.Equal("sci-1", item.Id);
        Assert.Equal("page-2-token", result.NextContinuationToken);
        Assert.Equal("science", container.LastRequestOptions?.PartitionKey?.ToString().Trim('[', ']', '"'));
        Assert.Equal(12, container.LastRequestOptions?.MaxItemCount);
    }
}
