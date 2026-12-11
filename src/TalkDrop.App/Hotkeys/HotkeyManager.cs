using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TalkDrop.App.Hotkeys;

/// <summary>
/// Global hotkey. Toggle mode uses RegisterHotKey (no hook, EDR-friendly).
/// Push-to-talk needs key-up events and therefore a low-level keyboard hook (user mode, no admin).
/// Events are posted to the UI thread so the hook callback returns immediately.
/// </summary>
internal sealed class HotkeyManager : NativeWindow, IDisposable
{
    public event Action? Pressed;
    public event Action? Released;

    private const int HotkeyId = 0x7A1D;
    private readonly SynchronizationContext _ui;
    private readonly LowLevelKeyboardProc _hookProc;
    private HotkeyDefinition _definition;
    private IntPtr _hook = IntPtr.Zero;
    private bool _registered;
    private bool _held;

    public HotkeyManager()
    {
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _hookProc = HookCallback; // keep delegate alive
        CreateHandle(new CreateParams { Caption = "TalkDrop.Hotkeys" });
    }

    public void Apply(HotkeyDefinition definition, bool pushToTalk)
    {
        Clear();
        _definition = definition;

        if (pushToTalk)
        {
            using var process = Process.GetCurrentProcess();
            using var module = process.MainModule;
            _hook = SetWindowsHookEx(WhKeyboardLl, _hookProc, GetModuleHandle(module?.ModuleName), 0);
            if (_hook == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Tastatur-Hook konnte nicht gesetzt werden.");
            }
        }
        else
        {
            uint mods = ModNoRepeat;
            if (definition.Ctrl) mods |= ModControl;
            if (definition.Alt) mods |= ModAlt;
            if (definition.Shift) mods |= ModShift;
            if (definition.Win) mods |= ModWin;
            if (!RegisterHotKey(Handle, HotkeyId, mods, (uint)definition.Key))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    $"Hotkey {definition} ist bereits von einer anderen Anwendung belegt.");
            }

            _registered = true;
        }
    }

    private void Clear()
    {
        if (_registered)
        {
            UnregisterHotKey(Handle, HotkeyId);
            _registered = false;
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
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
            return;
        }

        base.WndProc(ref m);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var vk = Marshal.ReadInt32(lParam);
            if (vk == (int)_definition.Key)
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

                    if (ModifiersMatch())
                    {
                        _held = true;
                        _ui.Post(_ => Pressed?.Invoke(), null);
                        return (IntPtr)1; // swallow so e.g. Space is not typed
                    }
                }
                else if (up && _held)
                {
                    _held = false;
                    _ui.Post(_ => Released?.Invoke(), null);
                    return (IntPtr)1;
                }
            }
        }

        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private bool ModifiersMatch()
    {
        var ctrl = IsDown(VkControl);
        var alt = IsDown(VkMenu);
        var shift = IsDown(VkShift);
        var win = IsDown(VkLwin) || IsDown(VkRwin);
        return ctrl == _definition.Ctrl && alt == _definition.Alt && shift == _definition.Shift && win == _definition.Win;
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public void Dispose()
    {
        Clear();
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
