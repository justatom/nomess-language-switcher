using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NoMess;

internal static class BadgeStyleDefaults
{
    public static BadgeStyle For(string code) => new()
    {
        Background = CssBackground.Hex(Visual.LangColor(code)),
        TextColor = "#FFFFFF",
    };
}

/// <summary>Gradient presets from WebGradients.com (MIT licence, © itmeo).</summary>
internal static class GradientPresets
{
    public static readonly (string Name, string Css)[] All =
    {
        ("Plum Plate", "linear-gradient(135deg, #667eea 0%, #764ba2 100%)"),
        ("Deep Blue", "linear-gradient(to right, #6a11cb 0%, #2575fc 100%)"),
        ("Sharp Blues", "linear-gradient(to top, #00c6fb 0%, #005bea 100%)"),
        ("Night Sky", "linear-gradient(to top, #1e3c72 0%, #1e3c72 1%, #2a5298 100%)"),
        ("Perfect Blue", "linear-gradient(-225deg, #3D4E81 0%, #5753C9 48%, #6E7FF3 100%)"),
        ("Morpheus Den", "linear-gradient(to top, #30cfd0 0%, #330867 100%)"),
        ("Mind Crawl", "linear-gradient(-225deg, #473B7B 0%, #3584A7 51%, #30D2BE 100%)"),
        ("Aqua Splash", "linear-gradient(15deg, #13547a 0%, #80d0c7 100%)"),
        ("Grown Early", "linear-gradient(to top, #0ba360 0%, #3cba92 100%)"),
        ("Eternal Constance", "linear-gradient(to top, #09203f 0%, #537895 100%)"),
        ("Midnight Bloom", "linear-gradient(-20deg, #2b5876 0%, #4e4376 100%)"),
        ("Vicious Stance", "linear-gradient(60deg, #29323c 0%, #485563 100%)"),
        ("Premium Dark", "linear-gradient(to right, #434343 0%, black 100%)"),
        ("Solid Stone", "linear-gradient(to right, #243949 0%, #517fa4 100%)"),
        ("Mars Party", "linear-gradient(to top, #5f72bd 0%, #9b23ea 100%)"),
        ("Smart Indigo", "linear-gradient(to top, #b224ef 0%, #7579ff 100%)"),
        ("Night Call", "linear-gradient(-225deg, #AC32E4 0%, #7918F2 48%, #4801FF 100%)"),
        ("Plum Bath", "linear-gradient(to top, #cc208e 0%, #6713d2 100%)"),
        ("Night Party", "linear-gradient(to top, #0250c5 0%, #d43f8d 100%)"),
        ("Magic Ray", "linear-gradient(-225deg, #FF3CAC 0%, #562B7C 52%, #2B86C5 100%)"),
        ("Teen Party", "linear-gradient(-225deg, #FF057C 0%, #8D0B93 50%, #321575 100%)"),
        ("Fabled Sunset", "linear-gradient(-225deg, #231557 0%, #44107A 29%, #FF1361 67%, #FFF800 100%)"),
        ("Sugar Lollipop", "linear-gradient(-225deg, #A445B2 0%, #D41872 52%, #FF0066 100%)"),
        ("Red Salvation", "linear-gradient(to top, #f43b47 0%, #453a94 100%)"),
        ("Le Cocktail", "linear-gradient(45deg, #874da2 0%, #c43a30 100%)"),
        ("Phoenix Start", "linear-gradient(to right, #f83600 0%, #f9d423 100%)"),
        ("True Sunset", "linear-gradient(to right, #fa709a 0%, #fee140 100%)"),
        ("Sunny Morning", "linear-gradient(120deg, #f6d365 0%, #fda085 100%)"),
        ("Malibu Beach", "linear-gradient(to right, #4facfe 0%, #00f2fe 100%)"),
        ("Tempting Azure", "linear-gradient(120deg, #84fab0 0%, #8fd3f4 100%)"),
        ("Winter Neva", "linear-gradient(120deg, #a1c4fd 0%, #c2e9fb 100%)"),
        ("North Miracle", "linear-gradient(to right, #00dbde 0%, #fc00ff 100%)"),
    };
}

