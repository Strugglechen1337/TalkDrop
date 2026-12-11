using System.Text;
using System.Text.RegularExpressions;

namespace TalkDrop.Core.Text;

/// <summary>
/// Turns spoken formatting commands into text structure:
/// "neue Zeile" → line break, "neuer Absatz" → blank line, "Aufzählungspunkt"/"Spiegelstrich" → "- ".
/// Optionally converts spoken punctuation ("Komma", "Punkt", "Fragezeichen" …).
/// </summary>
public static partial class VoiceCommands
{
    private static readonly (Regex Pattern, string Replacement)[] Structure =
    [
        (new Regex(@"[,.;:]?\s*\b(neuer|nächster) absatz\b[,.;:]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "\n\n"),
        (new Regex(@"[,.;:]?\s*\b(neue|nächste) zeile\b[,.;:]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "\n"),
        (new Regex(@"[,.;:]?\s*\b(aufzählungspunkt|spiegelstrich|neuer punkt in der liste)\b[,.;:]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "\n- "),
        (new Regex(@"[,.;:]?\s*\bnew (line)\b[,.;:]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "\n"),
        (new Regex(@"[,.;:]?\s*\bnew paragraph\b[,.;:]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "\n\n"),
    ];

    private static readonly (Regex Pattern, string Replacement)[] Punctuation =
    [
        (new Regex(@"\s*\bkomma\b[,.]?", RegexOptions.IgnoreCase), ","),
        (new Regex(@"\s*\bfragezeichen\b[,.?]?", RegexOptions.IgnoreCase), "?"),
        (new Regex(@"\s*\bausrufezeichen\b[,.!]?", RegexOptions.IgnoreCase), "!"),
        (new Regex(@"\s*\bdoppelpunkt\b[,.:]?", RegexOptions.IgnoreCase), ":"),
        (new Regex(@"\s*\bsemikolon\b[,.;]?", RegexOptions.IgnoreCase), ";"),
        (new Regex(@"\s*\bpunkt\b[,.]?(?=\s|$)", RegexOptions.IgnoreCase), "."),
    ];

    public static string Apply(string text, bool structure, bool spokenPunctuation)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var result = text;
        if (spokenPunctuation)
        {
            foreach (var (pattern, replacement) in Punctuation)
            {
                result = pattern.Replace(result, replacement);
            }
        }

        if (structure)
        {
            foreach (var (pattern, replacement) in Structure)
            {
                result = pattern.Replace(result, replacement);
            }
        }

        return CapitaliseLines(result).Trim(' ');
    }

    /// <summary>After a line break the next word starts with a capital letter, as Whisper would after a sentence.</summary>
    private static string CapitaliseLines(string text)
    {
        if (!text.Contains('\n'))
        {
            return text;
        }

        var sb = new StringBuilder(text.Length);
        var capitalise = false;
        foreach (var c in text)
        {
            if (c == '\n')
            {
                capitalise = true;
                sb.Append(c);
                continue;
            }

            if (capitalise && char.IsLetter(c))
            {
                sb.Append(char.ToUpper(c, System.Globalization.CultureInfo.GetCultureInfo("de-DE")));
                capitalise = false;
                continue;
            }

            sb.Append(c);
        }

        return MultipleSpaces().Replace(sb.ToString(), " ");
    }

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex MultipleSpaces();
}
