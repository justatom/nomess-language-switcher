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

internal static class App
{
    public const string Name = "NoMess Language Switcher";
    public const string FileBase = "NoMess";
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
