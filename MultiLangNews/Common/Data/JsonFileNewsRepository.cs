//using System;
//using System.Collections.Concurrent;
//using System.Collections.Generic;
//using System.IO;
//using System.Linq;
//using System.Text.Encodings.Web;
//using System.Text.Json;
//using System.Text.Json.Serialization;
//using System.Threading;
//using System.Threading.Tasks;
//using Microsoft.Extensions.Configuration;
//using Microsoft.Extensions.Hosting;
//using Microsoft.Extensions.Logging;
//using MultiLangNews.Models;

//namespace MultiLangNews.Data;

//public sealed class JsonFileNewsRepository : INewsRepository
//{
//    private readonly string _filePath;
//    private readonly ILogger<JsonFileNewsRepository> _logger;
//    private readonly ConcurrentDictionary<string, NewsArticle> _store = new();
//    private readonly SemaphoreSlim _fileLock = new(1, 1);

//    private static readonly JsonSerializerOptions JsonOpts = new()
//    {
//        WriteIndented = true,
//        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
//        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
//        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
//    };

//    public JsonFileNewsRepository(
//        IHostEnvironment env,
//        IConfiguration config,
//        ILogger<JsonFileNewsRepository> logger)
//    {
//        _logger = logger;
//        var relativePath = config["LocalStorage:JsonFilePath"] ?? "App_Data/articles.json";
//        _filePath = Path.IsPathRooted(relativePath)
//            ? relativePath
//            : Path.Combine(env.ContentRootPath, relativePath);
//    }

//    public async Task InitializeAsync()
//    {
//        await _fileLock.WaitAsync();
//        try
//        {
//            var dir = Path.GetDirectoryName(_filePath);
//            if (!string.IsNullOrWhiteSpace(dir))
//            {
//                Directory.CreateDirectory(dir);
//            }

//            if (!File.Exists(_filePath))
//            {
//                _logger.LogInformation("Local JSON store initialized at {Path} (empty).", _filePath);
//                return;
//            }

//            var json = await File.ReadAllTextAsync(_filePath);
//            if (string.IsNullOrWhiteSpace(json))
//            {
//                return;
//            }

//            var articles = JsonSerializer.Deserialize<List<NewsArticle>>(json, JsonOpts) ?? [];
//            _store.Clear();
//            foreach (var article in articles)
//            {
//                _store[article.Id] = article;
//            }

//            _logger.LogInformation("Loaded {Count} persisted articles from {Path}.", _store.Count, _filePath);
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "Failed to load local JSON store from {Path}.", _filePath);
//        }
//        finally
//        {
//            _fileLock.Release();
//        }
//    }

//    public Task<bool> ExistsBySourceHashAsync(string sourceUrlHash) =>
//        Task.FromResult(_store.Values.Any(a => a.SourceUrlHash == sourceUrlHash));

//    public async Task UpsertArticleAsync(NewsArticle article)
//    {
//        _store[article.Id] = article;
//        await PersistToDiskAsync();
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

//    private async Task PersistToDiskAsync()
//    {
//        await _fileLock.WaitAsync();
//        try
//        {
//            var dir = Path.GetDirectoryName(_filePath);
//            if (!string.IsNullOrWhiteSpace(dir))
//            {
//                Directory.CreateDirectory(dir);
//            }

//            var ordered = _store.Values
//                .OrderByDescending(a => a.PublishedAt)
//                .ToList();

//            var json = JsonSerializer.Serialize(ordered, JsonOpts);

//            // Atomic write via temp file to prevent corruption if the app stops mid-write
//            var tempPath = _filePath + ".tmp";
//            await File.WriteAllTextAsync(tempPath, json);
//            File.Move(tempPath, _filePath, overwrite: true);
//        }
//        catch (Exception ex)
//        {
//            _logger.LogError(ex, "Failed to persist articles to {Path}.", _filePath);
//        }
//        finally
//        {
//            _fileLock.Release();
//        }
//    }
//}
