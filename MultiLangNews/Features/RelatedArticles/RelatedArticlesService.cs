using MultiLangNews.Common.Data;
using MultiLangNews.Common.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Features.RelatedArticles;

public sealed class RelatedArticlesService(INewsRepository repo)
{
    public async Task<IReadOnlyList<NewsArticle>> GetRelatedAsync(
        string category,
        string excludeArticleId,
        int count = 3,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(category))
            return [];

        var recentInCategory = await repo.GetLatestAsync(category.ToLowerInvariant(), limit: count + 2, ct: ct);

        return recentInCategory
            .Where(a => !string.Equals(a.Id, excludeArticleId, StringComparison.OrdinalIgnoreCase))
            .Take(count)
            .ToList();
    }
}
