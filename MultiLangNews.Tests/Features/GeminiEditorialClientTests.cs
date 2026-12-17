using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MultiLangNews.Features.AiIngestion;
using Xunit;

namespace MultiLangNews.Tests.Features.AiIngestion;

public sealed class GeminiEditorialClientTests
{
    [Fact]
    public void FixPersianHalfSpaces_InsertsZwnjAndNormalizesArabicCharacters()
    {
        var input = "وزارت كشور اعلام كرد كه برنامه هاي جديد اجرا مي شود.";

        var result = GeminiEditorialClient.FixPersianHalfSpaces(input);

        Assert.Equal("وزارت کشور اعلام کرد که برنامه‌های جدید اجرا می‌شود.", result);
    }

    [Theory]
    [InlineData("Vezârat-e omur-e xâreje-ye Su'ed", "vezarat-e-omur-e-xareje-ye-sued")]
    [InlineData("Šahr-e Tehrân & Čâluš", "shahr-e-tehran-chalush")]
    [InlineData("Ğarb-e Âsiyâ", "gharb-e-asiya")]
    public void EnsureSafeUniPersSlug_ConvertsDiacriticsToAsciiSlug(string input, string expected)
    {
        var slug = GeminiEditorialClient.EnsureSafeUniPersSlug(input, "fallback");

        Assert.Equal(expected, slug);
    }

    [Fact]
    public async Task GenerateAllEditionsAsync_FallsBackToSecondaryModel_WhenPrimaryReturns503()
    {
        var requestedUrls = new List<string>();
        var handler = new StubHttpMessageHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            requestedUrls.Add(url);

            if (url.Contains("gemini-3.8-flash:"))
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("{\"error\":\"overloaded\"}", Encoding.UTF8, "application/json")
                };
            }

            var isEnFaCall = url.Contains("gemini-3.6-flash:") && requestedUrls.Count == 3;
            var payload = isEnFaCall
                ? "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"en\\\":{\\\"title\\\":\\\"Test Title\\\",\\\"summary\\\":\\\"Sum\\\",\\\"bodyMarkdown\\\":\\\"Body\\\",\\\"slug\\\":\\\"test-title\\\"},\\\"fa\\\":{\\\"title\\\":\\\"عنوان تست\\\",\\\"summary\\\":\\\"خلاصه\\\",\\\"bodyMarkdown\\\":\\\"متن\\\",\\\"slug\\\":\\\"عنوان-تست\\\"}}\"}]}}]}"
                : "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"title\\\":\\\"Onvân-e test\\\",\\\"summary\\\":\\\"Xolâse\\\",\\\"bodyMarkdown\\\":\\\"Matn\\\",\\\"slug\\\":\\\"onvan-e-test\\\"}\"}]}}]}";

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        });

        var client = new GeminiEditorialClient(
            new StubHttpClientFactory(handler),
            Options.Create(new GeminiIngestionOptions
            {
                ApiKey = "test-key",
                Model = "gemini-3.8-flash",
                FallbackModels = ["gemini-3.6-flash"]
            }),
            NullLogger<GeminiEditorialClient>.Instance);

        var editions = await client.GenerateAllEditionsAsync(
            "technology",
            "TestWire",
            "Raw Title",
            "Raw Summary",
            TestContext.Current.CancellationToken);

        Assert.NotNull(editions);
        Assert.Equal("test-title", editions["en"].Slug);
        Assert.Equal("عنوان-تست", editions["fa"].Slug);
        Assert.Equal("onvan-e-test", editions["fa-latn"].Slug);
        Assert.Contains(requestedUrls, u => u.Contains("gemini-3.6-flash:"));
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://example.test/v1beta/")
        };
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
