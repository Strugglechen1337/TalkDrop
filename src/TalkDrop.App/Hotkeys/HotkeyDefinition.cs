namespace TalkDrop.App.Hotkeys;

/// <summary>Parsed hotkey such as "Ctrl+Alt+Space". Needs exactly one non-modifier key.</summary>
internal readonly record struct HotkeyDefinition(bool Ctrl, bool Alt, bool Shift, bool Win, Keys Key)
{
    public static bool TryParse(string? text, out HotkeyDefinition hotkey, out string error)
    {
        hotkey = default;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "Hotkey ist leer.";
            return false;
        }

        bool ctrl = false, alt = false, shift = false, win = false;
        Keys? key = null;

        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl":
                case "strg":
                case "control":
                    ctrl = true;
                    break;
                case "alt":
                    alt = true;
                    break;
                case "shift":
                case "umschalt":
                    shift = true;
                    break;
                case "win":
                case "windows":
                    win = true;
                    break;
                default:
                    if (key is not null)
                    {
                        error = "Nur eine Taste neben den Modifiern erlaubt.";
                        return false;
                    }

                    var name = raw.ToLowerInvariant() switch
                    {
                        "esc" => "Escape",
                        "leertaste" => "Space",
                        "eingabe" or "enter" => "Return",
                        "entf" => "Delete",
                        "einfg" => "Insert",
                        "pos1" => "Home",
                        "ende" => "End",
                        "bildauf" => "PageUp",
                        "bildab" => "PageDown",
                        _ when raw.Length == 1 && char.IsDigit(raw[0]) => "D" + raw,
                        _ => raw,
                    };
                    if (!Enum.TryParse<Keys>(name, ignoreCase: true, out var parsed) || IsModifierKey(parsed))
                    {
                        error = $"Unbekannte Taste '{raw}'.";
                        return false;
                    }

                    key = parsed;
                    break;
            }
        }

        if (key is null)
        {
            error = "Es fehlt eine Taste (z. B. Ctrl+Alt+Space).";
            return false;
        }

        hotkey = new HotkeyDefinition(ctrl, alt, shift, win, key.Value);
        return true;
    }

    private static bool IsModifierKey(Keys k) => k is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey
        or Keys.ShiftKey or Keys.LShiftKey or Keys.RShiftKey or Keys.Menu or Keys.LMenu or Keys.RMenu
        or Keys.LWin or Keys.RWin or Keys.Control or Keys.Shift or Keys.Alt;

    /// <summary>Parses optional hotkeys: empty means "disabled" (returns true with null).</summary>
    public static bool TryParseOptional(string? text, out HotkeyDefinition? hotkey, out string error)
    {
        hotkey = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (TryParse(text, out var parsed, out error))
        {
            hotkey = parsed;
            return true;
        }

        return false;
    }

    public static string KeyDisplayName(Keys key) => key switch
    {
        Keys.Space => "Leertaste",
        Keys.Escape => "Esc",
        Keys.Return => "Enter",
        Keys.Delete => "Entf",
        Keys.Insert => "Einfg",
        Keys.Home => "Pos1",
        Keys.End => "Ende",
        Keys.PageUp => "Bild↑",
        Keys.PageDown => "Bild↓",
        >= Keys.D0 and <= Keys.D9 => ((int)key - (int)Keys.D0).ToString(),
        _ => key.ToString(),
    };

    /// <summary>German display form, e.g. "Strg + Alt + Leertaste".</summary>
    public string ToDisplayString()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("Strg");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Umschalt");
        if (Win) parts.Add("Win");
        parts.Add(KeyDisplayName(Key));
        return string.Join(" + ", parts);
    }

    public override string ToString()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        parts.Add(Key.ToString());
        return string.Join("+", parts);
    }
}
