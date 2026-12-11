using System.Runtime.InteropServices;
using TalkDrop.Core;

namespace TalkDrop.App;

/// <summary>
/// Pastes text into the foreground window: back up clipboard text, set transcript, send Ctrl+V, restore.
/// Must run on the STA UI thread. Cannot paste into elevated windows (UIPI).
/// </summary>
internal static class TextInserter
{
    public static async Task InsertAsync(string text)
    {
        await WaitForModifiersReleasedAsync(TimeSpan.FromSeconds(3));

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

        if (!await TrySetTextAsync(text))
        {
            throw new InvalidOperationException("Zwischenablage ist blockiert, Text konnte nicht eingefügt werden.");
        }

        await Task.Delay(60);
        SendCtrlV();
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

    private static async Task WaitForModifiersReleasedAsync(TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until && AnyModifierDown())
        {
            await Task.Delay(20);
        }
    }

    private static bool AnyModifierDown() =>
        IsDown(0x10) || IsDown(0x11) || IsDown(0x12) || IsDown(0x5B) || IsDown(0x5C);

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static void SendCtrlV()
    {
        var inputs = new[]
        {
            Key(VkControl, keyUp: false),
            Key(VkV, keyUp: false),
            Key(VkV, keyUp: true),
            Key(VkControl, keyUp: true),
        };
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

    // ---- user32 interop ----

    private const uint InputKeyboard = 1;
    private const uint KeyeventfKeyup = 0x0002;
    private const ushort VkControl = 0x11;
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
}
