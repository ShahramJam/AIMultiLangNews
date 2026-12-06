//using MultiLangNews.Models;
//using System;
//using System.Collections.Concurrent;
//using System.Collections.Generic;
//using System.Linq;
//using System.Threading.Tasks;

//namespace MultiLangNews.Data;

//public sealed class InMemoryNewsRepository : INewsRepository
//{
//    private readonly ConcurrentDictionary<string, NewsArticle> _store = new();

//    public Task InitializeAsync() => Task.CompletedTask;

//    public Task<bool> ExistsBySourceHashAsync(string sourceUrlHash) =>
//        Task.FromResult(_store.Values.Any(a => a.SourceUrlHash == sourceUrlHash));

//    public Task UpsertArticleAsync(NewsArticle article)
//    {
//        _store[article.Id] = article;
//        return Task.CompletedTask;
//    }

//    public Task<IReadOnlyList<NewsArticle>> GetLatestAsync(string? category = null, int limit = 20)
//    {
//        var query = _store.Values.AsEnumerable();

//        if (!string.IsNullOrWhiteSpace(category))
//        {
//            query = query.Where(a => a.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
//        }

//        IReadOnlyList<NewsArticle> results = query
//            .OrderByDescending(a => a.PublishedAt)
//            .Take(limit)
//            .ToList();

//        return Task.FromResult(results);
//    }

//    public Task<NewsArticle?> GetBySlugAsync(string category, string lang, string slug)
//    {
//        var safeLang = lang is "en" or "sv" or "fa" ? lang : "en";

//        var match = _store.Values.FirstOrDefault(a =>
//            a.Category.Equals(category, StringComparison.OrdinalIgnoreCase) &&
//            a.Editions.TryGetValue(safeLang, out var ed) &&
//            ed.Slug.Equals(slug, StringComparison.OrdinalIgnoreCase));

//        return Task.FromResult(match);
//    }
//}
