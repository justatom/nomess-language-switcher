using System.Globalization;
using System.Runtime.InteropServices;
using static NoMess.Native;

namespace NoMess;

internal sealed record LayoutInfo(IntPtr Hkl, string Hex, string Code, string Name);

internal static class LayoutSwitcher
{
    static IntPtr _lastSet;

    public static string ToHex(IntPtr hkl) => ((ulong)hkl.ToInt64() & 0xFFFFFFFF).ToString("X8");

    public static IntPtr FromHex(string hex) =>
        (IntPtr)unchecked((int)uint.Parse(hex, NumberStyles.HexNumber));

    public static List<LayoutInfo> Installed()
    {
        int n = GetKeyboardLayoutList(0, null);
        var list = new IntPtr[n];
        GetKeyboardLayoutList(n, list);

        var names = new Dictionary<long, string>();
        foreach (InputLanguage il in InputLanguage.InstalledInputLanguages)
        {
            var c = il.Culture.IsNeutralCulture || il.Culture.Parent == CultureInfo.InvariantCulture ? il.Culture : il.Culture.Parent;
            names[il.Handle.ToInt64() & 0xFFFFFFFF] = $"{c.NativeName} — {il.LayoutName}";
        }

        return list.Select(h => new LayoutInfo(h, ToHex(h), ShortCode(h),
            names.TryGetValue(h.ToInt64() & 0xFFFFFFFF, out var nm) ? nm : ToHex(h))).ToList();
    }

    public static string ShortCode(IntPtr hkl)
    {
        int lcid = (int)(hkl.ToInt64() & 0xFFFF);
        try { return new CultureInfo(lcid).TwoLetterISOLanguageName.ToUpperInvariant(); }
        catch { return lcid.ToString("X4"); }
    }

    /// <summary>
    /// The window that receives typing. In WebView2/Electron/CEF apps (Teams, Slack, VS Code…)
    /// that is a child window owned by another process and thread than the top-level window.
    /// </summary>
    static IntPtr FocusWindow(out IntPtr foreground)
    {
        foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero) return IntPtr.Zero;
        var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        uint tid = GetWindowThreadProcessId(foreground, out _);
        return GetGUIThreadInfo(tid, ref gti) && gti.hwndFocus != IntPtr.Zero ? gti.hwndFocus : foreground;
    }

    /// <summary>Layout of the thread the user is typing into (not the top-level window's thread).</summary>
    public static IntPtr Current()
    {
        IntPtr focus = FocusWindow(out _);
        if (focus == IntPtr.Zero) return _lastSet;
        IntPtr hkl = GetKeyboardLayout(GetWindowThreadProcessId(focus, out _));
        return hkl == IntPtr.Zero ? _lastSet : hkl;
    }

    /// <summary>
    /// Ask the focused window to switch layout. PostMessage never blocks, so a busy
    /// app can't stall us; the request is just queued for it.
    /// </summary>
    public static void Activate(IntPtr hkl)
    {
        IntPtr target = FocusWindow(out IntPtr fg);
        if (target == IntPtr.Zero) return;

        PostMessage(target, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);
        if (target != fg) PostMessage(fg, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);
        _lastSet = hkl;
    }

    public static IntPtr NextInCycle(IntPtr current, IReadOnlyList<IntPtr> cycle)
    {
        if (cycle.Count == 0) return current;
        long cur = current.ToInt64() & 0xFFFFFFFF;
        int idx = -1;
        for (int i = 0; i < cycle.Count; i++)
            if ((cycle[i].ToInt64() & 0xFFFFFFFF) == cur) { idx = i; break; }
        return cycle[(idx + 1) % cycle.Count];
    }

    /// <summary>Screen point near the text caret, or null when the app doesn't expose one.</summary>
    public static Point? CaretPosition()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg == IntPtr.Zero) return null;
        uint tid = GetWindowThreadProcessId(fg, out _);
        var gti = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        if (!GetGUIThreadInfo(tid, ref gti) || gti.hwndCaret == IntPtr.Zero) return null;
        var p = new POINT { X = gti.rcCaret.Left, Y = gti.rcCaret.Bottom };
        if (!ClientToScreen(gti.hwndCaret, ref p)) return null;
        return new Point(p.X, p.Y);
    }
}
