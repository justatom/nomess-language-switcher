namespace NoMess;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        string? Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        if (Arg("--make-icon") is { } icoPath) { I18n.Load(); Visual.WriteIco(icoPath); return; }

        bool render = Arg("--render") != null;
        using var mutex = new Mutex(true, @"Local\NoMessLanguageSwitcher.SingleInstance", out bool first);
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NoMessLanguageSwitcher.ShowSettings");
        if (!first && !render)
        {
            showEvent.Set(); // ask the running copy to open its settings
            return;
        }

        Log.On = args.Contains("--debug");
        Log.Write($"start thread={Environment.CurrentManagedThreadId}");
        ApplicationConfiguration.Initialize();
        Application.SetCompatibleTextRenderingDefault(false);

        I18n.Load();
        var cfg = AppConfig.Load();
        if (Arg("--theme") is { } th && Enum.TryParse<ThemeMode>(th, true, out var tm)) cfg.Theme = tm;
        if (Arg("--lang") is { } lg) cfg.UiLanguage = lg;
        if (Arg("--scale") is { } sc && int.TryParse(sc, out var scv)) cfg.UiScale = scv;
        Theme.Apply(cfg.Theme);
        Theme.UserScale = Math.Clamp(cfg.UiScale, 70, 250) / 100f;
        I18n.Set(cfg.UiLanguage);

        // The hook posts work back to this (UI) thread. Install the WinForms context explicitly:
        // relying on Control creation to auto-install it can leave a plain context that runs
        // posted work on thread-pool threads.
        var uiContext = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);

        if (render) { RenderForReview(Arg("--render")!, cfg); return; }

        var ctx = new TrayContext(cfg);
        ThreadPool.RegisterWaitForSingleObject(showEvent, (_, _) =>
        {
            Log.Write("show-settings signal");
            uiContext.Post(_ => ctx.ShowSettings(), null);
        }, null, -1, false);
        // First run (or launched by hand): show settings. At sign-in (--startup) stay quietly in the tray.
        if (!args.Contains("--startup") || args.Contains("--settings")) ctx.ShowSettings();
        Application.Run(ctx);
    }

    sealed class PreviewHost : IAppHost
    {
        public PreviewHost(AppConfig c, HotkeyEngine e) { Config = c; Engine = e; }
        public AppConfig Config { get; }
        public HotkeyEngine Engine { get; }
        public bool Enabled { get; set; } = true;
        public void ConfigChanged(bool visual) { }
    }

    /// <summary>Dev aid: save screenshots of the windows to a folder.</summary>
    static void RenderForReview(string dir, AppConfig cfg)
    {
        using var engine = new HotkeyEngine();
        engine.Enabled = false;
        string tag = $"{cfg.Theme}-{I18n.Current.Code}-{cfg.UiScale}".ToLowerInvariant();

        void Snap(Form f, string name)
        {
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(-5000, -5000);
            f.Show();
            Application.DoEvents();
            using var bmp = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
            bmp.Save(Path.Combine(dir, name));
            f.Close();
        }

        var settings = new SettingsForm(new PreviewHost(cfg, engine));
        // render the full content height, not just the visible window
        settings.MaximumSize = Size.Empty;
        Snap(settings, $"settings-{tag}.png");

        // short window (content scrolls) — guards against layout loops with the scroll bar
        var shortForm = new SettingsForm(new PreviewHost(cfg, engine));
        shortForm.ClientSize = new Size(shortForm.ClientSize.Width, Theme.S(shortForm, 480));
        Snap(shortForm, $"short-{tag}.png");

        // live switch: same window, rebuilt after theme + language + size change (what the settings do at runtime)
        var live = new SettingsForm(new PreviewHost(cfg, engine));
        live.StartPosition = FormStartPosition.Manual;
        live.Location = new Point(-5000, -5000);
        live.Show();
        Application.DoEvents();
        Theme.Apply(Theme.P.Dark ? ThemeMode.Light : ThemeMode.Dark);
        Theme.UserScale = 1.25f;
        I18n.Set("th");
        live.Rebuild();
        live.MaximumSize = Size.Empty;
        Snap(live, $"rebuilt-{tag}.png");
        Theme.Apply(cfg.Theme);
        Theme.UserScale = cfg.UiScale / 100f;
        I18n.Set(cfg.UiLanguage);

        var tap = cfg.Bindings.FirstOrDefault(b => b.Kind == TriggerKind.Tap) ?? cfg.Bindings.FirstOrDefault()
                  ?? new Binding { Kind = TriggerKind.Combo, Key = 0x14 };
        Snap(new BindingDialog(tap, LayoutSwitcher.Installed(), engine), $"dialog-{tag}.png");
    }
}
