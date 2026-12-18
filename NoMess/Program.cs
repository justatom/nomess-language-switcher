namespace NoMess;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        string? Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        if (Arg("--make-icon") is { } icoPath) { I18n.Load(); Visual.WriteIco(icoPath); return; }

        bool render = Arg("--render") != null;
        // --dev-instance: a separate instance for automated tests, alongside the copy the user runs
        App.DevInstance = args.Contains("--dev-instance");
        string inst = App.DevInstance ? ".Dev" : "";
        using var mutex = new Mutex(true, @"Local\NoMessLanguageSwitcher.SingleInstance" + inst, out bool first);
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NoMessLanguageSwitcher.ShowSettings" + inst);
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
        public void PreviewBadge() { }
    }

    /// <summary>Dev aid: badge samples on light and dark backgrounds, plus CSS parser results.</summary>
    static void RenderBadgeSheet(string dir)
    {
        var samples = new (string label, string? name, BadgeStyle st)[]
        {
            ("TH", "ไทย", BadgeStyleDefaults.For("TH")),
            ("EN", "English", BadgeStyleDefaults.For("EN")),
            ("ไทย", null, new BadgeStyle { Background = GradientPresets.All[0].Css }),
            ("TH", "ไทย", new BadgeStyle { Background = "background-image: linear-gradient(120deg, #f6d365 0%, #fda085 100%);", TextColor = "#3A1F00" }),
            ("EN", "English", new BadgeStyle { Background = "background: #00FF87;\nbackground: linear-gradient(90deg, rgba(0, 255, 135, 1) 0%, rgba(96, 239, 255, 1) 100%);", TextColor = "#06281E", Font = "Georgia" }),
            ("日本語", "Japanese", new BadgeStyle { Background = "radial-gradient(circle 248px at center, #16d9e3 0%, #30c7ec 47%, #46aef7 100%)" }),
            ("AR", "العربية", new BadgeStyle { Background = "linear-gradient(to left, #BDBBBE 0%, #9D9EA3 100%), radial-gradient(88% 271%, rgba(255, 255, 255, 0.25) 0%, rgba(254, 254, 254, 0.25) 1%, rgba(0, 0, 0, 0.25) 100%), radial-gradient(50% 100%, rgba(255, 255, 255, 0.30) 0%, rgba(0, 0, 0, 0.30) 100%)", TextColor = "#1B1B1B" }),
            ("TH", "ไทย", new BadgeStyle { Background = "#0F6CBD", BackgroundOpacity = 0, TextColor = "#FFFFFF" }),
            ("EN", "50% bg", new BadgeStyle { Background = "linear-gradient(-225deg, #FF057C 0%, #8D0B93 50%, #321575 100%)", BackgroundOpacity = 50 }),
            ("KO", "60% all", new BadgeStyle { Background = "https://coolors.co/264653-2a9d8f-e9c46a", Opacity = 60 }),
        };
        int W = 900, rowH = 70;
        using var sheet = new Bitmap(W, rowH * samples.Length, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.FromArgb(243, 243, 243));
            using (var dark = new SolidBrush(Color.FromArgb(32, 32, 32))) g.FillRectangle(dark, W / 2, 0, W / 2, sheet.Height);
            for (int i = 0; i < samples.Length; i++)
            {
                var (label, name, st) = samples[i];
                using var b = BadgeRenderer.Render(st, label, name, 1.5f);
                var ia = new System.Drawing.Imaging.ImageAttributes();
                var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = st.Opacity / 100f };
                ia.SetColorMatrix(cm);
                foreach (int x0 in new[] { 30, W / 2 + 30 })
                    g.DrawImage(b, new Rectangle(x0, i * rowH + (rowH - b.Height) / 2, b.Width, b.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, ia);
                using var tf = new Font("Segoe UI", 11, GraphicsUnit.Pixel);
                g.DrawString($"{BadgeRenderer.WorstContrast(st):0.0}:1", tf, Brushes.Gray, W / 2 - 60, i * rowH + 28);
            }
        }
        sheet.Save(Path.Combine(dir, "badges.png"));

        var lines = new List<string>();
        foreach (var css in new[]
        {
            "linear-gradient(to right, #ff8177 0%, #ff867a 0%, #ff8c7f 21%, #f99185 52%, #cf556c 78%, #b12a5b 100%)",
            "background-image: linear-gradient(-20deg, #b721ff 0%, #21d4fd 100%);",
            "background: rgb(0,255,135);\nbackground: linear-gradient(90deg, rgba(0,255,135,1) 0%, rgba(96,239,255,1) 100%);",
            "linear-gradient(to right, #434343 0%, black 100%)",
            "-webkit-linear-gradient(left, #f00, #00f)",
            "linear-gradient(red, yellow 30%, blue)",
            "radial-gradient(at top center, rgba(255,255,255,0.40) 0%, rgba(0,0,0,0.40) 120%) #989898",
            "hsl(210 80% 40%)", "#abc", "264653-2a9d8f-e9c46a-f4a261-e76f51", "rebeccapurple", "nonsense text",
        })
        {
            var bg = CssBackground.Parse(css);
            lines.Add(css.Replace("\n", " ") + "\n  => " + (bg == null ? "null" :
                $"layers={bg.Layers.Count} base={(bg.Base is { } c ? CssBackground.Hex(c) : "-")} simple={bg.IsSimpleLinear} css={bg.ToCss()} " +
                string.Join(" | ", bg.Layers.Select(l => (l.Radial ? $"radial c={l.Center} r={l.RadiusFraction}/{l.CirclePx}" : $"angle={l.Angle}") + ": " +
                    string.Join(", ", l.Stops.Select(s => $"{CssBackground.Hex(s.Color)}@{s.Pos:0.##}"))))));
        }
        File.WriteAllLines(Path.Combine(dir, "parse.txt"), lines);
        RenderPresetSheet(dir);
        GridSelfTest(dir);
    }

    /// <summary>Dev aid: save screenshots of the windows to a folder.</summary>
    /// <summary>Dev: drive the preset grid with window messages (wheel, click, keys) and log what happened.</summary>
    static void GridSelfTest(string dir)
    {
        // WinForms swaps the thread's sync context when the test form goes away; put the app's back afterwards
        var ctx = SynchronizationContext.Current;
        try { GridSelfTestCore(dir); }
        finally { SynchronizationContext.SetSynchronizationContext(ctx); }
    }

    static void GridSelfTestCore(string dir)
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        var log = new List<string>();
        using var form = new Form { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), ClientSize = new Size(560, 400) };
        var grid = new GradientGrid(GradientPresets.All) { Columns = 8, VisibleRows = 5, Location = new Point(10, 10), Size = new Size(532, 174) };
        GradientPreset? picked = null;
        grid.Picked += p => picked = p;
        form.Controls.Add(grid);
        form.Show();
        Application.DoEvents();
        IntPtr L(int x, int y) => (IntPtr)((y << 16) | (x & 0xFFFF));
        IntPtr Wheel(int delta) => (IntPtr)((delta & 0xFFFF) << 16);
        var screen = grid.PointToScreen(new Point(100, 50));
        log.Add($"start scroll={grid.ScrollOffset} matches={grid.MatchCount}");
        SendMessage(grid.Handle, 0x020A, Wheel(-120), L(screen.X, screen.Y));
        log.Add($"wheel down -> scroll={grid.ScrollOffset}");
        SendMessage(grid.Handle, 0x020A, Wheel(120), L(screen.X, screen.Y));
        log.Add($"wheel up -> scroll={grid.ScrollOffset}");
        SendMessage(grid.Handle, 0x020A, Wheel(120), L(screen.X, screen.Y));
        log.Add($"wheel up at top -> scroll={grid.ScrollOffset} (should stay 0 and pass to the page)");
        // click the third chip of the first row
        int cx = (grid.Width - 14) / 8 * 2 + 20, cy = 15;
        SendMessage(grid.Handle, 0x0201, (IntPtr)1, L(cx, cy));
        SendMessage(grid.Handle, 0x0202, IntPtr.Zero, L(cx, cy));
        log.Add($"click chip 3 -> {picked?.Source} #{picked?.Number} {picked?.Name}");
        grid.Focus();
        SendMessage(grid.Handle, 0x0100, (IntPtr)Keys.Right, IntPtr.Zero);
        SendMessage(grid.Handle, 0x0100, (IntPtr)Keys.Down, IntPtr.Zero);
        SendMessage(grid.Handle, 0x0101, (IntPtr)Keys.Enter, IntPtr.Zero);
        log.Add($"Right, Down, Enter -> {picked?.Source} #{picked?.Number} {picked?.Name} (expect W012)");
        SendMessage(grid.Handle, 0x0100, (IntPtr)Keys.End, IntPtr.Zero);
        SendMessage(grid.Handle, 0x0101, (IntPtr)Keys.Enter, IntPtr.Zero);
        log.Add($"End, Enter -> {picked?.Source} #{picked?.Number} {picked?.Name}, scroll={grid.ScrollOffset}");
        grid.SetFilter(GradientSource.WebGradients, "#ff9a9e");
        log.Add($"filter WebGradients '#ff9a9e' -> {grid.MatchCount} matches, scroll={grid.ScrollOffset}");
        grid.SetFilter(null, "BLUE");
        log.Add($"filter all 'BLUE' -> {grid.MatchCount} matches");
        form.Close();
        File.WriteAllLines(Path.Combine(dir, "gridtest.txt"), log);
    }

    /// <summary>Dev: every built-in gradient as a labelled chip, plus a list of any that fail to parse.</summary>
    static void RenderPresetSheet(string dir)
    {
        var all = GradientPresets.All;
        const int cols = 12, cw = 150, ch = 54, lh = 16, gap = 6;
        int rows = (all.Length + cols - 1) / cols;
        using var sheet = new Bitmap(cols * (cw + gap) + gap, rows * (ch + lh + gap) + gap);
        using var g = Graphics.FromImage(sheet);
        g.Clear(Color.White);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using var font = new Font("Segoe UI", 8f);
        var bad = new List<string>();
        for (int i = 0; i < all.Length; i++)
        {
            int x = gap + i % cols * (cw + gap), y = gap + i / cols * (ch + lh + gap);
            var bg = CssBackground.Parse(all[i].Css);
            if (bg == null) { bad.Add($"{all[i].Source} {all[i].Number} {all[i].Name}: {all[i].Css}"); g.FillRectangle(Brushes.Red, x, y, cw, ch); }
            else { g.SetClip(new Rectangle(x, y, cw, ch)); bg.Paint(g, new RectangleF(x, y, cw, ch)); g.ResetClip(); }
            g.DrawString($"{(all[i].Source == GradientSource.WebGradients ? "W" : "C")}{all[i].Number:000} {all[i].Name}", font, Brushes.Black, x, y + ch);
        }
        sheet.Save(Path.Combine(dir, "presets.png"));
        File.WriteAllLines(Path.Combine(dir, "presets.txt"), new[] { $"{all.Length} presets, {bad.Count} failed" }.Concat(bad));
    }

    static void RenderForReview(string dir, AppConfig cfg)
    {
        RenderBadgeSheet(dir);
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

        // badge windows
        BadgeStyleDialog.NoHeightLimit = true;
        var layouts = LayoutSwitcher.Installed();
        var lay = layouts.FirstOrDefault(l => l.Code == "TH") ?? layouts[0];
        Snap(new BadgeStyleDialog(new BadgeStyle { Background = GradientPresets.All[250].Css, Text = "ไทย" }, lay, cfg.BadgeShowName), $"style-gradient-{tag}.png");
        var search = new BadgeStyleDialog(new BadgeStyle { Background = GradientPresets.All[250].Css }, lay, cfg.BadgeShowName);
        search.DevFilter(2, "sunset");
        Snap(search, $"style-search-{tag}.png");
        var none = new BadgeStyleDialog(new BadgeStyle { Background = GradientPresets.All[250].Css }, lay, cfg.BadgeShowName);
        none.DevFilter(0, "zzzz");
        Snap(none, $"style-none-{tag}.png");
        Snap(new BadgeStyleDialog(BadgeStyleDefaults.For(lay.Code), lay, cfg.BadgeShowName), $"style-solid-{tag}.png");
        Snap(new BadgeStyleDialog(new BadgeStyle { Background = "linear-gradient(to left, #BDBBBE 0%, #9D9EA3 100%), radial-gradient(50% 100%, rgba(255,255,255,.3) 0%, rgba(0,0,0,.3) 100%)", TextColor = "#1B1B1B", BackgroundOpacity = 40 }, lay, cfg.BadgeShowName), $"style-layered-{tag}.png");
        var fixedCfg = cfg.Clone();
        fixedCfg.BadgePosition = BadgePosition.Fixed;
        fixedCfg.BadgeStyles[lay.Hex] = new BadgeStyle { Background = GradientPresets.All[19].Css };
        var fixedForm = new SettingsForm(new PreviewHost(fixedCfg, engine));
        fixedForm.MaximumSize = Size.Empty;
        Snap(fixedForm, $"settings-fixed-{tag}.png");

        var tap = cfg.Bindings.FirstOrDefault(b => b.Kind == TriggerKind.Tap) ?? cfg.Bindings.FirstOrDefault()
                  ?? new Binding { Kind = TriggerKind.Combo, Key = 0x14 };
        Snap(new BindingDialog(tap, LayoutSwitcher.Installed(), engine), $"dialog-{tag}.png");
    }
}
