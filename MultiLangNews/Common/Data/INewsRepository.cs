using MultiLangNews.Common.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MultiLangNews.Common.Data;

public interface INewsRepository
{
    Task InitializeAsync(CancellationToken ct = default);
    Task<bool> ExistsBySourceHashAsync(string sourceUrlHash, CancellationToken ct = default);
    Task UpsertArticleAsync(NewsArticle article, CancellationToken ct = default);
    Task<IReadOnlyList<NewsArticle>> GetLatestAsync(string? category = null, int limit = 20, CancellationToken ct = default);
    Task<NewsArticle?> GetBySlugAsync(string category, string lang, string slug, CancellationToken ct = default);
}
