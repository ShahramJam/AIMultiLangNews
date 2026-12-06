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

namespace MultiLangNews.Features.Search;

public sealed class SearchService(
    INewsRepository repo,
    IServiceProvider services,
    IConfiguration config)
{
    public async Task<IReadOnlyList<NewsArticle>> SearchAsync(
        string lang,
        string? queryText,
        string? category = null,
        int limit = 20,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(queryText))
            return [];

        var term = queryText.Trim();
        var normalizedLang = lang.ToLowerInvariant();
        var safeLang = normalizedLang is "en" or "fa" or "fa-latn" ? normalizedLang : "en";
        var normalizedCat = string.IsNullOrWhiteSpace(category) ? null : category.Trim().ToLowerInvariant();

        var cosmosClient = services.GetService<CosmosClient>();
        if (cosmosClient is not null)
        {
            var dbName = config["CosmosDb:DatabaseName"] ?? "NewsDb";
            var containerName = config["CosmosDb:ContainerName"] ?? "Articles";
            var container = cosmosClient.GetContainer(dbName, containerName);

            var whereClause = normalizedCat is null
                ? $"CONTAINS(c.editions[\"{safeLang}\"].title, @term, true) OR CONTAINS(c.editions[\"{safeLang}\"].summary, @term, true)"
                : $"c.category = @category AND (CONTAINS(c.editions[\"{safeLang}\"].title, @term, true) OR CONTAINS(c.editions[\"{safeLang}\"].summary, @term, true))";

            var sql = $"SELECT TOP @limit * FROM c WHERE {whereClause} ORDER BY c.publishedAt DESC";
            var queryDef = new QueryDefinition(sql)
                .WithParameter("@limit", limit)
                .WithParameter("@term", term);

            var requestOptions = new QueryRequestOptions { MaxItemCount = limit };
            if (normalizedCat is not null)
            {
                queryDef = queryDef.WithParameter("@category", normalizedCat);
                requestOptions.PartitionKey = new PartitionKey(normalizedCat);
            }

            var results = new List<NewsArticle>();
            using var iterator = container.GetItemQueryIterator<NewsArticle>(queryDef, requestOptions: requestOptions);
            while (iterator.HasMoreResults && !ct.IsCancellationRequested)
            {
                var page = await iterator.ReadNextAsync(ct);
                results.AddRange(page);
            }

            return results;
        }

        var fallbackArticles = await repo.GetLatestAsync(normalizedCat, limit: 100, ct: ct);
        return fallbackArticles
            .Where(a =>
            {
                var ed = a.GetEditionOrFallback(safeLang);
                return ed.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || ed.Summary.Contains(term, StringComparison.OrdinalIgnoreCase);
            })
            .Take(limit)
            .ToList();
    }
}
