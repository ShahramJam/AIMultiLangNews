using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Models;
using MultiLangNews.Features.Search;

namespace MultiLangNews.Tests.Features.Search;

public sealed class SearchServiceTests
{
    private static SearchService CreateService(FakeNewsRepository repo)
    {
        var config = new ConfigurationBuilder().Build();
        var serviceProvider = new ServiceCollection().BuildServiceProvider();
        return new SearchService(repo, serviceProvider, config);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SearchAsync_ReturnsEmpty_WhenQueryIsBlank(string query)
    {
        var repo = new FakeNewsRepository(SeedArticles());
        var sut = CreateService(repo);

        var results = await sut.SearchAsync("en", query, ct: TestContext.Current.CancellationToken);

        Assert.Empty(results);
    }

    [Fact]
    public async Task SearchAsync_MatchesEnglishTitle_CaseInsensitively()
    {
        var repo = new FakeNewsRepository(SeedArticles());
        var sut = CreateService(repo);

        var results = await sut.SearchAsync("en", "stockholm", ct: TestContext.Current.CancellationToken);

        var match = Assert.Single(results);
        Assert.Equal("local", match.Category);
    }

    [Fact]
    public async Task SearchAsync_MatchesPersianSummary_AndFiltersByCategory()
    {
        var repo = new FakeNewsRepository(SeedArticles());
        var sut = CreateService(repo);

        var results = await sut.SearchAsync("fa", "هوش مصنوعی", category: "technology", ct: TestContext.Current.CancellationToken);

        var match = Assert.Single(results);
        Assert.Equal("technology", match.Category);
    }

    [Fact]
    public async Task SearchAsync_MatchesUniPersEdition_InFaLatn()
    {
        var repo = new FakeNewsRepository(SeedArticles());
        var sut = CreateService(repo);

        var results = await sut.SearchAsync("fa-latn", "estokholm", ct: TestContext.Current.CancellationToken);

        var match = Assert.Single(results);
        Assert.Equal("local", match.Category);
    }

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

    private sealed class FakeNewsRepository(IReadOnlyList<NewsArticle> items) : INewsRepository
    {
        public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task<bool> ExistsBySourceHashAsync(string sourceUrlHash, CancellationToken ct = default) =>
            Task.FromResult(items.Any(a => a.SourceUrlHash == sourceUrlHash));

        public Task UpsertArticleAsync(NewsArticle article, CancellationToken ct = default) => Task.CompletedTask;

        public Task<IReadOnlyList<NewsArticle>> GetLatestAsync(string? category = null, int limit = 20, CancellationToken ct = default)
        {
            IEnumerable<NewsArticle> query = items;
            if (!string.IsNullOrWhiteSpace(category))
            {
                query = query.Where(a => a.Category.Equals(category, StringComparison.OrdinalIgnoreCase));
            }
            return Task.FromResult<IReadOnlyList<NewsArticle>>([.. query.Take(limit)]);
        }

        public Task<NewsArticle?> GetBySlugAsync(string category, string lang, string slug, CancellationToken ct = default) =>
            Task.FromResult<NewsArticle?>(null);
    }
}
