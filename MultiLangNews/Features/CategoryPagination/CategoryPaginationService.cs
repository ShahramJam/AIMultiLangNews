using Microsoft.Azure.Cosmos;
using MultiLangNews.Common.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Features.CategoryPagination;

public sealed class CategoryPaginationService(Container articlesContainer)
{
    public async Task<CategoryPageResult> GetPageAsync(
        string category,
        string? continuationToken = null,
        int pageSize = 12,
        CancellationToken ct = default)
    {
        var normalizedCategory = category.Trim().ToLowerInvariant();

        var query = new QueryDefinition(
            "SELECT * FROM c WHERE c.category = @category ORDER BY c.publishedAt DESC")
            .WithParameter("@category", normalizedCategory);

        var options = new QueryRequestOptions
        {
            PartitionKey = new PartitionKey(normalizedCategory),
            MaxItemCount = pageSize
        };

        using var iterator = articlesContainer.GetItemQueryIterator<NewsArticle>(
            query,
            continuationToken: string.IsNullOrWhiteSpace(continuationToken) ? null : continuationToken,
            requestOptions: options);

        if (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(ct);
            return new CategoryPageResult(page.ToList(), page.ContinuationToken);
        }

        return new CategoryPageResult([], NextContinuationToken: null);
    }
}

public sealed record CategoryPageResult(
    IReadOnlyList<NewsArticle> Items,
    string? NextContinuationToken);
