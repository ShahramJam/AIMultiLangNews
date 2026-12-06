using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace MultiLangNews.Common.Models;

public sealed record NewsArticle
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = Guid.NewGuid().ToString();

    // Partition Key (/category): "world", "politics", "science", "technology", "local", "health"
    [JsonPropertyName("category")]
    public string Category { get; init; } = "world";

    // SHA-256 hash of source URL to prevent duplicate AI rewrites
    [JsonPropertyName("sourceUrlHash")]
    public string SourceUrlHash { get; init; } = string.Empty;

    [JsonPropertyName("sourceName")]
    public string SourceName { get; init; } = string.Empty;

    [JsonPropertyName("publishedAt")]
    public DateTimeOffset PublishedAt { get; init; } = DateTimeOffset.UtcNow;

    [JsonPropertyName("imageUrl")]
    public string? ImageUrl { get; init; }

    // Keyed by ISO 639-1 code: "en", "sv", "fa"
    [JsonPropertyName("editions")]
    public Dictionary<string, LocalizedEdition> Editions { get; init; } = new();


    public LocalizedEdition GetEditionOrFallback(string lang) =>
        Editions.TryGetValue(lang.ToLowerInvariant(), out var edition) ? edition : Editions["en"];

}

public sealed record LocalizedEdition(
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("bodyMarkdown")] string BodyMarkdown,
    [property: JsonPropertyName("slug")] string Slug
);
