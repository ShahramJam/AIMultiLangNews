using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Localization.Routing;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MultiLangNews.Common.Data;
using MultiLangNews.Components;
using MultiLangNews.Features.AiIngestion;
using MultiLangNews.Features.CategoryPagination;
using MultiLangNews.Features.HealthDashboard;
using MultiLangNews.Features.RelatedArticles;
using MultiLangNews.Features.RssOutput;
using MultiLangNews.Features.Search;
using MultiLangNews.Features.SeoSitemap;
using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace MultiLangNews
{
    public partial class Program
    {
        private static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // 1. Blazor Web App (Static SSR by default for SEO + optional Interactive islands)
            builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents();


            // 2. Azure Cosmos DB Client (with automatic In-Memory fallback for local UI preview)
            var cosmosConnString = builder.Configuration.GetConnectionString("CosmosDb");

            //var hasValidCosmosConfig = !string.IsNullOrWhiteSpace(cosmosConnString)
            //    && cosmosConnString.Contains("AccountEndpoint=", StringComparison.OrdinalIgnoreCase)
            //    && cosmosConnString.Contains("AccountKey=", StringComparison.OrdinalIgnoreCase)
            //    && !cosmosConnString.Contains("YOUR-ACCOUNT", StringComparison.OrdinalIgnoreCase)
            //    && !cosmosConnString.Contains("YOUR-KEY", StringComparison.OrdinalIgnoreCase);

            //if (hasValidCosmosConfig)
            //{
            builder.Services.AddSingleton(_ =>
            {
                var isLocalEmulator = cosmosConnString!.Contains("localhost:8081", StringComparison.OrdinalIgnoreCase);

                var options = new CosmosClientOptions
                {
                    ConnectionMode = isLocalEmulator ? ConnectionMode.Gateway : ConnectionMode.Direct,
                    UseSystemTextJsonSerializerWithOptions = new JsonSerializerOptions
                    {
                        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                    }
                };

                if (isLocalEmulator && builder.Environment.IsDevelopment())
                {
                    options.HttpClientFactory = () => new HttpClient(new HttpClientHandler
                    {
                        ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
                    });
                }

                return new CosmosClient(cosmosConnString, options);
            });

            builder.Services.AddSingleton<INewsRepository, CosmosNewsRepository>();
            //  }



            // 3. Multi-Language Localization (English, fa-Latn, Persian)
            var supportedCultures = new[] { new CultureInfo("en"), new CultureInfo("fa"), new CultureInfo("fa-Latn") };


            builder.Services.Configure<RequestLocalizationOptions>(options =>
            {
                options.DefaultRequestCulture = new RequestCulture("en");
                options.SupportedCultures = supportedCultures;
                options.SupportedUICultures = supportedCultures;

                // Reads /{lang}/... from the URL route first
                options.RequestCultureProviders.Insert(0, new RouteDataRequestCultureProvider
                {
                    RouteDataStringKey = "lang",
                    UIRouteDataStringKey = "lang"
                });
            });

            // 4. Output Caching varied by language, category, and slug
            builder.Services.AddOutputCache(options =>
            {
                options.AddBasePolicy(policy => policy.Expire(TimeSpan.FromMinutes(5)));

                options.AddPolicy("NewsEdition", policy => policy
                .Expire(TimeSpan.FromMinutes(10))
                .SetVaryByRouteValue(["lang", "category", "slug"])
                .SetVaryByQuery(["token"]).Tag("news-all"));

            });

            // 5.HttpClients & Automated Google Gemini News Worker
            builder.Services.AddHttpClient("RssClient", client =>
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("MultiLangNewsBot/1.0");
                client.Timeout = TimeSpan.FromSeconds(15);
            });

            builder.Services.AddHttpClient("GeminiClient", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(45);
            });

            builder.Services.AddSingleton<GeminiNewsWorker>();
            builder.Services.AddHostedService(sp => sp.GetRequiredService<GeminiNewsWorker>());

            builder.Services.AddScoped<SearchService>();
            builder.Services.AddScoped<RelatedArticlesService>();
            builder.Services.AddScoped<CategoryPaginationService>();
            builder.Services.AddScoped<HealthDashboardService>();


            var app = builder.Build();

            // Initialize Cosmos DB container on startup
            using (var scope = app.Services.CreateScope())
            {
                var repo = scope.ServiceProvider.GetRequiredService<INewsRepository>();
                await repo.InitializeAsync();
                await NewsSeeder.SeedAsync(repo);
            }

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

            // Redirect root "/" to default English edition "/en"
            app.MapGet("/", () => Results.Redirect("/en"));

            app.MapRazorComponents<App>().AddInteractiveServerRenderMode().WithStaticAssets();
            app.MapSeoSitemapEndpoints();
            app.MapRssOutputEndpoints();

            app.Run();
        }
    }
}