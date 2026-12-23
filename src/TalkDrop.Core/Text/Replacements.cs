using System.Text;
using System.Text.RegularExpressions;

namespace TalkDrop.Core.Text;

/// <summary>
/// User-defined replacements ("Netz Skaler" → "NetScaler") and text blocks ("Baustein Gruß" → several lines).
/// Written as one line per entry: <c>gesprochen = geschrieben</c>, with <c>\n</c> for a line break.
/// </summary>
public static class Replacements
{
    /// <summary>Entries of the list; lines without "=" or without a left side are skipped.</summary>
    public static List<(string Spoken, string Written)> Parse(IEnumerable<string> lines)
    {
        var result = new List<(string, string)>();
        foreach (var line in lines)
        {
            var separator = line.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var spoken = line[..separator].Trim();
            var written = line[(separator + 1)..].Trim().Replace("\\n", "\n");
            if (spoken.Any(char.IsLetterOrDigit))
            {
                result.Add((spoken, written));
            }
        }

        return result;
    }

    /// <summary>
    /// Replaces whole words, ignoring case. "Netz Skaler" also finds "Netz-Skaler" and "Netzskaler",
    /// because engines write unknown terms either way. Replaced text is not searched again.
    /// </summary>
    public static string Apply(string text, IReadOnlyCollection<string> lines)
    {
        if (text.Length == 0 || lines.Count == 0)
        {
            return text;
        }

        // Longest entry first, so "Netz Skaler Gateway" wins over "Netz Skaler".
        var entries = Parse(lines).OrderByDescending(e => e.Spoken.Length).ToList();
        if (entries.Count == 0)
        {
            return text;
        }

        var pattern = new StringBuilder();
        for (var i = 0; i < entries.Count; i++)
        {
            var words = entries[i].Spoken.Split([' ', '-', '\t'], StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape);
            pattern.Append(i == 0 ? string.Empty : "|").Append("(?<e").Append(i).Append('>').Append(string.Join(@"[\s\-]*", words)).Append(')');

            // A text block brings its own punctuation; swallow the full stop the engine put behind it.
            if (entries[i].Written.Contains('\n'))
            {
                pattern.Append("[.,;:!?]?");
            }
        }

        var result = Regex.Replace(
            text,
            $@"(?<![\p{{L}}\p{{N}}])(?:{pattern})(?![\p{{L}}\p{{N}}])",
            match =>
            {
                for (var i = 0; i < entries.Count; i++)
                {
                    if (match.Groups[$"e{i}"].Success)
                    {
                        return entries[i].Written;
                    }
                }

                return match.Value;
            },
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // An entry without a right side deletes the word; close the gap it leaves.
        return entries.Any(e => e.Written.Length == 0)
            ? Regex.Replace(Regex.Replace(result, " {2,}", " "), " (?=[,.;:!?])", string.Empty).Trim(' ')
            : result;
    }
}
