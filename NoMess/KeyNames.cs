namespace NoMess;

internal static class KeyNames
{
    public const int VK_LSHIFT = 0xA0, VK_RSHIFT = 0xA1, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3,
                     VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_LWIN = 0x5B, VK_RWIN = 0x5C,
                     VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_ESCAPE = 0x1B;

    public static bool IsModifier(int vk) => vk is VK_LSHIFT or VK_RSHIFT or VK_LCONTROL or VK_RCONTROL
        or VK_LMENU or VK_RMENU or VK_LWIN or VK_RWIN or VK_SHIFT or VK_CONTROL or VK_MENU;

    public static ModFlags ToFlag(int vk) => vk switch
    {
        VK_LSHIFT or VK_RSHIFT or VK_SHIFT => ModFlags.Shift,
        VK_LCONTROL or VK_RCONTROL or VK_CONTROL => ModFlags.Ctrl,
        VK_LMENU or VK_RMENU or VK_MENU => ModFlags.Alt,
        VK_LWIN or VK_RWIN => ModFlags.Win,
        _ => ModFlags.None
    };

    /// <summary>Keys that need KEYEVENTF_EXTENDEDKEY when injected.</summary>
    public static bool IsExtended(int vk) => vk is VK_RCONTROL or VK_RMENU or VK_LWIN or VK_RWIN;

    public static string Name(int vk) => vk switch
    {
        VK_LSHIFT => "Left Shift",
        VK_RSHIFT => "Right Shift",
        VK_LCONTROL => "Left Ctrl",
        VK_RCONTROL => "Right Ctrl",
        VK_LMENU => "Left Alt",
        VK_RMENU => "Right Alt",
        VK_LWIN => "Left Win",
        VK_RWIN => "Right Win",
        0x14 => "CapsLock",
        0xC0 => "` ~",
        0x20 => "Space",
        0x91 => "ScrollLock",
        0x13 => "Pause",
        0x2D => "Insert",
        0x5D => "Menu",
        0x09 => "Tab",
        0x0D => "Enter",
        0x08 => "Backspace",
        0xBA => ";",
        0xBB => "=",
        0xBC => ",",
        0xBD => "-",
        0xBE => ".",
        0xBF => "/",
        0xDB => "[",
        0xDC => "\\",
        0xDD => "]",
        0xDE => "'",
        >= 0x30 and <= 0x39 => ((char)vk).ToString(),
        >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => "F" + (vk - 0x6F),
        _ => ((Keys)vk).ToString()
    };

    /// <summary>Key labels for drawing as key caps, in press order.</summary>
    public static List<string> Parts(Binding b)
    {
        if (b.Kind == TriggerKind.Tap) return b.TapKeys.Select(Name).ToList();
        var parts = new List<string>();
        if (b.Mods.HasFlag(ModFlags.Ctrl)) parts.Add("Ctrl");
        if (b.Mods.HasFlag(ModFlags.Alt)) parts.Add("Alt");
        if (b.Mods.HasFlag(ModFlags.Shift)) parts.Add("Shift");
        if (b.Mods.HasFlag(ModFlags.Win)) parts.Add("Win");
        if (b.Key != 0) parts.Add(Name(b.Key));
        return parts;
    }

    public static string Describe(Binding b) =>
        (b.Kind == TriggerKind.Tap ? I18n.T("trigger.tap") + " " : "") + string.Join(" + ", Parts(b));
}
