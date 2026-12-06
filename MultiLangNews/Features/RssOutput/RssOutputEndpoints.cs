using Markdig;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Localization;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.ServiceModel.Syndication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace MultiLangNews.Features.RssOutput;

public static class RssOutputEndpoints
{
    private static readonly MarkdownPipeline SafePipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .Build();

    public static IEndpointRouteBuilder MapRssOutputEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/{lang}/rss.xml", (
            string lang,
            HttpRequest req,
            INewsRepository repo,
            CancellationToken ct) =>
            BuildFeedResultAsync(lang, category: null, req, repo, ct))
            .CacheOutput(policy => policy
                .Expire(TimeSpan.FromMinutes(10))
                .SetVaryByRouteValue(["lang"])
                .Tag("news-all"));

        endpoints.MapGet("/{lang}/{category}/rss.xml", (
            string lang,
            string category,
            HttpRequest req,
            INewsRepository repo,
            CancellationToken ct) =>
            BuildFeedResultAsync(lang, category, req, repo, ct))
            .CacheOutput(policy => policy
                .Expire(TimeSpan.FromMinutes(10))
                .SetVaryByRouteValue(["lang", "category"])
                .Tag("news-all"));

        return endpoints;
    }

    private static async Task<IResult> BuildFeedResultAsync(
        string lang,
        string? category,
        HttpRequest req,
        INewsRepository repo,
        CancellationToken ct)
    {
        var normalizedLang = lang.ToLowerInvariant();
        if (normalizedLang is not ("en" or "fa" or "fa-latn"))
            return Results.NotFound();

        string? normalizedCat = null;
        if (!string.IsNullOrWhiteSpace(category))
        {
            normalizedCat = category.ToLowerInvariant();
            if (!EditorialLabels.Categories.Contains(normalizedCat))
                return Results.NotFound();
        }

        var baseUrl = $"{req.Scheme}://{req.Host}";
        var articles = await repo.GetLatestAsync(normalizedCat, limit: 30, ct: ct);

        var feedTitle = normalizedLang switch
        {
            "fa" => normalizedCat is null
                ? "اخبار چندزبانه — تازه‌ترین خبرها"
                : $"اخبار چندزبانه — {EditorialLabels.GetCategoryLabel("fa", normalizedCat)}",
            "fa-latn" => normalizedCat is null
                ? "Axbâr-e Čandzabâne — Tâzetarin xabarhâ"
                : $"Axbâr-e Čandzabâne — {EditorialLabels.GetCategoryLabel("fa-latn", normalizedCat)}",
            _ => normalizedCat is null
                ? "MultiLang AI News — Latest Headlines"
                : $"MultiLang AI News — {EditorialLabels.GetCategoryLabel("en", normalizedCat)}"
        };

        var feedLink = normalizedCat is null
            ? $"{baseUrl}/{normalizedLang}"
            : $"{baseUrl}/{normalizedLang}/{normalizedCat}";

        var feed = new SyndicationFeed(
            title: feedTitle,
            description: feedTitle,
            feedAlternateLink: new Uri(feedLink),
            id: feedLink,
            lastUpdatedTime: articles.FirstOrDefault()?.PublishedAt ?? DateTimeOffset.UtcNow)
        {
            Language = normalizedLang
        };

        var syndicationItems = new List<SyndicationItem>(articles.Count);

        foreach (var article in articles)
        {
            var edition = article.GetEditionOrFallback(normalizedLang);
            var articleUrl = $"{baseUrl}/{normalizedLang}/{article.Category}/{Uri.EscapeDataString(edition.Slug)}";
            var htmlBody = Markdown.ToHtml(edition.BodyMarkdown, SafePipeline);

            var item = new SyndicationItem(
                title: edition.Title,
                content: SyndicationContent.CreateHtmlContent(htmlBody),
                itemAlternateLink: new Uri(articleUrl),
                id: $"{article.Id}-{normalizedLang}",
                lastUpdatedTime: article.PublishedAt)
            {
                PublishDate = article.PublishedAt,
                Summary = SyndicationContent.CreatePlaintextContent(edition.Summary)
            };

            item.Categories.Add(new SyndicationCategory(
                EditorialLabels.GetCategoryLabel(normalizedLang, article.Category)));

            if (!string.IsNullOrWhiteSpace(article.ImageUrl) &&
                Uri.TryCreate(article.ImageUrl, UriKind.Absolute, out var imgUri))
            {
                item.Links.Add(SyndicationLink.CreateMediaEnclosureLink(imgUri, "image/jpeg", 0));
            }

            syndicationItems.Add(item);
        }

        feed.Items = syndicationItems;

        await using var stream = new MemoryStream();
        var xmlSettings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            Async = true
        };

        await using (var writer = XmlWriter.Create(stream, xmlSettings))
        {
            var formatter = new Rss20FeedFormatter(feed, serializeExtensionsAsAtom: false);
            formatter.WriteTo(writer);
            await writer.FlushAsync();
        }

        var xmlContent = Encoding.UTF8.GetString(stream.ToArray());
        return Results.Text(xmlContent, "application/rss+xml; charset=utf-8");
    }
}
