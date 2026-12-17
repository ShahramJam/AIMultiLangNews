using Microsoft.Azure.Cosmos;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Features.FrontPage;

public sealed class FrontPageService(Container articlesContainer)
{
    public async Task<IReadOnlyList<FrontPageArticleDto>> GetLatestHeadlinesAsync(
        string? category = null,
        int limit = 30,
        CancellationToken ct = default)
    {
        var hasCategory = !string.IsNullOrWhiteSpace(category);
        var normalizedCat = hasCategory ? category!.Trim().ToLowerInvariant() : null;
        var whereClause = hasCategory ? "WHERE c.category = @category" : string.Empty;

        var sql = $$"""
            SELECT TOP @limit
                c.id AS id,
                c.category AS category,
                c.publishedAt AS publishedAt,
                c.imageUrl AS imageUrl,
                {
                    "en": { "title": c.editions["en"].title, "summary": c.editions["en"].summary, "slug": c.editions["en"].slug },
                    "fa": { "title": c.editions["fa"].title, "summary": c.editions["fa"].summary, "slug": c.editions["fa"].slug },
                    "fa-latn": { "title": c.editions["fa-latn"].title, "summary": c.editions["fa-latn"].summary, "slug": c.editions["fa-latn"].slug }
                } AS editions
            FROM c
            {{whereClause}}
            ORDER BY c.publishedAt DESC
            """;


        var query = new QueryDefinition(sql).WithParameter("@limit", limit);
        var options = new QueryRequestOptions { MaxItemCount = limit };

        if (hasCategory)
        {
            query = query.WithParameter("@category", normalizedCat);
            options.PartitionKey = new PartitionKey(normalizedCat!);
        }

        var results = new List<FrontPageArticleDto>(limit);
        using var iterator = articlesContainer.GetItemQueryIterator<FrontPageArticleDto>(query, requestOptions: options);
        while (iterator.HasMoreResults && !ct.IsCancellationRequested)
        {
            var page = await iterator.ReadNextAsync(ct);
            results.AddRange(page);
        }

        return results;
    }
}

public sealed record FrontPageEditionDto(string? Title, string? Summary, string? Slug);

public sealed record FrontPageArticleDto(
    string Id,
    string Category,
    DateTimeOffset PublishedAt,
    string? ImageUrl,
    Dictionary<string, FrontPageEditionDto?>? Editions)
{
    public FrontPageEditionDto GetEditionOrFallback(string lang)
    {
        if (Editions is not null)
        {
            if (Editions.TryGetValue(lang, out var match) && !string.IsNullOrWhiteSpace(match?.Title))
                return match;

            if (Editions.TryGetValue("en", out var fallback) && fallback is not null)
                return fallback;
        }

        return new FrontPageEditionDto("Untitled", string.Empty, Id);
    }
}
