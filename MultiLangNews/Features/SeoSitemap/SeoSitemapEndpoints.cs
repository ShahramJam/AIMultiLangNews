using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MultiLangNews.Common.Data;
using MultiLangNews.Common.Localization;
using System;
using System.Text;
using System.Threading;
using System.Xml.Linq;

namespace MultiLangNews.Features.SeoSitemap;

public static class SeoSitemapEndpoints
{
    private static readonly string[] SupportedLangs = ["en", "fa", "fa-latn"];

    public static IEndpointRouteBuilder MapSeoSitemapEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/robots.txt", (HttpRequest req) =>
        {
            var baseUrl = $"{req.Scheme}://{req.Host}";
            var sb = new StringBuilder();
            sb.AppendLine("User-agent: *");
            sb.AppendLine("Allow: /");
            sb.AppendLine("Disallow: /api/");
            sb.AppendLine($"Sitemap: {baseUrl}/sitemap.xml");

            return Results.Text(sb.ToString(), "text/plain; charset=utf-8");
        })
        .CacheOutput(policy => policy.Expire(TimeSpan.FromHours(12)));

        endpoints.MapGet("/sitemap.xml", async (
            HttpRequest req,
            INewsRepository repo,
            CancellationToken ct) =>
        {
            var baseUrl = $"{req.Scheme}://{req.Host}";
            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            XNamespace xhtml = "http://www.w3.org/1999/xhtml";

            var urlSet = new XElement(ns + "urlset",
                new XAttribute(XNamespace.Xmlns + "xhtml", xhtml));

            // 1. Edition homepages
            foreach (var lang in SupportedLangs)
            {
                var urlEl = new XElement(ns + "url",
                    new XElement(ns + "loc", $"{baseUrl}/{lang}"),
                    new XElement(ns + "changefreq", "hourly"),
                    new XElement(ns + "priority", "1.0"));

                foreach (var altLang in SupportedLangs)
                {
                    urlEl.Add(new XElement(xhtml + "link",
                        new XAttribute("rel", "alternate"),
                        new XAttribute("hreflang", altLang),
                        new XAttribute("href", $"{baseUrl}/{altLang}")));
                }

                urlEl.Add(new XElement(xhtml + "link",
                    new XAttribute("rel", "alternate"),
                    new XAttribute("hreflang", "x-default"),
                    new XAttribute("href", $"{baseUrl}/en")));

                urlSet.Add(urlEl);
            }

            // 2. Category pages
            foreach (var category in EditorialLabels.Categories)
            {
                foreach (var lang in SupportedLangs)
                {
                    var urlEl = new XElement(ns + "url",
                        new XElement(ns + "loc", $"{baseUrl}/{lang}/{category}"),
                        new XElement(ns + "changefreq", "hourly"),
                        new XElement(ns + "priority", "0.8"));

                    foreach (var altLang in SupportedLangs)
                    {
                        urlEl.Add(new XElement(xhtml + "link",
                            new XAttribute("rel", "alternate"),
                            new XAttribute("hreflang", altLang),
                            new XAttribute("href", $"{baseUrl}/{altLang}/{category}")));
                    }

                    urlSet.Add(urlEl);
                }
            }

            // 3. Latest articles across all editions
            var articles = await repo.GetLatestAsync(category: null, limit: 150, ct: ct);

            foreach (var article in articles)
            {
                var lastMod = article.PublishedAt.ToString("yyyy-MM-ddTHH:mm:ssZ");

                foreach (var lang in SupportedLangs)
                {
                    if (!article.Editions.TryGetValue(lang, out var edition))
                        continue;

                    var loc = $"{baseUrl}/{lang}/{article.Category}/{Uri.EscapeDataString(edition.Slug)}";
                    var urlEl = new XElement(ns + "url",
                        new XElement(ns + "loc", loc),
                        new XElement(ns + "lastmod", lastMod),
                        new XElement(ns + "changefreq", "weekly"),
                        new XElement(ns + "priority", "0.7"));

                    foreach (var altLang in SupportedLangs)
                    {
                        if (!article.Editions.TryGetValue(altLang, out var altEdition))
                            continue;

                        urlEl.Add(new XElement(xhtml + "link",
                            new XAttribute("rel", "alternate"),
                            new XAttribute("hreflang", altLang),
                            new XAttribute("href", $"{baseUrl}/{altLang}/{article.Category}/{Uri.EscapeDataString(altEdition.Slug)}")));
                    }

                    urlSet.Add(urlEl);
                }
            }

            var doc = new XDocument(new XDeclaration("1.0", "utf-8", "yes"), urlSet);
            return Results.Text(doc.ToString(), "application/xml; charset=utf-8");
        })
        .CacheOutput(policy => policy.Expire(TimeSpan.FromMinutes(15)).Tag("news-all"));

        return endpoints;
    }
}
