using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TalkDrop.App.Hotkeys;

internal enum HotkeyAction
{
    Dictate = 1,
    OpenMode = 2,
    Cancel = 3,
    PasteLast = 4,
    CycleEngine = 5,
    ShowWindow = 6,
    CycleStyle = 7,
    RewriteSelection = 8,
}

/// <summary>
/// Global hotkeys. Regular actions use RegisterHotKey (no hook, EDR-friendly).
/// Push-to-talk needs key-up events and therefore a low-level keyboard hook (user mode, no admin).
/// The cancel key (e.g. Escape) is only registered while recording, so it is not stolen otherwise.
/// Events are posted to the UI thread so the hook callback returns immediately.
/// </summary>
internal sealed class HotkeyManager : NativeWindow, IDisposable
{
    public event Action<HotkeyAction>? Pressed;
    public event Action? DictateReleased;

    private readonly SynchronizationContext _ui;
    private readonly LowLevelKeyboardProc _hookProc;
    private readonly Dictionary<HotkeyAction, HotkeyDefinition> _registered = new();
    private readonly Dictionary<HotkeyAction, HotkeyDefinition> _wanted = new();
    private HotkeyDefinition? _pushToTalk;
    private HotkeyDefinition? _cancel;
    private bool _cancelActive;
    private bool _suspended;
    private IntPtr _hook = IntPtr.Zero;
    private bool _held;

    public HotkeyManager()
    {
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _hookProc = HookCallback; // keep delegate alive
        CreateHandle(new CreateParams { Caption = "TalkDrop.Hotkeys" });
    }

    /// <summary>
    /// Applies the full hotkey set. Returns human-readable errors (e.g. combination already taken).
    /// </summary>
    public List<string> Apply(IReadOnlyDictionary<HotkeyAction, HotkeyDefinition> actions, HotkeyDefinition? pushToTalk, HotkeyDefinition? cancel)
    {
        UnregisterAll();
        _wanted.Clear();
        foreach (var (action, definition) in actions)
        {
            _wanted[action] = definition;
        }

        _pushToTalk = pushToTalk;
        _cancel = cancel;
        return _suspended ? [] : RegisterAll();
    }

    /// <summary>Temporarily releases all hotkeys, e.g. while the user records a new combination.</summary>
    public void Suspend(bool suspend)
    {
        if (suspend == _suspended)
        {
            return;
        }

        _suspended = suspend;
        if (suspend)
        {
            UnregisterAll();
        }
        else
        {
            foreach (var error in RegisterAll())
            {
                TalkDrop.Core.Log.Warn(error);
            }
        }
    }

    /// <summary>Registers the cancel key only while something is running.</summary>
    public void SetCancelActive(bool active)
    {
        if (active == _cancelActive)
        {
            return;
        }

        _cancelActive = active;
        if (_suspended || _cancel is null)
        {
            return;
        }

        if (active)
        {
            TryRegister(HotkeyAction.Cancel, _cancel.Value, out _);
        }
        else
        {
            Unregister(HotkeyAction.Cancel);
        }
    }

    private List<string> RegisterAll()
    {
        var errors = new List<string>();
        foreach (var (action, definition) in _wanted)
        {
            if (!TryRegister(action, definition, out var error))
            {
                errors.Add(error);
            }
        }

        if (_cancelActive && _cancel is not null)
        {
            TryRegister(HotkeyAction.Cancel, _cancel.Value, out _);
        }

        if (_pushToTalk is not null)
        {
            using var process = Process.GetCurrentProcess();
            using var module = process.MainModule;
            _hook = SetWindowsHookEx(WhKeyboardLl, _hookProc, GetModuleHandle(module?.ModuleName), 0);
            if (_hook == IntPtr.Zero)
            {
                errors.Add($"Tastatur-Hook für Push-to-Talk konnte nicht gesetzt werden ({new Win32Exception(Marshal.GetLastWin32Error()).Message}).");
            }
        }

        return errors;
    }

    private bool TryRegister(HotkeyAction action, HotkeyDefinition definition, out string error)
    {
        error = string.Empty;
        uint mods = ModNoRepeat;
        if (definition.Ctrl) mods |= ModControl;
        if (definition.Alt) mods |= ModAlt;
        if (definition.Shift) mods |= ModShift;
        if (definition.Win) mods |= ModWin;

        if (!RegisterHotKey(Handle, (int)action, mods, (uint)definition.Key))
        {
            error = $"{definition.ToDisplayString()} ist bereits von einer anderen Anwendung belegt.";
            return false;
        }

        _registered[action] = definition;
        return true;
    }

    private void Unregister(HotkeyAction action)
    {
        if (_registered.Remove(action))
        {
            UnregisterHotKey(Handle, (int)action);
        }
    }

    private void UnregisterAll()
    {
        foreach (var action in _registered.Keys.ToList())
        {
            Unregister(action);
        }

        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }

        _held = false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey)
        {
            var action = (HotkeyAction)m.WParam.ToInt32();
            Pressed?.Invoke(action);
            return;
        }

        base.WndProc(ref m);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _pushToTalk is { } ptt)
        {
            var vk = Marshal.ReadInt32(lParam);
            if (vk == (int)ptt.Key)
            {
                var msg = wParam.ToInt32();
                var down = msg is WmKeydown or WmSyskeydown;
                var up = msg is WmKeyup or WmSyskeyup;

                if (down)
                {
                    if (_held)
                    {
                        return (IntPtr)1; // swallow auto-repeat
                    }

                    if (ModifiersMatch(ptt))
                    {
                        _held = true;
                        _ui.Post(_ => Pressed?.Invoke(HotkeyAction.Dictate), null);
                        return (IntPtr)1; // swallow so e.g. Space is not typed
                    }
                }
                else if (up && _held)
                {
                    _held = false;
                    _ui.Post(_ => DictateReleased?.Invoke(), null);
                    return (IntPtr)1;
                }
            }
        }

        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static bool ModifiersMatch(HotkeyDefinition definition)
    {
        var ctrl = IsDown(VkControl);
        var alt = IsDown(VkMenu);
        var shift = IsDown(VkShift);
        var win = IsDown(VkLwin) || IsDown(VkRwin);
        return ctrl == definition.Ctrl && alt == definition.Alt && shift == definition.Shift && win == definition.Win;
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public void Dispose()
    {
        UnregisterAll();
        DestroyHandle();
    }

    // ---- user32 interop ----

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    private const int WhKeyboardLl = 13;
    private const int WmHotkey = 0x0312;
    private const int WmKeydown = 0x0100;
    private const int WmKeyup = 0x0101;
    private const int WmSyskeydown = 0x0104;
    private const int WmSyskeyup = 0x0105;
    private const uint ModAlt = 0x1;
    private const uint ModControl = 0x2;
    private const uint ModShift = 0x4;
    private const uint ModWin = 0x8;
    private const uint ModNoRepeat = 0x4000;
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkLwin = 0x5B;
    private const int VkRwin = 0x5C;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);
}
