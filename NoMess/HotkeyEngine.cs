using System.Runtime.InteropServices;
using static NoMess.Native;

namespace NoMess;

/// <summary>
/// Low-level keyboard/mouse hook. Detects the user's custom triggers and also
/// records new triggers for the settings dialog. Runs on the UI thread; the hook
/// callback must stay fast, so real work is posted back to the UI thread.
/// </summary>
internal sealed class HotkeyEngine : IDisposable
{
    /// <summary>dwExtraInfo marker on input we inject ourselves, so we can ignore it.</summary>
    public static readonly IntPtr Marker = (IntPtr)0x4C4B4559; // "LKEY"
    const int VK_MASK = 0xE8; // unassigned VK: stops Alt/Win release from opening menu/Start

    readonly HookProc _kbProc, _mouseProc; // keep delegates alive (GC)
    IntPtr _kbHook, _mouseHook;
    readonly SynchronizationContext _ui;

    readonly HashSet<int> _held = new();
    readonly List<int> _gesture = new();      // keys pressed since everything was last released
    readonly HashSet<int> _swallowed = new(); // keys whose down we ate (eat their repeats/up too)
    long _gestureStart;
    bool _gestureDirty;                       // a mouse click/wheel happened during the gesture

    List<Binding> _bindings = new();
    int _tapTimeoutMs = 500;
    Action<Trigger?>? _capture;

    public bool Enabled { get; set; } = true;
    public event Action<Binding>? Fired;

    public readonly record struct Trigger(TriggerKind Kind, List<int> TapKeys, ModFlags Mods, int Key);

