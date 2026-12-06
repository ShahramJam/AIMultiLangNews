using System;

namespace MultiLangNews.Common.Localization;

public static class EditorialLabels
{
    public static readonly string[] Categories =
        ["world", "politics", "science", "technology", "local", "health"];


    public static string GetCategoryLabel(string lang, string category) => (lang.ToLowerInvariant(), category.ToLowerInvariant()) switch
    {
        ("fa", "world") => "جهان",
        ("fa", "politics") => "سیاست",
        ("fa", "science") => "علم",
        ("fa", "technology") => "فناوری",
        ("fa", "local") => "محلی",
        ("fa", "health") => "سلامت",

        ("fa-latn", "world") => "Jahân",
        ("fa-latn", "politics") => "Siyâsat",
        ("fa-latn", "science") => "Elm",
        ("fa-latn", "technology") => "Fanâvari",
        ("fa-latn", "local") => "Mahalli",
        ("fa-latn", "health") => "Salâmat",

        (_, "world") => "World",
        (_, "politics") => "Politics",
        (_, "science") => "Science",
        (_, "technology") => "Technology",
        (_, "local") => "Local",
        (_, "health") => "Health",
        _ => category
    };

    public static string FormatRelativeTime(string lang, DateTimeOffset publishedAt)
    {
        var diff = DateTimeOffset.UtcNow - publishedAt;
        var normalized = lang.ToLowerInvariant();

        if (diff.TotalMinutes < 60)
        {
            var mins = Math.Max(1, (int)diff.TotalMinutes);
            return normalized switch
            {
                "fa" => $"{mins} دقیقه پیش",
                "fa-latn" => $"{mins} daqiqe piš",
                _ => $"{mins} mins ago"
            };
        }

        var hours = Math.Max(1, (int)diff.TotalHours);
        if (hours < 24)
        {
            return normalized switch
            {
                "fa" => $"{hours} ساعت پیش",
                "fa-latn" => $"{hours} sâ'at piš",
                _ => $"{hours} hrs ago"
            };
        }

        var days = Math.Max(1, (int)diff.TotalDays);
        return normalized switch
        {
            "fa" => $"{days} روز پیش",
            "fa-latn" => $"{days} ruz piš",
            _ => $"{days}d ago"
        };
    }

}
