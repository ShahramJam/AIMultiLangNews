using Microsoft.Azure.Cosmos;
using MultiLangNews.Common.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Common.Data;

public sealed class CosmosNewsRepository(Container container) : INewsRepository
{
    public async Task<bool> ExistsBySourceHashAsync(string sourceUrlHash, CancellationToken ct = default)
    {
        var query = new QueryDefinition("SELECT VALUE COUNT(1) FROM c WHERE c.sourceUrlHash = @hash")
            .WithParameter("@hash", sourceUrlHash);

        using var iterator = container.GetItemQueryIterator<int>(query);
        if (iterator.HasMoreResults)
        {
            var response = await iterator.ReadNextAsync(ct);
            return response.FirstOrDefault() > 0;
        }
        return false;
    }

    public async Task UpsertArticleAsync(NewsArticle article, CancellationToken ct = default)
    {
        await container.UpsertItemAsync(article, new PartitionKey(article.Category), cancellationToken: ct);
    }

    public async Task<IReadOnlyList<NewsArticle>> GetLatestAsync(string? category = null, int limit = 20, CancellationToken ct = default)
    {
        var sql = string.IsNullOrWhiteSpace(category)
            ? "SELECT TOP @limit * FROM c ORDER BY c.publishedAt DESC"
            : "SELECT TOP @limit * FROM c WHERE c.category = @category ORDER BY c.publishedAt DESC";

        var query = new QueryDefinition(sql).WithParameter("@limit", limit);
        var requestOptions = new QueryRequestOptions { MaxItemCount = limit };

        if (!string.IsNullOrWhiteSpace(category))
        {
            var normalizedCat = category.ToLowerInvariant();
            query = query.WithParameter("@category", normalizedCat);
            requestOptions.PartitionKey = new PartitionKey(normalizedCat);
        }

        var results = new List<NewsArticle>();
        using var iterator = container.GetItemQueryIterator<NewsArticle>(query, requestOptions: requestOptions);
        while (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(ct);
            results.AddRange(page);
        }
        return results;
    }

    public async Task<NewsArticle?> GetBySlugAsync(string category, string lang, string slug, CancellationToken ct = default)
    {
        var normalized = lang.ToLowerInvariant();
        var safeLang = normalized is "en" or "fa" or "fa-latn" ? normalized : "en";
        var normalizedCat = category.ToLowerInvariant();

        var query = new QueryDefinition(
            $"SELECT TOP 1 * FROM c WHERE c.category = @category AND c.editions[\"{safeLang}\"].slug = @slug")
            .WithParameter("@category", normalizedCat)
            .WithParameter("@slug", slug);

        var options = new QueryRequestOptions
        {
            PartitionKey = new PartitionKey(normalizedCat),
            MaxItemCount = 1
        };

        using var iterator = container.GetItemQueryIterator<NewsArticle>(query, requestOptions: options);
        if (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(ct);
            return page.FirstOrDefault();
        }
        return null;
    }
}
