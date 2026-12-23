using TalkDrop.Core.Config;

namespace TalkDrop.Core.Text;

/// <summary>Styles that belong to a program, one per line: <c>outlook = E-Mail</c>.</summary>
public static class AppStyles
{
    /// <summary>Style for a process name (without .exe), or null if there is no rule for it.</summary>
    public static string? Find(IEnumerable<string> lines, string? process)
    {
        if (string.IsNullOrEmpty(process))
        {
            return null;
        }

        foreach (var line in lines)
        {
            if (TryParse(line, out var app, out var style) && string.Equals(app, process, StringComparison.OrdinalIgnoreCase))
            {
                return style;
            }
        }

        return null;
    }

    public static string Format(string process, string style) => $"{process} = {DictationStyles.Label(style)}";

    /// <summary>Accepts the German label as shown in the window as well as the internal id.</summary>
    public static bool TryParse(string line, out string process, out string style)
    {
        process = style = string.Empty;
        var separator = line.IndexOf('=');
        if (separator <= 0)
        {
            return false;
        }

        process = line[..separator].Trim();
        if (process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            process = process[..^4];
        }

        var name = line[(separator + 1)..].Trim();
        style = DictationStyles.All.FirstOrDefault(s =>
            string.Equals(s, name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(DictationStyles.Label(s), name, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
        return process.Length > 0 && style.Length > 0;
    }
}
