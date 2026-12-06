using MultiLangNews.Common.Models;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MultiLangNews.Common.Data;

public interface INewsRepository
{
    Task InitializeAsync();
    Task<bool> ExistsBySourceHashAsync(string sourceUrlHash);
    Task UpsertArticleAsync(NewsArticle article);
    Task<IReadOnlyList<NewsArticle>> GetLatestAsync(string? category = null, int limit = 20);
    Task<NewsArticle?> GetBySlugAsync(string category, string lang, string slug);
}