/// <summary>Draws a badge into a 32-bit bitmap with real transparency (background alpha, anti-aliased corners).</summary>
internal static class BadgeRenderer
{
    public static Font MakeFont(BadgeStyle st, float px, bool label)
    {
        string fam = I18n.FontExists(st.Font) ? st.Font : "Segoe UI";
        var style = label && st.Bold ? FontStyle.Bold : FontStyle.Regular;
        try { return new Font(fam, px, style, GraphicsUnit.Pixel); }
        catch { return new Font("Segoe UI", px, style, GraphicsUnit.Pixel); }
    }

    /// <summary>Render at scale <paramref name="k"/> (device pixels per design pixel).</summary>
    public static Bitmap Render(BadgeStyle st, string label, string? name, float k)
    {
        using var f1 = MakeFont(st, 20 * k, true);
        using var f2 = MakeFont(st, 15 * k, false);
        using var sf = (StringFormat)StringFormat.GenericTypographic.Clone();
        sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;

        SizeF s1, s2 = SizeF.Empty;
        using (var mb = new Bitmap(1, 1))
        using (var mg = Graphics.FromImage(mb))
        {
            mg.TextRenderingHint = TextRenderingHint.AntiAlias;
            s1 = mg.MeasureString(label, f1, int.MaxValue, sf);
            if (!string.IsNullOrEmpty(name)) s2 = mg.MeasureString(name, f2, int.MaxValue, sf);
        }
        // line boxes from the font metrics so every script gets the same height
        float h1 = f1.GetHeight(), h2 = string.IsNullOrEmpty(name) ? 0 : f2.GetHeight();
        float padX = 14 * k, padY = 7 * k, gap = 9 * k;
        int w = (int)Math.Ceiling(padX * 2 + s1.Width + (s2.Width > 0 ? gap + s2.Width : 0));
        int h = (int)Math.Ceiling(Math.Max(h1, h2) + padY * 2);
        w = Math.Max(w, h);

        var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;

        var rect = new RectangleF(0, 0, w, h);
        float bgAlpha = Math.Clamp(st.BackgroundOpacity, 0, 100) / 100f;
        if (bgAlpha > 0)
        {
            var bg = CssBackground.Parse(st.Background) ?? CssBackground.Solid(Color.SlateGray);
            using var tex = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var tg = Graphics.FromImage(tex)) bg.Paint(tg, rect, bgAlpha, k);
            using var tb = new TextureBrush(tex) { WrapMode = WrapMode.Clamp };
            using var path = Visual.Rounded(new RectangleF(0.5f, 0.5f, w - 1, h - 1), 9 * k);
            g.FillPath(tb, path); // anti-aliased corners (a clip region would be jagged)
        }

