using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Azure.Cosmos;
using MultiLangNews.Common.Models;
using MultiLangNews.Features.Search;
using MultiLangNews.Tests.TestHelpers;
using Xunit;

namespace MultiLangNews.Tests.Features.Search;

public sealed class SearchServiceTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SearchAsync_ReturnsEmpty_WhenQueryIsBlank(string query)
    {
        var container = CreateSearchContainer(SeedArticles());
        var sut = new SearchService(container);

        var results = await sut.SearchAsync("en", query, ct: TestContext.Current.CancellationToken);

        Assert.Empty(results);
        Assert.Null(container.LastQuery);
    }

    [Fact]
    public async Task SearchAsync_MatchesEnglishTitle_CaseInsensitively()
    {
        var container = CreateSearchContainer(SeedArticles());
        var sut = new SearchService(container);

        var results = await sut.SearchAsync("en", "stockholm", ct: TestContext.Current.CancellationToken);

        var match = Assert.Single(results);
        Assert.Equal("local", match.Category);
        Assert.Contains("c.editions[\"en\"].title", container.LastQuery!.QueryText);
    }

    [Fact]
    public async Task SearchAsync_MatchesPersianSummary_AndFiltersByCategory()
    {
        var container = CreateSearchContainer(SeedArticles());
        var sut = new SearchService(container);

        var results = await sut.SearchAsync("fa", "هوش مصنوعی", category: "technology", ct: TestContext.Current.CancellationToken);

        var match = Assert.Single(results);
        Assert.Equal("technology", match.Category);
        Assert.Equal("technology", container.LastRequestOptions?.PartitionKey?.ToString().Trim('[', ']', '"'));
        Assert.Contains("c.editions[\"fa\"].summary", container.LastQuery!.QueryText);
    }

    [Fact]
    public async Task SearchAsync_MatchesUniPersEdition_InFaLatn()
    {
        var container = CreateSearchContainer(SeedArticles());
        var sut = new SearchService(container);

        var results = await sut.SearchAsync("fa-latn", "estokholm", ct: TestContext.Current.CancellationToken);

        var match = Assert.Single(results);
        Assert.Equal("local", match.Category);
        Assert.Contains("c.editions[\"fa-latn\"].title", container.LastQuery!.QueryText);
    }

    private static FakeArticlesContainer<NewsArticle> CreateSearchContainer(IReadOnlyList<NewsArticle> items) =>
        new((queryDefinition, _) =>
        {
            var parameters = queryDefinition.GetQueryParameters()
                .ToDictionary(p => p.Name, p => p.Value?.ToString() ?? string.Empty);

            var term = parameters.GetValueOrDefault("@term", string.Empty);
            var category = parameters.GetValueOrDefault("@category", string.Empty);
            var lang = queryDefinition.QueryText.Contains("[\"fa-latn\"]") ? "fa-latn"
                : queryDefinition.QueryText.Contains("[\"fa\"]") ? "fa"
                : "en";

            return items
                .Where(a => string.IsNullOrEmpty(category) || a.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
                .Where(a =>
                    a.Editions.TryGetValue(lang, out var ed) &&
                    (ed.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                     ed.Summary.Contains(term, StringComparison.OrdinalIgnoreCase)));
        });

    private static List<NewsArticle> SeedArticles() =>
    [
        new NewsArticle
        {
            Id = "1",
            Category = "local",
            SourceUrlHash = "hash-1",
            SourceName = "SVT Nyheter",
            PublishedAt = DateTimeOffset.UtcNow,
            Editions = new Dictionary<string, LocalizedEdition>
            {
                ["en"] = new("New Metro Line Opens in Stockholm", "City expands transit network.", "Full body.", "new-metro-line-stockholm"),
                ["fa"] = new("خط جدید مترو در استکهلم افتتاح شد", "شبکه حمل‌ونقل شهری گسترش یافت.", "متن کامل.", "khat-jadid-metro-stockholm"),
                ["fa-latn"] = new("Xat-e jadid-e metro dar Estokholm eftetâh šod", "Šabake-ye haml-o-naql-e šahri gostareš yâft.", "Matn-e kâmel.", "xat-e-jadid-e-metro-dar-estokholm")
            }
        },
        new NewsArticle
        {
            Id = "2",
            Category = "technology",
            SourceUrlHash = "hash-2",
            SourceName = "TechCrunch",
            PublishedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
            Editions = new Dictionary<string, LocalizedEdition>
            {
                ["en"] = new("Breakthrough in Quantum Chips", "Researchers unveil faster processor.", "Full body.", "quantum-chips"),
                ["fa"] = new("دستاورد تازه در تراشه‌های کوانتومی", "پژوهشگران نسل جدید هوش مصنوعی را معرفی کردند.", "متن کامل.", "dastavard-quantum"),
                ["fa-latn"] = new("Dastâvard-e tâze dar tarâšehâ-ye kuântomi", "Pažuhešgarân nasl-e jadid-e huš-e masnu'i râ mo'arrefi kardand.", "Matn-e kâmel.", "dastavard-e-taze-dar-tarasheha")
            }
        }
    ];
}
