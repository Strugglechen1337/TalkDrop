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

                    var name = raw.Length == 1 && char.IsDigit(raw[0]) ? "D" + raw : raw;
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
