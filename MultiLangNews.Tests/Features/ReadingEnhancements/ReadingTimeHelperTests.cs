using MultiLangNews.Features.ReadingEnhancements;

namespace MultiLangNews.Tests.Features.ReadingEnhancements;

public sealed class ReadingTimeHelperTests
{
    [Theory]
    [InlineData("en", "", "1 min read")]
    [InlineData("fa", "", "۱ دقیقه مطالعه")]
    [InlineData("fa-latn", "", "1 daqiqe motâle'e")]
    public void FormatReadingTime_EmptyOrWhitespace_ReturnsMinimumOneMinute(
        string lang,
        string markdown,
        string expected)
    {
        var result = ReadingTimeHelper.FormatReadingTime(lang, markdown);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void FormatReadingTime_Around600WordsEnglish_ReturnsThreeMinutes()
    {
        var sixHundredWords = string.Join(' ', Enumerable.Repeat("journalism", 600));

        var result = ReadingTimeHelper.FormatReadingTime("en", sixHundredWords);

        Assert.Equal("3 min read", result);
    }

    [Fact]
   
    public void FormatReadingTime_PersianMarkdown_StripsSyntaxAndUsesPersianDigits()
    {
        var persianWords = "## تیتر خبر\n" +
            string.Join(' ', Enumerable.Repeat("**اقتصاد**", 350));

        var result = ReadingTimeHelper.FormatReadingTime("fa", persianWords);

        Assert.Equal("۲ دقیقه مطالعه", result);
    }


    [Fact]
    public void FormatReadingTime_UniPersEdition_FormatsLatinLabel()
    {
        var fourHundredWords = string.Join(' ', Enumerable.Repeat("xabar", 400));

        var result = ReadingTimeHelper.FormatReadingTime("fa-latn", fourHundredWords);

        Assert.Equal("2 daqiqe motâle'e", result);
    }
}