    public HotkeyEngine()
    {
        _ui = SynchronizationContext.Current as WindowsFormsSynchronizationContext
              ?? throw new InvalidOperationException("Create on the UI thread with a WindowsFormsSynchronizationContext");
        _kbProc = KeyboardProc;
        _mouseProc = MouseProc;
        IntPtr mod = GetModuleHandle(null);
        _kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, mod, 0);
        _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, mod, 0);
        if (_kbHook == IntPtr.Zero)
            throw new InvalidOperationException("SetWindowsHookEx failed: " + Marshal.GetLastWin32Error());
    }

    public void Apply(AppConfig cfg)
    {
        _bindings = cfg.Bindings.Select(b => b.Clone()).ToList();
        _tapTimeoutMs = cfg.TapTimeoutMs;
    }

    /// <summary>Record the next key gesture. Callback gets null if cancelled with Esc.</summary>
    public void BeginCapture(Action<Trigger?> onDone)
    {
        _capHeld.Clear();
        _capList.Clear();
        _capture = onDone;
    }
    public void CancelCapture() => _capture = null;
    public bool Capturing => _capture != null;

    readonly HashSet<int> _capHeld = new();
    readonly List<int> _capList = new();

    IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _held.Count > 0)
        {
            int m = (int)wParam;
            if (m is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN or WM_XBUTTONDOWN
                  or WM_MOUSEWHEEL or WM_MOUSEHWHEEL)
                _gestureDirty = true; // Shift+click, Ctrl+wheel etc. must not count as a tap
        }
        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0) return CallNextHookEx(_kbHook, nCode, wParam, lParam);

        var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
        if (k.dwExtraInfo == Marker) return CallNextHookEx(_kbHook, nCode, wParam, lParam);

        int msg = (int)wParam;
        bool down = msg is WM_KEYDOWN or WM_SYSKEYDOWN;
        int vk = (int)k.vkCode;

        bool eat = down ? OnDown(vk) : OnUp(vk);
        if (Log.On) Log.Write($"{(down ? "down" : "up  ")} vk={vk:X2} flags={k.flags:X} eat={eat} held=[{string.Join(",", _held.Select(x => x.ToString("X2")))}]");
        return eat ? (IntPtr)1 : CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    bool OnDown(int vk)
    {
        bool repeat = _held.Contains(vk);
        if (!repeat)
        {
            PruneStuckKeys(vk);
            if (_held.Count == 0) { _gesture.Clear(); _gestureStart = Environment.TickCount64; _gestureDirty = false; }
            _held.Add(vk);
            if (!_gesture.Contains(vk)) _gesture.Add(vk);
        }

        if (_capture != null)                       // recording: keys go nowhere
        {
            if (_capHeld.Add(vk) && !_capList.Contains(vk)) _capList.Add(vk);
            return true;
        }
        if (_swallowed.Contains(vk)) return true;   // auto-repeat of a swallowed key
        if (!Enabled || repeat || KeyNames.IsModifier(vk)) return false;

        ModFlags mods = CurrentMods(except: vk);
        foreach (var b in _bindings)
        {
            if (b.Kind != TriggerKind.Combo || b.Key != vk || b.Mods != mods) continue;
            Post(b);
            if (!b.Suppress) return false;
            _swallowed.Add(vk);
            if ((mods & (ModFlags.Alt | ModFlags.Win)) != 0) SendMask();
            return true;
        }
        return false;
    }

    bool OnUp(int vk)
    {
        _held.Remove(vk);
        bool eat = _swallowed.Remove(vk);

        if (_capture != null)
        {
            if (!_capHeld.Remove(vk)) return eat;   // key was already down before recording began
            if (_capHeld.Count == 0) FinishCapture();
            return true;
        }

        if (_held.Count == 0)
        {
            if (Enabled && !_gestureDirty && _gesture.Count > 0 && _gesture.All(KeyNames.IsModifier)
                && Environment.TickCount64 - _gestureStart <= _tapTimeoutMs)
            {
                foreach (var b in _bindings)
                {
                    if (b.Kind != TriggerKind.Tap || b.TapKeys.Count != _gesture.Count
                        || !b.TapKeys.All(_gesture.Contains)) continue;
                    Post(b);
                    // A lone Alt/Win release would open the menu bar / Start menu: mask it.
                    if (KeyNames.ToFlag(vk) is ModFlags.Alt or ModFlags.Win)
                    {
                        SendMaskThenUp(vk);
                        eat = true;
                    }
                    break;
                }
            }
            _gesture.Clear();
        }
        return eat;
    }

    /// <summary>
    /// A key-up can be missed (Win+L, UAC prompt, Ctrl+Alt+Del). Drop keys that are no
    /// longer physically down so tap detection never gets stuck. Swallowed keys are
    /// skipped: Windows never saw their down, so their async state is always "up".
    /// </summary>
    void PruneStuckKeys(int current)
    {
        if (_held.Count == 0) return;
        _held.RemoveWhere(v => v != current && !_swallowed.Contains(v) && (GetAsyncKeyState(v) & 0x8000) == 0);
    }

    void FinishCapture()
    {
        var cb = _capture;
        _capture = null;
        var keys = _capList.ToList();
        _capList.Clear();
        _gesture.Clear();
        if (cb == null) return;

        Trigger? t;
        var normal = keys.Where(v => !KeyNames.IsModifier(v)).ToList();
        if (keys.Count == 1 && keys[0] == KeyNames.VK_ESCAPE) t = null;
        else if (normal.Count == 0)
            t = new Trigger(TriggerKind.Tap, keys.OrderBy(x => x).ToList(), ModFlags.None, 0);
        else
        {
            ModFlags mods = ModFlags.None;
            foreach (var v in keys.Where(KeyNames.IsModifier)) mods |= KeyNames.ToFlag(v);
            t = new Trigger(TriggerKind.Combo, new List<int>(), mods, normal[^1]);
        }
        _ui.Post(_ => cb(t), null);
    }

    ModFlags CurrentMods(int except)
    {
        ModFlags m = ModFlags.None;
        foreach (var v in _held)
            if (v != except) m |= KeyNames.ToFlag(v);
        return m;
    }

    void Post(Binding b) => _ui.Post(_ => Fired?.Invoke(b), null);

    static Native.INPUT Key(int vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = (ushort)vk,
                wScan = (ushort)MapVirtualKey((uint)vk, 0),
                dwFlags = (up ? KEYEVENTF_KEYUP : 0) | (KeyNames.IsExtended(vk) ? KEYEVENTF_EXTENDEDKEY : 0),
                dwExtraInfo = Marker
            }
        }
    };

    static void SendMask()
    {
        var inputs = new[] { Key(VK_MASK, false), Key(VK_MASK, true) };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>());
    }

    static void SendMaskThenUp(int vk)
    {
        var inputs = new[] { Key(VK_MASK, false), Key(VK_MASK, true), Key(vk, true) };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Native.INPUT>());
    }

    public void Dispose()
    {
        if (_kbHook != IntPtr.Zero) { UnhookWindowsHookEx(_kbHook); _kbHook = IntPtr.Zero; }
        if (_mouseHook != IntPtr.Zero) { UnhookWindowsHookEx(_mouseHook); _mouseHook = IntPtr.Zero; }
    }
}
