using System.Diagnostics;
using System.Runtime.InteropServices;
using TalkDrop.Core;
using TalkDrop.Core.Config;

namespace TalkDrop.App;

/// <summary>
/// Puts text into the foreground window, either by pasting (clipboard + Ctrl+V, clipboard restored)
/// or by typing it as Unicode key events. Typing needs no clipboard, so it also works in Citrix/RDP
/// sessions where clipboard redirection is disabled. Must run on the STA UI thread.
/// Cannot reach elevated windows (UIPI).
/// </summary>
internal static class TextInserter
{
    public static async Task InsertAsync(string text, InsertSettings settings)
    {
        await WaitForModifiersReleasedAsync(TimeSpan.FromSeconds(3));

        var app = ForegroundProcessName();
        var type = settings.Mode switch
        {
            InsertModes.Type => true,
            InsertModes.Paste => false,
            _ => app is not null && settings.TypeInApps.Any(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase)),
        };

        Log.Info($"Insert {text.Length} chars into '{app ?? "?"}' via {(type ? "typing" : "paste")}");
        if (type)
        {
            await TypeAsync(text, settings.TypedNewline == "enter");
        }
        else
        {
            await PasteAsync(text);
        }
    }

    /// <summary>
    /// Captures the currently selected text in the foreground window via Ctrl+C while preserving
    /// any previous text on the clipboard. Returns null if nothing is selected.
    /// </summary>
    public static async Task<string?> CaptureSelectionAsync()
    {
        await WaitForModifiersReleasedAsync(TimeSpan.FromSeconds(3));

        var previous = TryReadText();
        await TryClearClipboardAsync();
        await Task.Delay(40);

        Send(Key(VkControl, false), Key(VkC, false), Key(VkC, true), Key(VkControl, true));

        string? captured = null;
        for (var i = 0; i < 12; i++)
        {
            await Task.Delay(25);
            captured = TryReadText();
            if (!string.IsNullOrEmpty(captured))
            {
                break;
            }
        }

        if (previous is not null)
        {
            await TrySetTextAsync(previous);
        }

        return string.IsNullOrWhiteSpace(captured) ? null : captured;
    }

    private static string? TryReadText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText() : null;
        }
        catch (ExternalException ex)
        {
            Log.Warn($"Clipboard read failed: {ex.Message}");
            return null;
        }
    }

    private static async Task TryClearClipboardAsync()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.Clear();
                return;
            }
            catch (ExternalException)
            {
                await Task.Delay(30);
            }
        }
    }

    public static string? ForegroundProcessName()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
            {
                return null;
            }

            GetWindowThreadProcessId(hwnd, out var pid);
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch
        {
            return null;
        }
    }

    // ---------------------------------------------------------------- paste

    private static async Task PasteAsync(string text)
    {
        string? previous = null;
        try
        {
            if (Clipboard.ContainsText())
            {
                previous = Clipboard.GetText();
            }
        }
        catch (ExternalException ex)
        {
            Log.Warn($"Clipboard read failed: {ex.Message}");
        }

        if (!await TrySetTextAsync(text.Replace("\r\n", "\n").Replace("\n", "\r\n")))
        {
            throw new InvalidOperationException("Zwischenablage ist blockiert, Text konnte nicht eingefügt werden.");
        }

        await Task.Delay(60);
        Send(Key(VkControl, false), Key(VkV, false), Key(VkV, true), Key(VkControl, true));
        await Task.Delay(300);

        // If the clipboard held non-text (e.g. an image), the transcript stays there as a fallback.
        if (previous is not null)
        {
            await TrySetTextAsync(previous);
        }
    }

    private static async Task<bool> TrySetTextAsync(string value)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetText(value);
                return true;
            }
            catch (ExternalException)
            {
                await Task.Delay(50);
            }
        }

        return false;
    }

    // ---------------------------------------------------------------- typing

    private static async Task TypeAsync(string text, bool plainEnter)
    {
        var batch = new List<Input>(64);
        foreach (var c in text.Replace("\r\n", "\n"))
        {
            if (c == '\r')
            {
                continue;
            }

            if (c == '\n')
            {
                // Shift+Enter is a line break in chats (Teams, Slack) instead of "send".
                if (!plainEnter)
                {
                    batch.Add(Key(VkShift, false));
                }

                batch.Add(Key(VkReturn, false));
                batch.Add(Key(VkReturn, true));
                if (!plainEnter)
                {
                    batch.Add(Key(VkShift, true));
                }
            }
            else if (c == '\t')
            {
                batch.Add(Key(VkTab, false));
                batch.Add(Key(VkTab, true));
            }
            else
            {
                batch.Add(Unicode(c, false));
                batch.Add(Unicode(c, true));
            }

            // Small batches with pauses: remote sessions drop keys if flooded.
            if (batch.Count >= 40)
            {
                Send(batch.ToArray());
                batch.Clear();
                await Task.Delay(8);
            }
        }

        if (batch.Count > 0)
        {
            Send(batch.ToArray());
        }
    }

    // ---------------------------------------------------------------- helpers

    private static async Task WaitForModifiersReleasedAsync(TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until && AnyModifierDown())
        {
            await Task.Delay(20);
        }
    }

    private static bool AnyModifierDown() =>
        IsDown(VkShift) || IsDown(VkControl) || IsDown(0x12) || IsDown(0x5B) || IsDown(0x5C);

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static void Send(params Input[] inputs)
    {
        var sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
        if (sent != inputs.Length)
        {
            Log.Warn($"SendInput sent {sent}/{inputs.Length} events (UIPI or blocked input?)");
        }
    }

    private static Input Key(ushort vk, bool keyUp) => new()
    {
        type = InputKeyboard,
        u = new InputUnion { ki = new KeybdInput { wVk = vk, dwFlags = keyUp ? KeyeventfKeyup : 0 } },
    };

    private static Input Unicode(char c, bool keyUp) => new()
    {
        type = InputKeyboard,
        u = new InputUnion { ki = new KeybdInput { wScan = c, dwFlags = KeyeventfUnicode | (keyUp ? KeyeventfKeyup : 0) } },
    };

    // ---- user32 interop ----

    private const uint InputKeyboard = 1;
    private const uint KeyeventfKeyup = 0x0002;
    private const uint KeyeventfUnicode = 0x0004;
    private const ushort VkShift = 0x10;
    private const ushort VkControl = 0x11;
    private const ushort VkReturn = 0x0D;
    private const ushort VkTab = 0x09;
    private const ushort VkC = 0x43;
    private const ushort VkV = 0x56;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput mi;
        [FieldOffset(0)] public KeybdInput ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeybdInput
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}
