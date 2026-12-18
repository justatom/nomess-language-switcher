using Microsoft.Win32;

namespace NoMess;

internal sealed class TrayContext : ApplicationContext, IAppHost
{
    readonly NotifyIcon _tray;
    readonly HotkeyEngine _engine;
    readonly OsdForm _osd = new();
    readonly System.Windows.Forms.Timer _poll = new() { Interval = 200 };
    readonly Control _dpiSource = new(); // system-DPI reference for the tray menu
    AppConfig _cfg;
    SettingsForm? _settings;
    IntPtr _shownHkl = (IntPtr)(-1);
    bool _lastSystemDark;

    public AppConfig Config => _cfg;
    public HotkeyEngine Engine => _engine;

    public bool Enabled
    {
        get => _engine.Enabled;
        set
        {
            _engine.Enabled = value;
            _shownHkl = (IntPtr)(-1);
            RefreshIcon();
            BuildMenu();
            _settings?.SyncEnabled();
        }
    }

    public TrayContext(AppConfig cfg)
    {
        _cfg = cfg;
        _engine = new HotkeyEngine();
        _engine.Apply(_cfg);
        _engine.Fired += OnFired;

        _tray = new NotifyIcon { Visible = true, Text = App.Name };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
        BuildMenu();

        _lastSystemDark = Theme.SystemPrefersDark();
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;

        Startup.Sync(_cfg.StartWithWindows);

        _poll.Tick += (_, _) => RefreshIcon();
        _poll.Start();
        RefreshIcon();
    }

    void BuildMenu()
    {
        var old = _tray.ContextMenuStrip;
        var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        menu.Items.Add(I18n.T("tray.settings"), null, (_, _) => ShowSettings());
        var pause = new ToolStripMenuItem(I18n.T("tray.pause")) { Checked = !_engine.Enabled };
        pause.Click += (_, _) => Enabled = !Enabled;
        menu.Items.Add(pause);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(I18n.T("tray.exit"), null, (_, _) => ExitThread());
        Theme.StyleMenu(menu, _dpiSource);
        _tray.ContextMenuStrip = menu;
        old?.Dispose();
    }

    void OnSystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (_cfg.Theme != ThemeMode.System) return;
        bool dark = Theme.SystemPrefersDark();
        if (dark == _lastSystemDark) return;
        _lastSystemDark = dark;
        ApplyVisual();
    }

    public void ShowSettings()
    {
        Log.Write($"ShowSettings existing={_settings != null} thread={Environment.CurrentManagedThreadId}");
        if (_settings is { IsDisposed: false })
        {
            if (_settings.WindowState == FormWindowState.Minimized) _settings.WindowState = FormWindowState.Normal;
            _settings.Activate();
            return;
        }
        try
        {
            _settings = new SettingsForm(this);
            _settings.FormClosed += (_, _) => _settings = null;
            _settings.Show();
            _settings.Activate();
            Log.Write($"settings shown visible={_settings.Visible} bounds={_settings.Bounds}");
        }
        catch (Exception ex) { Log.Write("settings failed: " + ex); }
    }

    public void ConfigChanged(bool visual)
    {
        _cfg.Save();
        _engine.Apply(_cfg);
        Startup.Sync(_cfg.StartWithWindows);
        _shownHkl = (IntPtr)(-1); // badge colours may have changed: redraw the tray icon
        RefreshIcon();
        if (visual) ApplyVisual();
    }

    void ApplyVisual()
    {
        Theme.Apply(_cfg.Theme);
        Theme.UserScale = _cfg.UiScale / 100f;
        I18n.Set(_cfg.UiLanguage);
        BuildMenu();
        _settings?.Rebuild();
    }

    void OnFired(Binding b)
    {
        if (b.Action == BindingAction.SetLayout && b.Layout != null)
            SwitchTo(LayoutSwitcher.FromHex(b.Layout));
        else
            ToggleNow();
    }

    void ToggleNow()
    {
        var installed = LayoutSwitcher.Installed();
        var cycle = _cfg.CycleLayouts.Count > 0
            ? installed.Where(l => _cfg.CycleLayouts.Contains(l.Hex)).Select(l => l.Hkl).ToList()
            : installed.Select(l => l.Hkl).ToList();
        if (cycle.Count == 0) cycle = installed.Select(l => l.Hkl).ToList();
        SwitchTo(LayoutSwitcher.NextInCycle(LayoutSwitcher.Current(), cycle));
    }

    void SwitchTo(IntPtr hkl)
    {
        Log.Write($"switch -> {LayoutSwitcher.ToHex(hkl)} (current {LayoutSwitcher.ToHex(LayoutSwitcher.Current())}) thread={Environment.CurrentManagedThreadId}");
        LayoutSwitcher.Activate(hkl);
        UpdateIcon(hkl);
        if (_cfg.ShowOsd) FlashBadge(hkl);
    }

    void FlashBadge(IntPtr hkl)
    {
        string hex = LayoutSwitcher.ToHex(hkl);
        var info = LayoutSwitcher.Installed().FirstOrDefault(l => l.Hex == hex);
        string name = info?.Name.Split(" — ")[0] ?? "";
        try { _osd.Flash(_cfg, hex, LayoutSwitcher.ShortCode(hkl), name); }
        catch (Exception ex) { Log.Write("badge failed: " + ex); }
    }

    /// <summary>Show the badge for the current language (Preview button).</summary>
    public void PreviewBadge() => FlashBadge(LayoutSwitcher.Current());

    void RefreshIcon() => UpdateIcon(LayoutSwitcher.Current());

    void UpdateIcon(IntPtr hkl)
    {
        if (hkl == _shownHkl) return;
        _shownHkl = hkl;
        string code = LayoutSwitcher.ShortCode(hkl);
        _tray.Icon = TrayIconFactory.Get(code, !_engine.Enabled, _cfg.StyleFor(LayoutSwitcher.ToHex(hkl), code));
        string text = $"{App.Name} — " + (_engine.Enabled ? code : I18n.T("tray.paused"));
        _tray.Text = text.Length > 127 ? text[..127] : text;
    }

    protected override void ExitThreadCore()
    {
        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        _poll.Stop();
        _engine.Dispose();
        _settings?.Close();
        _tray.Visible = false;
        _tray.Dispose();
        _osd.Dispose();
        _dpiSource.Dispose();
        base.ExitThreadCore();
    }
}

/// <summary>Registers the app under HKCU\...\Run so it starts at sign-in. The config is the source of truth.</summary>
internal static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = App.Name;
    const string LegacyName = "LangKey";

    static string Command => $"\"{Environment.ProcessPath}\" --startup";

    public static bool IsRegistered()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(Name) is string;
    }

    /// <summary>Make the Run entry match the setting (and point at this exe, in case it moved).</summary>
    public static void Sync(bool enabled)
    {
        if (App.DevInstance) return;
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (k.GetValue(LegacyName) != null) k.DeleteValue(LegacyName, false);
            if (enabled)
            {
                if (k.GetValue(Name) as string != Command) k.SetValue(Name, Command);
            }
            else if (k.GetValue(Name) != null) k.DeleteValue(Name, false);
        }
        catch (Exception ex) { Log.Write("startup sync failed: " + ex.Message); }
    }
}
