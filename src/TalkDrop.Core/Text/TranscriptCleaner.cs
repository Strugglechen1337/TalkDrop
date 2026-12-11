using System.Text;
using System.Text.RegularExpressions;

namespace TalkDrop.Core.Text;

/// <summary>
/// Normalises transcripts and removes typical Whisper hallucinations (subtitle credits etc.)
/// that appear on silence or noise.
/// </summary>
public static partial class TranscriptCleaner
{
    private static readonly string[] WholeTextHallucinations =
    [
        "untertitel im auftrag des zdf",
        "untertitelung im auftrag des zdf",
        "untertitel im auftrag des zdf 2017",
        "untertitel im auftrag des zdf 2018",
        "untertitel im auftrag des zdf 2020",
        "untertitel im auftrag des zdf 2021",
        "untertitel der amaraorgcommunity",
        "untertitel von stephanie geiges",
        "vielen dank fürs zuschauen",
        "vielen dank für ihre aufmerksamkeit",
        "danke fürs zuschauen",
        "danke für's zuschauen",
        "bis zum nächsten mal",
        "thank you for watching",
        "thanks for watching",
        "copyright wdr",
        "swr 2021",
        "musik",
    ];

    public static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var collapsed = Whitespace().Replace(text, " ").Trim();
        if (IsHallucination(collapsed))
        {
            return string.Empty;
        }

        // Remove credit-like sentences appended to real speech.
        var sentences = SentenceSplit().Split(collapsed);
        var kept = sentences.Where(s => !IsCreditSentence(s)).ToList();
        return string.Join(" ", kept).Trim();
    }

    private static bool IsHallucination(string text)
    {
        var key = Normalize(text);
        return key.Length == 0 || WholeTextHallucinations.Contains(key);
    }

    private static bool IsCreditSentence(string sentence)
    {
        var key = Normalize(sentence);
        return (key.Contains("untertitel") && (key.Contains("zdf") || key.Contains("amara") || key.Contains("im auftrag")))
               || key.Contains("copyright wdr");
    }

    private static string Normalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c == ' ' || c == '\'')
            {
                sb.Append(c);
            }
        }

        return Whitespace().Replace(sb.ToString(), " ").Trim();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"(?<=[.!?…])\s+")]
    private static partial Regex SentenceSplit();
}