        var fg = CssBackground.ColorOr(st.TextColor, Color.White);
        bool shadow = bgAlpha < 0.6f;
        void Text(string s, Font f, float x, float lineH, int a)
        {
            float y = (h - lineH) / 2f + (lineH - f.GetHeight()) / 2f;
            if (shadow)
            {
                using var sh = new SolidBrush(Color.FromArgb(110, Lum(fg) > 0.5 ? Color.Black : Color.White));
                g.DrawString(s, f, sh, x + Math.Max(1, k), y + Math.Max(1, k), sf);
            }
            using var b = new SolidBrush(Color.FromArgb(fg.A * a / 255, fg));
            g.DrawString(s, f, b, x, y, sf);
        }
        float lineH = Math.Max(h1, h2);
        Text(label, f1, padX, lineH, 255);
        if (s2.Width > 0) Text(name!, f2, padX + s1.Width + gap, lineH, 225);
        return bmp;
    }

    // ---------- contrast ----------

    public static double Lum(Color c)
    {
        double ch(int v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        return 0.2126 * ch(c.R) + 0.7152 * ch(c.G) + 0.0722 * ch(c.B);
    }

    public static double Contrast(Color a, Color b)
    {
        double la = Lum(a), lb = Lum(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>Worst-case text contrast over the background (sampled; translucent parts sit on mid grey).</summary>
    public static double WorstContrast(BadgeStyle st)
    {
        var bg = CssBackground.Parse(st.Background) ?? CssBackground.Solid(Color.SlateGray);
        var fg = CssBackground.ColorOr(st.TextColor, Color.White);
        using var bmp = new Bitmap(48, 16, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.FromArgb(128, 128, 128)); bg.Paint(g, new RectangleF(0, 0, 48, 16)); }
        var ratios = new List<double>();
        for (int y = 2; y < 16; y += 3)
            for (int x = 2; x < 48; x += 3)
                ratios.Add(Contrast(fg, bmp.GetPixel(x, y)));
        ratios.Sort();
        return ratios[ratios.Count / 20]; // ignore the most extreme 5 %
    }
}

internal static class BadgeNative
{
    public const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x08000000,
                     WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8;

    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref Native.POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref Native.POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int flags);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(Native.POINT pt, int flags);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr hmon, int type, out uint dpiX, out uint dpiY);

    public static float DpiScaleAt(Point p)
    {
        try
        {
            var mon = MonitorFromPoint(new Native.POINT { X = p.X, Y = p.Y }, 2 /*NEAREST*/);
            if (GetDpiForMonitor(mon, 0, out uint dx, out _) == 0 && dx > 0) return dx / 96f;
        }
        catch { }
        return 1f;
    }

    /// <summary>Put a premultiplied 32-bit bitmap on a layered window at <paramref name="at"/>.</summary>
    public static void Apply(Form f, Bitmap bmp, Point at, byte alpha)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        IntPtr hbmp = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr old = SelectObject(mem, hbmp);
        try
        {
            var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
            var src = new Native.POINT();
            var dst = new Native.POINT { X = at.X, Y = at.Y };
            var blend = new BLENDFUNCTION { Op = 0, Flags = 0, Alpha = alpha, Format = 1 /*AC_SRC_ALPHA*/ };
            UpdateLayeredWindow(f.Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2 /*ULW_ALPHA*/);
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(hbmp);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}

/// <summary>Works out where the badge goes and at what scale.</summary>
internal static class BadgePlacement
{
    /// <summary>A point on the screen the badge will appear on (decides its DPI).</summary>
    public static Point Anchor(AppConfig cfg, out Rectangle workArea)
    {
        switch (cfg.BadgePosition)
        {
            case BadgePosition.Mouse:
                workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
                return Cursor.Position;
            case BadgePosition.Center or BadgePosition.Top or BadgePosition.Bottom:
            {
                IntPtr fg = Native.GetForegroundWindow();
                var scr = fg != IntPtr.Zero ? Screen.FromHandle(fg) : Screen.FromPoint(Cursor.Position);
                workArea = scr.WorkingArea;
                return new Point(workArea.X + workArea.Width / 2, workArea.Y + workArea.Height / 2);
            }
            case BadgePosition.Fixed:
            {
                var scr = FixedScreen(cfg);
                workArea = scr.WorkingArea;
                return new Point(workArea.X + (int)(cfg.BadgeX * workArea.Width), workArea.Y + (int)(cfg.BadgeY * workArea.Height));
            }
            default:
            {
                var p = LayoutSwitcher.CaretPosition() ?? Cursor.Position;
                workArea = Screen.FromPoint(p).WorkingArea;
                return p;
            }
        }
    }

    public static Screen FixedScreen(AppConfig cfg) =>
        Screen.AllScreens.FirstOrDefault(s => s.DeviceName == cfg.BadgeScreen) ?? Screen.PrimaryScreen ?? Screen.AllScreens[0];

