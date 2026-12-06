using System;
using System.Text.RegularExpressions;

namespace MultiLangNews.Features.ReadingEnhancements;

public static partial class ReadingTimeHelper
{
    private const int WordsPerMinute = 200;

    public static int EstimateMinutes(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return 1;
        }

        var plainText = MarkdownSyntaxRegex().Replace(markdown, " ");
        var words = plainText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var minutes = (int)Math.Ceiling(words.Length / (double)WordsPerMinute);

        return Math.Max(1, minutes);
    }

    public static string FormatReadingTime(string lang, string? markdown)
    {
        var minutes = EstimateMinutes(markdown);
        var normalized = lang.ToLowerInvariant();

        return normalized switch
        {
            "fa" => $"{ToPersianDigits(minutes)} دقیقه مطالعه",
            "fa-latn" => $"{minutes} daqiqe motâle'e",
            _ => $"{minutes} min read"
        };
    }

    private static string ToPersianDigits(int number)
    {
        var chars = number.ToString().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '0' and <= '9')
            {
                chars[i] = (char)('۰' + (chars[i] - '0'));
            }
        }
        return new string(chars);
    }

    [GeneratedRegex(@"[#*_`~>\-\[\]\(\)!]+")]
    private static partial Regex MarkdownSyntaxRegex();
}
