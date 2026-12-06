using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using MultiLangNews.Common.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace MultiLangNews.Common.Data;

public sealed class CosmosNewsRepository : INewsRepository
{
    private readonly CosmosClient _client;
    private readonly string _databaseName;
    private readonly string _containerName;
    private Container? _container;

    public CosmosNewsRepository(CosmosClient client, IConfiguration config)
    {
        _client = client;
        _databaseName = config["CosmosDb:DatabaseName"] ?? "NewsDb";
        _containerName = config["CosmosDb:ContainerName"] ?? "Articles";
    }

    private Container Container => _container
        ?? throw new InvalidOperationException("Cosmos DB container has not been initialized.");

    public async Task InitializeAsync()
    {
        var dbResponse = await _client.CreateDatabaseIfNotExistsAsync(
            _databaseName,
            ThroughputProperties.CreateManualThroughput(1000));

        var containerProperties = new ContainerProperties(_containerName, "/category");
        var containerResponse = await dbResponse.Database.CreateContainerIfNotExistsAsync(containerProperties);
        _container = containerResponse.Container;
    }

    public async Task<bool> ExistsBySourceHashAsync(string sourceUrlHash)
    {
        var query = new QueryDefinition("SELECT VALUE COUNT(1) FROM c WHERE c.sourceUrlHash = @hash")
            .WithParameter("@hash", sourceUrlHash);

        using var iterator = Container.GetItemQueryIterator<int>(query);
        if (iterator.HasMoreResults)
        {
            var response = await iterator.ReadNextAsync();
            return response.FirstOrDefault() > 0;
        }
        return false;
    }

    public async Task UpsertArticleAsync(NewsArticle article)
    {
        await Container.UpsertItemAsync(article, new PartitionKey(article.Category));
    }

    public async Task<IReadOnlyList<NewsArticle>> GetLatestAsync(string? category = null, int limit = 20)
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
            var page = await iterator.ReadNextAsync();
            results.AddRange(page);
        }
        return results;
    }

    public async Task<NewsArticle?> GetBySlugAsync(string category, string lang, string slug)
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
            var page = await iterator.ReadNextAsync();
            return page.FirstOrDefault();
        }
        return null;
    }
}
