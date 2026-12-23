using System.Diagnostics;
using System.Runtime.InteropServices;
using TalkDrop.Core;
using TalkDrop.Core.Config;

namespace TalkDrop.App;

/// <summary>
/// Puts text into the foreground window, either by pasting (clipboard + Ctrl+V, clipboard restored)
/// or by typing it as Unicode key events. If the user switched windows in the meantime, nothing is
/// inserted. Typing needs no clipboard, so it also works in Citrix/RDP
/// sessions where clipboard redirection is disabled. Must run on the STA UI thread.
/// Cannot reach elevated windows (UIPI).
/// </summary>
internal static class TextInserter
{
    /// <summary>The window that has the focus right now, or null if there is none.</summary>
    public static IntPtr? CurrentWindow() => GetForegroundWindow() is var hwnd && hwnd != IntPtr.Zero ? hwnd : null;

    /// <param name="target">Window the text belongs to; null = whatever is in front.</param>
    /// <returns>False if another window came to the front, so the text was not (completely) inserted.</returns>
    public static async Task<bool> InsertAsync(string text, InsertSettings settings, IntPtr? target)
    {
        await WaitForModifiersReleasedAsync(TimeSpan.FromSeconds(3));
        if (!await IsInFrontAsync(target))
        {
            Log.Info("Insert skipped: another window is in front");
            return false;
        }

        var app = ForegroundProcessName();
        var type = settings.Mode switch
        {
            InsertModes.Type => true,
            InsertModes.Paste => false,
            _ => app is not null && settings.TypeInApps.Any(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase)),
        };

        Log.Info($"Insert {text.Length} chars into '{app ?? "?"}' via {(type ? "typing" : "paste")}");
        return type
            ? await TypeAsync(text, settings.TypedNewline == "enter", target)
            : await PasteAsync(text, target);
    }

    /// <summary>Tolerates the short moment without any foreground window while Windows switches focus.</summary>
    private static async Task<bool> IsInFrontAsync(IntPtr? target)
    {
        if (target is null)
        {
            return true;
        }

        for (var i = 0; i < 10; i++)
        {
            if (CurrentWindow() is { } current)
            {
                return current == target;
            }

            await Task.Delay(30);
        }

        return false;
    }

    /// <summary>
    /// Captures the currently selected text in the foreground window via Ctrl+C and puts back what was
    /// on the clipboard. Returns null if nothing is selected; the clipboard is not touched then.
    /// </summary>
    public static async Task<string?> CaptureSelectionAsync()
    {
        await WaitForModifiersReleasedAsync(TimeSpan.FromSeconds(3));

        var previous = ClipboardSnapshot.Capture();
        var before = GetClipboardSequenceNumber();
        Send(Key(VkControl, false), Key(VkC, false), Key(VkC, true), Key(VkControl, true));

        string? captured = null;
        for (var i = 0; i < 20 && string.IsNullOrEmpty(captured); i++)
        {
            await Task.Delay(25);
            if (GetClipboardSequenceNumber() != before)
            {
                captured = TryReadText();
            }
        }

        if (previous is not null && GetClipboardSequenceNumber() != before)
        {
            await ClipboardSnapshot.TrySetAsync(previous);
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

    public static string? ForegroundProcessName() => ProcessName(GetForegroundWindow());

    /// <summary>Program a window belongs to (without .exe), or null.</summary>
    public static string? ProcessName(IntPtr window)
    {
        try
        {
            if (window == IntPtr.Zero)
            {
                return null;
            }

            GetWindowThreadProcessId(window, out var pid);
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch
        {
            return null;
        }
    }

    // ---------------------------------------------------------------- paste

    private static async Task<bool> PasteAsync(string text, IntPtr? target)
    {
        var previous = ClipboardSnapshot.Capture();
        if (!await ClipboardSnapshot.TrySetAsync(ClipboardSnapshot.ForText(text.Replace("\r\n", "\n").Replace("\n", "\r\n"))))
        {
            throw new InvalidOperationException("Die Zwischenablage ist blockiert.");
        }

        await Task.Delay(60);
        var inFront = await IsInFrontAsync(target);
        if (inFront)
        {
            Send(Key(VkControl, false), Key(VkV, false), Key(VkV, true), Key(VkControl, true));
            await Task.Delay(300);
        }

        // If the clipboard held something that cannot be restored, the transcript stays there as a fallback.
        if (previous is not null)
        {
            await ClipboardSnapshot.TrySetAsync(previous);
        }

        return inFront;
    }

    // ---------------------------------------------------------------- typing

    private static async Task<bool> TypeAsync(string text, bool plainEnter, IntPtr? target)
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
                if (!await IsInFrontAsync(target))
                {
                    return false;
                }

                Send(batch.ToArray());
                batch.Clear();
                await Task.Delay(8);
            }
        }

        if (batch.Count > 0)
        {
            if (!await IsInFrontAsync(target))
            {
                return false;
            }

            Send(batch.ToArray());
        }

        return true;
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
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}
