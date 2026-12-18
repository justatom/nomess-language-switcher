using System.Text.Json;
using System.Text.Json.Serialization;

namespace NoMess;

[Flags]
public enum ModFlags { None = 0, Ctrl = 1, Alt = 2, Shift = 4, Win = 8 }

/// <summary>
/// Tap   = one or more modifier keys (left/right specific) pressed and released alone,
///         e.g. "tap Right Shift" or "Left Ctrl + Left Shift". Fires on release.
/// Combo = optional modifiers + one normal key, e.g. "CapsLock", "Ctrl+Space", "`".
///         Fires instantly on key down and can swallow the key.
/// </summary>
public enum TriggerKind { Tap, Combo }

public enum BindingAction { Toggle, SetLayout }

public sealed class Binding
{
    public TriggerKind Kind { get; set; }
    public List<int> TapKeys { get; set; } = new();
    public ModFlags Mods { get; set; }
    public int Key { get; set; }
    public BindingAction Action { get; set; }
    /// <summary>HKL as hex string, e.g. "041E041E". Used when Action = SetLayout.</summary>
    public string? Layout { get; set; }
    /// <summary>Combo only: swallow the key so the app never sees it.</summary>
    public bool Suppress { get; set; } = true;

    public Binding Clone() => new()
    {
        Kind = Kind, TapKeys = new List<int>(TapKeys), Mods = Mods, Key = Key,
        Action = Action, Layout = Layout, Suppress = Suppress
    };

    public bool SameTrigger(Binding o) =>
        Kind == o.Kind && (Kind == TriggerKind.Tap
            ? TapKeys.OrderBy(x => x).SequenceEqual(o.TapKeys.OrderBy(x => x))
            : Mods == o.Mods && Key == o.Key);
}

public enum ThemeMode { System, Light, Dark }

/// <summary>Where the language badge appears.</summary>
public enum BadgePosition { Caret, Mouse, Center, Top, Bottom, Fixed }

/// <summary>Look of the badge for one keyboard language. Null/empty values mean "default".</summary>
public sealed class BadgeStyle
{
    /// <summary>Label text; empty = the language code (EN, TH…).</summary>
    public string? Text { get; set; }
    public string Font { get; set; } = "Segoe UI";
    public bool Bold { get; set; } = true;
    public string TextColor { get; set; } = "#FFFFFF";
    /// <summary>CSS background: a colour (#0F6CBD, rgb(…)) or a linear/radial-gradient(…), as copied from webgradients.com or coolors.co.</summary>
    public string Background { get; set; } = "#0F6CBD";
    /// <summary>Background alpha in percent; text stays opaque.</summary>
    public int BackgroundOpacity { get; set; } = 100;
    /// <summary>Whole-badge alpha in percent.</summary>
    public int Opacity { get; set; } = 100;

    public BadgeStyle Clone() => (BadgeStyle)MemberwiseClone();
}

internal static class App
{
    public const string Name = "NoMess Language Switcher";
    public const string FileBase = "NoMess";
    /// <summary>Test instance (--dev-instance): never touches the user's Run registry entry.</summary>
    public static bool DevInstance { get; set; }
    public static string Version =>
        typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";
}

public sealed class AppConfig
{
    public List<Binding> Bindings { get; set; } = new();
    public bool ShowOsd { get; set; } = true;
    public int TapTimeoutMs { get; set; } = 500;
    /// <summary>Layouts the Toggle action cycles through (hex HKL). Empty = all installed.</summary>
    public List<string> CycleLayouts { get; set; } = new();
    /// <summary>Keep the app registered to run at sign-in (HKCU\...\Run).</summary>
    public bool StartWithWindows { get; set; } = true;
    public ThemeMode Theme { get; set; } = ThemeMode.System;
    /// <summary>Interface size in percent, on top of Windows display scaling.</summary>
    public int UiScale { get; set; } = 100;
    /// <summary>Interface language code (file name in Lang\), or "system".</summary>
    public string UiLanguage { get; set; } = "en";

    public BadgePosition BadgePosition { get; set; } = BadgePosition.Caret;
    /// <summary>Fixed position: badge centre as a fraction (0–1) of the screen's working area.</summary>
    public double BadgeX { get; set; } = 0.5;
    public double BadgeY { get; set; } = 0.12;
    /// <summary>Fixed position: device name of the screen (e.g. \\.\DISPLAY1); falls back to the primary screen.</summary>
    public string? BadgeScreen { get; set; }
    /// <summary>Badge size in percent.</summary>
    public int BadgeSize { get; set; } = 100;
    public bool BadgeShowName { get; set; } = true;
    /// <summary>Per keyboard layout (hex HKL, e.g. "041E041E"). Missing = default look for that language.</summary>
    public Dictionary<string, BadgeStyle> BadgeStyles { get; set; } = new();

    /// <summary>The style used for a layout: the saved one, or the default colour for its language.</summary>
    public BadgeStyle StyleFor(string hex, string code) =>
        BadgeStyles.TryGetValue(hex, out var s) ? s : BadgeStyleDefaults.For(code);

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string FilePath { get; } = ResolvePath();

    static string ResolvePath()
    {
        // Portable: keep config next to the exe when that folder is writable.
        string exeDir = AppContext.BaseDirectory;
        string file = App.FileBase + ".config.json";
        try
        {
            string probe = Path.Combine(exeDir, ".write-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return Path.Combine(exeDir, file);
        }
        catch
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), App.Name);
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, file);
        }
    }

    public static AppConfig Load()
    {
        try
        {
            // migrate settings from the earlier "LangKey" build
            string old = Path.Combine(Path.GetDirectoryName(FilePath)!, "LangKey.config.json");
            if (!File.Exists(FilePath) && File.Exists(old)) File.Move(old, FilePath);
        }
        catch { }
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), Json) ?? Default();
        }
        catch { /* fall through to defaults */ }
        var d = Default();
        d.Save();
        return d;
    }

    public void Save()
    {
        UiScale = Math.Clamp(UiScale, 70, 250);
        BadgeSize = Math.Clamp(BadgeSize, 50, 300);
        BadgeX = Math.Clamp(BadgeX, 0, 1);
        BadgeY = Math.Clamp(BadgeY, 0, 1);
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json)); } catch { }
    }

    public static AppConfig Default() => new()
    {
        Bindings =
        {
            // CapsLock = toggle (Shift+CapsLock still works as normal Caps Lock)
            new Binding { Kind = TriggerKind.Combo, Key = 0x14, Action = BindingAction.Toggle, Suppress = true },
        }
    };

    public AppConfig Clone()
    {
        var json = JsonSerializer.Serialize(this, Json);
        return JsonSerializer.Deserialize<AppConfig>(json, Json)!;
    }
}