    /// <summary>Top-left corner for a badge of <paramref name="size"/>.</summary>
    public static Point Place(AppConfig cfg, Point anchor, Rectangle wa, Size size)
    {
        int w = size.Width, h = size.Height, x, y;
        switch (cfg.BadgePosition)
        {
            case BadgePosition.Center: x = wa.X + (wa.Width - w) / 2; y = wa.Y + (wa.Height - h) / 2; break;
            case BadgePosition.Top: x = wa.X + (wa.Width - w) / 2; y = wa.Y + (int)(wa.Height * 0.08); break;
            case BadgePosition.Bottom: x = wa.X + (wa.Width - w) / 2; y = wa.Bottom - h - (int)(wa.Height * 0.08); break;
            case BadgePosition.Fixed: x = anchor.X - w / 2; y = anchor.Y - h / 2; break;
            case BadgePosition.Mouse:
                x = anchor.X + 16; y = anchor.Y + 22;
                if (y + h > wa.Bottom) y = anchor.Y - h - 8;
                break;
            default: // caret
                x = anchor.X + 4; y = anchor.Y + 6;
                if (y + h > wa.Bottom) y = anchor.Y - h - 30;
                break;
        }
        x = Math.Clamp(x, wa.Left, Math.Max(wa.Left, wa.Right - w));
        y = Math.Clamp(y, wa.Top, Math.Max(wa.Top, wa.Bottom - h));
        return new Point(x, y);
    }
}

/// <summary>The language badge on screen: a click-through layered window that never takes focus, then fades.</summary>
internal sealed class OsdForm : Form
{
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    Bitmap? _bmp;
    Point _at;
    byte _alpha;
    long _shownAt;
    const int HoldMs = 700, FadeMs = 250;

