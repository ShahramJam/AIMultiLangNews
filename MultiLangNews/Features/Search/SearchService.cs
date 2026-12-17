using Microsoft.Azure.Cosmos;
using MultiLangNews.Common.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Features.Search;

public sealed class SearchService(Container articlesContainer)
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
        using var iterator = articlesContainer.GetItemQueryIterator<NewsArticle>(queryDef, requestOptions: requestOptions);
        while (iterator.HasMoreResults && !ct.IsCancellationRequested)
        {
            var page = await iterator.ReadNextAsync(ct);
            results.AddRange(page);
        }

        return results;
    }
}
