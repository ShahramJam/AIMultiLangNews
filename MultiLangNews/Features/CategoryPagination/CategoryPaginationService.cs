using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Features.CategoryPagination;

public sealed class CategoryPaginationService(
    INewsRepository repo,
    IConfiguration config,
    IServiceProvider serviceProvider)
{
    private readonly string _databaseName = config["CosmosDb:DatabaseName"] ?? "NewsDb";
    private readonly string _containerName = config["CosmosDb:ContainerName"] ?? "Articles";

    public async Task<CategoryPageResult> GetPageAsync(
        string category,
        string? continuationToken = null,
        int pageSize = 12,
        CancellationToken ct = default)
    {
        var normalizedCategory = category.Trim().ToLowerInvariant();
        var cosmosClient = serviceProvider.GetService<CosmosClient>();

        if (cosmosClient is null)
        {
            var all = await repo.GetLatestAsync(normalizedCategory, limit: 100, ct: ct);
            return new CategoryPageResult(all.Take(pageSize).ToList(), NextContinuationToken: null);
        }

        var container = cosmosClient.GetContainer(_databaseName, _containerName);
        var query = new QueryDefinition(
            "SELECT * FROM c WHERE c.category = @category ORDER BY c.publishedAt DESC")
            .WithParameter("@category", normalizedCategory);

        var options = new QueryRequestOptions
        {
            PartitionKey = new PartitionKey(normalizedCategory),
            MaxItemCount = pageSize
        };

        using var iterator = container.GetItemQueryIterator<NewsArticle>(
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