    public OsdForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        _timer.Tick += (_, _) => Animate();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= BadgeNative.WS_EX_LAYERED | BadgeNative.WS_EX_TRANSPARENT | BadgeNative.WS_EX_NOACTIVATE
                        | BadgeNative.WS_EX_TOOLWINDOW | BadgeNative.WS_EX_TOPMOST;
            return cp;
        }
    }

    public void Flash(AppConfig cfg, string hex, string code, string name)
    {
        var anchor = BadgePlacement.Anchor(cfg, out var wa);
        float k = BadgeNative.DpiScaleAt(anchor) * Math.Clamp(cfg.BadgeSize, 50, 300) / 100f;
        var st = cfg.StyleFor(hex, code);
        string label = string.IsNullOrWhiteSpace(st.Text) ? code : st.Text!;
        _bmp?.Dispose();
        _bmp = BadgeRenderer.Render(st, label, cfg.BadgeShowName ? name : null, k);
        _at = BadgePlacement.Place(cfg, anchor, wa, _bmp.Size);
        _alpha = (byte)Math.Round(Math.Clamp(st.Opacity, 10, 100) * 2.55);

        if (!IsHandleCreated) CreateHandle();
        Bounds = new Rectangle(_at, _bmp.Size);
        BadgeNative.Apply(this, _bmp, _at, _alpha);
        _shownAt = Environment.TickCount64;
        if (!Visible) Show();
        _timer.Start();
    }

    void Animate()
    {
        long t = Environment.TickCount64 - _shownAt;
        if (t < HoldMs || _bmp == null) return;
        if (t >= HoldMs + FadeMs) { _timer.Stop(); Hide(); return; }
        byte a = (byte)(_alpha * (1 - (t - HoldMs) / (double)FadeMs));
        BadgeNative.Apply(this, _bmp, _at, a);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _timer.Dispose(); _bmp?.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>Drag the badge to a fixed spot. Enter or double-click saves, Esc cancels, arrow keys nudge.</summary>
internal sealed class BadgePickerForm : Form
{
    readonly Bitmap _bmp;
    readonly int _badgeH, _badgeW;
    public Point BadgeCenter { get; private set; }

    public BadgePickerForm(AppConfig cfg, string hex, string code, string name)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        Text = I18n.T("badge.fixed.set");

        var scr = BadgePlacement.FixedScreen(cfg);
        var wa = scr.WorkingArea;
        var start = cfg.BadgePosition == BadgePosition.Fixed
            ? new Point(wa.X + (int)(cfg.BadgeX * wa.Width), wa.Y + (int)(cfg.BadgeY * wa.Height))
            : new Point(wa.X + wa.Width / 2, wa.Y + (int)(wa.Height * 0.12));
        float k = BadgeNative.DpiScaleAt(start) * Math.Clamp(cfg.BadgeSize, 50, 300) / 100f;
        var st = cfg.StyleFor(hex, code);
        using var badge = BadgeRenderer.Render(st, string.IsNullOrWhiteSpace(st.Text) ? code : st.Text!, cfg.BadgeShowName ? name : null, k);
        _badgeW = badge.Width; _badgeH = badge.Height;

        // the badge with a dashed frame, and the hint underneath
        float u = BadgeNative.DpiScaleAt(start);
        string hint = I18n.T("badge.picker.hint");
        using var hf = new Font("Segoe UI", 13 * u, FontStyle.Regular, GraphicsUnit.Pixel);
        Size hs = TextRenderer.MeasureText(hint, hf);
        int frame = (int)(6 * u), gap = (int)(8 * u);
        int w = Math.Max(_badgeW + frame * 2, hs.Width + (int)(24 * u));
        int h = _badgeH + frame * 2 + gap + hs.Height + (int)(12 * u);
        _bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(_bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            int bx = (w - _badgeW) / 2;
            var fr = new RectangleF(bx - frame + 0.5f, 0.5f, _badgeW + frame * 2 - 1, _badgeH + frame * 2 - 1);
            using (var fill = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) using (var fp = Visual.Rounded(fr, 12 * u)) g.FillPath(fill, fp);
            using (var pen = new Pen(Color.White, Math.Max(1.5f, 2 * u)) { DashStyle = DashStyle.Dash })
            using (var fp = Visual.Rounded(fr, 12 * u)) g.DrawPath(pen, fp);
            g.DrawImage(badge, bx, frame);
            var hr = new RectangleF((w - hs.Width - 24 * u) / 2, _badgeH + frame * 2 + gap, hs.Width + 24 * u, hs.Height + 12 * u);
            using (var hb = new SolidBrush(Color.FromArgb(235, 32, 32, 32))) using (var hp = Visual.Rounded(hr, hr.Height / 2)) g.FillPath(hb, hp);
            using var tb = new SolidBrush(Color.White);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(hint, hf, tb, hr, sf);
        }
        _frameTop = frame;
        Location = new Point(start.X - w / 2, start.Y - frame - _badgeH / 2);
        Size = _bmp.Size;
    }

    readonly int _frameTop;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= BadgeNative.WS_EX_LAYERED | BadgeNative.WS_EX_TOOLWINDOW | BadgeNative.WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        BadgeNative.Apply(this, _bmp, Location, 255);
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_NCHITTEST = 0x84, HTCAPTION = 2, WM_NCLBUTTONDBLCLK = 0xA3;
        if (m.Msg == WM_NCLBUTTONDBLCLK) { Save(); return; }
        base.WndProc(ref m);
        if (m.Msg == WM_NCHITTEST) m.Result = HTCAPTION; // drag anywhere
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int step = e.Shift ? 10 : 1;
        switch (e.KeyCode)
        {
            case Keys.Enter: Save(); break;
            case Keys.Escape: DialogResult = DialogResult.Cancel; break;
            case Keys.Left: Nudge(-step, 0); break;
            case Keys.Right: Nudge(step, 0); break;
            case Keys.Up: Nudge(0, -step); break;
            case Keys.Down: Nudge(0, step); break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = true;
    }

    void Nudge(int dx, int dy)
    {
        Location = new Point(Location.X + dx, Location.Y + dy);
        BadgeNative.Apply(this, _bmp, Location, 255);
    }

    void Save()
    {
        BadgeCenter = new Point(Left + Width / 2, Top + _frameTop + _badgeH / 2);
        DialogResult = DialogResult.OK;
    }

    /// <summary>Store the picked spot as a fraction of its screen's working area.</summary>
    public void ApplyTo(AppConfig cfg)
    {
        var scr = Screen.FromPoint(BadgeCenter);
        var wa = scr.WorkingArea;
        cfg.BadgeScreen = scr.DeviceName;
        cfg.BadgeX = Math.Clamp((BadgeCenter.X - wa.X) / (double)wa.Width, 0, 1);
        cfg.BadgeY = Math.Clamp((BadgeCenter.Y - wa.Y) / (double)wa.Height, 0, 1);
        cfg.BadgePosition = BadgePosition.Fixed;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _bmp.Dispose();
        base.Dispose(disposing);
    }
}
