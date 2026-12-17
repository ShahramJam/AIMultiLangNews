using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MultiLangNews.Common.Caching;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Localization;
using MultiLangNews.Components;
using MultiLangNews.Features.AiIngestion;
using MultiLangNews.Features.CategoryPagination;
using MultiLangNews.Features.FrontPage;
using MultiLangNews.Features.HealthDashboard;
using MultiLangNews.Features.RelatedArticles;
using MultiLangNews.Features.RssOutput;
using MultiLangNews.Features.Search;
using MultiLangNews.Features.SeoSitemap;
using System.Threading.Tasks;

namespace MultiLangNews;

public partial class Program
{
    private static async Task Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // UI & Infrastructure
        builder.Services.AddRazorComponents()
            .AddInteractiveServerComponents();

        builder.Services
            .AddCosmosData(builder.Configuration, builder.Environment)
            .AddNewsLocalization()
            .AddNewsOutputCache();

        // Vertical Feature Slices
        builder.Services
            .AddAiIngestion(builder.Configuration)
            .AddFrontPage()
            .AddSearch()
            .AddRelatedArticles()
            .AddCategoryPagination()
            .AddHealthDashboard();

        var app = builder.Build();

        await app.InitializeCosmosAsync();

        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/Error", createScopeForErrors: true);
            app.UseHsts();
        }

        app.UseHttpsRedirection();
        app.MapStaticAssets();
        app.UseRequestLocalization();
        app.UseOutputCache();
        app.UseAntiforgery();

        app.MapGet("/", () => Results.Redirect("/en"));
        app.MapRazorComponents<App>()
            .AddInteractiveServerRenderMode()
            .WithStaticAssets();

        app.MapSeoSitemapEndpoints();
        app.MapRssOutputEndpoints();

        await app.RunAsync();
    }
}
