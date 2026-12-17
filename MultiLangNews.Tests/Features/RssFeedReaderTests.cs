using MultiLangNews.Features.AiIngestion;
using Xunit;

namespace MultiLangNews.Tests.Features.AiIngestion;

public sealed class RssFeedReaderTests
{
    [Theory]
    [InlineData("Morning Briefing: Top Stories", true)]
    [InlineData("Nyheter från dagen i korthet", true)]
    [InlineData("Daily Digest: World Markets", true)]
    [InlineData("European AI Safety Accord Signed", false)]
    public void IsRoundupTitle_IdentifiesDigestHeadlines(string title, bool expected)
    {
        Assert.Equal(expected, RssFeedReader.IsRoundupTitle(title));
    }

    [Fact]
    public void StripHtml_RemovesMarkupTagsAndTrims()
    {
        var clean = RssFeedReader.StripHtml("  <p>Hello <strong>Stockholm</strong></p>  ");
        Assert.Equal("Hello Stockholm", clean);
    }
}
