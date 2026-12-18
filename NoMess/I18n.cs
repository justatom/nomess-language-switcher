using System.Globalization;
using System.Text.Json;

namespace NoMess;

internal sealed record LangPack(string Code, string Name, string Font, bool Rtl, Dictionary<string, string> Strings);

/// <summary>
/// Interface translations. Built-in packs are embedded Lang\*.json files; any
/// &lt;code&gt;.json dropped into a "lang" folder next to the exe adds a language or
/// overrides a built-in one, so every language can be supported without a rebuild.
/// Missing keys fall back to English.
/// </summary>
internal static class I18n
{
    static readonly Dictionary<string, LangPack> Packs = new(StringComparer.OrdinalIgnoreCase);
    static LangPack _en = new("en", "English", "Segoe UI", false, new());

    public static LangPack Current { get; private set; } = _en;
    public static bool Rtl => Current.Rtl;
    public static string FontFamily => Current.Font;
    public static string UserFolder => Path.Combine(AppContext.BaseDirectory, "lang");

    public static IEnumerable<LangPack> Available =>
        Packs.Values.OrderBy(p => p.Code == "en" ? 0 : 1).ThenBy(p => p.Name, StringComparer.CurrentCulture);

    public static void Load()
    {
        Packs.Clear();
        var asm = typeof(I18n).Assembly;
        foreach (var res in asm.GetManifestResourceNames().Where(n => n.StartsWith("Lang.") && n.EndsWith(".json")))
        {
            using var s = asm.GetManifestResourceStream(res)!;
            using var r = new StreamReader(s);
            TryAdd(res[5..^5], r.ReadToEnd());
        }
        try
        {
            if (Directory.Exists(UserFolder))
                foreach (var f in Directory.GetFiles(UserFolder, "*.json"))
                    TryAdd(Path.GetFileNameWithoutExtension(f), File.ReadAllText(f));
        }
        catch { }
        if (Packs.TryGetValue("en", out var en)) _en = en;
    }

    static void TryAdd(string code, string json)
    {
        try
        {
            var d = JsonSerializer.Deserialize<Dictionary<string, string>>(json,
                new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (d == null) return;
            string font = d.GetValueOrDefault("_font") ?? "Segoe UI";
            if (!FontExists(font)) font = "Segoe UI";
            Packs[code] = new LangPack(code, d.GetValueOrDefault("_name") ?? code, font,
                string.Equals(d.GetValueOrDefault("_rtl"), "true", StringComparison.OrdinalIgnoreCase), d);
        }
        catch { /* a broken user file must not stop the app */ }
    }

    static HashSet<string>? _fonts;
    public static bool FontExists(string family)
    {
        _fonts ??= new HashSet<string>(
            new System.Drawing.Text.InstalledFontCollection().Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        return _fonts.Contains(family);
    }

    public static void Set(string code)
    {
        Current = Resolve(code);
    }

    public static LangPack Resolve(string code)
    {
        if (!string.Equals(code, "system", StringComparison.OrdinalIgnoreCase))
            return Packs.TryGetValue(code, out var p) ? p : _en;

        var ui = CultureInfo.CurrentUICulture;
        if (Packs.TryGetValue(ui.Name, out var exact)) return exact;
        if (ui.TwoLetterISOLanguageName == "zh")
        {
            bool trad = ui.Name.Contains("Hant") || ui.Name is "zh-TW" or "zh-HK" or "zh-MO";
            if (Packs.TryGetValue(trad ? "zh-Hant" : "zh-Hans", out var zh)) return zh;
        }
        if (Packs.TryGetValue(ui.TwoLetterISOLanguageName, out var two)) return two;
        var prefix = Packs.Values.FirstOrDefault(p => p.Code.StartsWith(ui.TwoLetterISOLanguageName + "-", StringComparison.OrdinalIgnoreCase));
        return prefix ?? _en;
    }

    public static string T(string key, params object[] args)
    {
        string s = Current.Strings.TryGetValue(key, out var v) && !string.IsNullOrEmpty(v) ? v
                 : _en.Strings.TryGetValue(key, out var e) ? e : key;
        if (args.Length == 0) return s;
        try { return string.Format(s, args); } catch { return s; }
    }

    /// <summary>Write the English file into the user "lang" folder as a starting point for a new translation.</summary>
    public static string EnsureTemplate()
    {
        Directory.CreateDirectory(UserFolder);
        string path = Path.Combine(UserFolder, "_template.en.json.txt");
        using var s = typeof(I18n).Assembly.GetManifestResourceStream("Lang.en.json");
        if (s != null)
        {
            using var f = File.Create(path);
            s.CopyTo(f);
        }
        string readme = Path.Combine(UserFolder, "README.txt");
        File.WriteAllText(readme,
            "Add a language:\r\n" +
            "1. Copy _template.en.json.txt to <language-code>.json (for example sw.json, km.json, lo.json).\r\n" +
            "2. Translate the values (keep the keys and {0} placeholders). Set _name to the language's own name,\r\n" +
            "   _font to a font that has its script, and _rtl to \"true\" for right-to-left scripts.\r\n" +
            "3. Restart NoMess Language Switcher and pick it under Appearance > Interface language.\r\n" +
            "A file with the same code as a built-in language replaces that translation.\r\n");
        return UserFolder;
    }
}
