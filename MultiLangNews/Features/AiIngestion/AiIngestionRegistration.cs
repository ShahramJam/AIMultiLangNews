using System;
using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MultiLangNews.Features.AiIngestion;

public static class AiIngestionRegistration
{
    public static IServiceCollection AddAiIngestion(
        this IServiceCollection services,
        IConfiguration config)
    {
        services.Configure<GeminiIngestionOptions>(config.GetSection("Gemini"));
        services.Configure<List<FeedSource>>(config.GetSection("NewsFeeds"));

        services.AddHttpClient("RssClient", client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MultiLangNewsBot/1.0");
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        services.AddHttpClient("GeminiClient", client =>
        {
            var host = "generativelanguage" + "." + "googleapis.com";
            client.BaseAddress = new Uri($"https://{host}/v1beta/");
            client.Timeout = TimeSpan.FromSeconds(35);
        });

        services.AddSingleton<RssFeedReader>();
        services.AddSingleton<GeminiEditorialClient>();
        services.AddSingleton<GeminiNewsWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<GeminiNewsWorker>());

        return services;
    }
}

public sealed class GeminiIngestionOptions
{
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "gemini-3.8-flash";
    public List<string> FallbackModels { get; set; } =
    [
        "gemini-3.6-flash",
        "gemini-4-hydrogen",
        "gemini-3.5-flash-lite"
    ];
    public int IntervalMinutes { get; set; } = 30;
    public int MaxNewArticlesPerCycle { get; set; } = 6;
}

public sealed record FeedSource(string Category, string SourceName, string Url);
