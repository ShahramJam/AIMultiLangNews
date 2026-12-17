using Microsoft.Azure.Cosmos;
using MultiLangNews.Common.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Features.RelatedArticles;

public sealed class RelatedArticlesService(Container articlesContainer)
{
    public async Task<IReadOnlyList<NewsArticle>> GetRelatedAsync(
        string category,
        string excludeArticleId,
        int count = 3,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(category))
            return [];

        var normalizedCat = category.Trim().ToLowerInvariant();
        var query = new QueryDefinition(
            "SELECT TOP @count * FROM c WHERE c.category = @category AND c.id != @excludeId ORDER BY c.publishedAt DESC")
            .WithParameter("@count", count)
            .WithParameter("@category", normalizedCat)
            .WithParameter("@excludeId", excludeArticleId);

        var options = new QueryRequestOptions
        {
            PartitionKey = new PartitionKey(normalizedCat),
            MaxItemCount = count
        };

        var results = new List<NewsArticle>(count);
        using var iterator = articlesContainer.GetItemQueryIterator<NewsArticle>(query, requestOptions: options);
        while (iterator.HasMoreResults && !ct.IsCancellationRequested)
        {
            var page = await iterator.ReadNextAsync(ct);
            results.AddRange(page);
        }

        return results;
    }
}

