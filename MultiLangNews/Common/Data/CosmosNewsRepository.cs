using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using MultiLangNews.Common.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Common.Data;

public sealed class CosmosNewsRepository(CosmosClient client, IConfiguration config) : INewsRepository
{
    private readonly string _databaseName = config["CosmosDb:DatabaseName"] ?? "NewsDb";
    private readonly string _containerName = config["CosmosDb:ContainerName"] ?? "Articles";
    private Container? _container;

    private Container Container => _container
        ?? throw new InvalidOperationException("Cosmos DB container has not been initialized.");

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        var dbResponse = await client.CreateDatabaseIfNotExistsAsync(
            _databaseName,
            ThroughputProperties.CreateManualThroughput(1000),
            cancellationToken: ct);

        var containerProperties = new ContainerProperties(_containerName, "/category");
        var containerResponse = await dbResponse.Database.CreateContainerIfNotExistsAsync(
            containerProperties,
            cancellationToken: ct);

        _container = containerResponse.Container;
    }

    public async Task<bool> ExistsBySourceHashAsync(string sourceUrlHash, CancellationToken ct = default)
    {
        var query = new QueryDefinition("SELECT VALUE COUNT(1) FROM c WHERE c.sourceUrlHash = @hash")
            .WithParameter("@hash", sourceUrlHash);

        using var iterator = Container.GetItemQueryIterator<int>(query);
        if (iterator.HasMoreResults)
        {
            var response = await iterator.ReadNextAsync(ct);
            return response.FirstOrDefault() > 0;
        }
        return false;
    }

    public async Task UpsertArticleAsync(NewsArticle article, CancellationToken ct = default)
    {
        await Container.UpsertItemAsync(article, new PartitionKey(article.Category), cancellationToken: ct);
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
            query = query.WithParameter("@category", category.ToLowerInvariant());
            // Single-partition query saves significant RUs
            requestOptions.PartitionKey = new PartitionKey(category.ToLowerInvariant());
        }

        var results = new List<NewsArticle>();
        using var iterator = Container.GetItemQueryIterator<NewsArticle>(query, requestOptions: requestOptions);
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

        var query = new QueryDefinition(
            $"SELECT TOP 1 * FROM c WHERE c.category = @category AND c.editions[\"{safeLang}\"].slug = @slug")
            .WithParameter("@category", category.ToLowerInvariant())
            .WithParameter("@slug", slug);

        var options = new QueryRequestOptions
        {
            PartitionKey = new PartitionKey(category.ToLowerInvariant()),
            MaxItemCount = 1
        };

        using var iterator = Container.GetItemQueryIterator<NewsArticle>(query, requestOptions: options);
        if (iterator.HasMoreResults)
        {
            var page = await iterator.ReadNextAsync(ct);
            return page.FirstOrDefault();
        }
        return null;
    }
}
