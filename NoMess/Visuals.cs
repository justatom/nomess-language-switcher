using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace NoMess;

internal static class Visual
{
    static readonly Color[] LangColors =
    {
        Color.FromArgb(0x0F, 0x6C, 0xBD), // blue
        Color.FromArgb(0x4A, 0x52, 0x5E), // slate
        Color.FromArgb(0x0E, 0x7A, 0x52), // green
        Color.FromArgb(0xB5, 0x4A, 0x0B), // orange
        Color.FromArgb(0x7B, 0x3F, 0xB0), // purple
        Color.FromArgb(0xB3, 0x26, 0x3A), // red
    };

    /// <summary>Badge colour for a keyboard language. All pass 4.5:1 with white text.</summary>
    public static Color LangColor(string code) => code switch
    {
        "EN" => LangColors[1],
        "TH" => LangColors[0],
        _ => LangColors[(Math.Abs(StableHash(code)) % (LangColors.Length - 2)) + 2]
    };

    static int StableHash(string s) { int h = 17; foreach (char c in s) h = h * 31 + c; return h; }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static GraphicsPath Rounded(Rectangle r, float radius) => Rounded((RectangleF)r, radius);

    // ---------- app icon ----------

    public static void DrawAppIcon(Graphics g, int size)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);
        var r = new RectangleF(size * 0.04f, size * 0.04f, size * 0.92f, size * 0.92f);
        using (var path = Rounded(r, size * 0.22f))
        using (var b = new LinearGradientBrush(r, Color.FromArgb(0x2E, 0x8F, 0xEA), Color.FromArgb(0x0B, 0x4F, 0x9C), 90f))
            g.FillPath(b, path);

        // "A" (left, big) and "文" (right-bottom, in a white chip) = any script
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using (var fa = new Font("Segoe UI", size * 0.50f, FontStyle.Bold, GraphicsUnit.Pixel))
            g.DrawString("A", fa, Brushes.White, new RectangleF(size * 0.04f, size * 0.02f, size * 0.56f, size * 0.62f), sf);

        var chip = new RectangleF(size * 0.47f, size * 0.46f, size * 0.42f, size * 0.42f);
        using (var cp = Rounded(chip, size * 0.10f))
            g.FillPath(Brushes.White, cp);
        string cjk = I18n.FontExists("Microsoft YaHei UI") ? "Microsoft YaHei UI" : "Segoe UI";
        using (var fz = new Font(cjk, size * 0.27f, FontStyle.Bold, GraphicsUnit.Pixel))
        using (var blue = new SolidBrush(Color.FromArgb(0x0B, 0x4F, 0x9C)))
            g.DrawString("文", fz, blue, new RectangleF(chip.X, chip.Y + size * 0.01f, chip.Width, chip.Height), sf);
    }

    /// <summary>Write a multi-size PNG-compressed .ico (dev tool: --make-icon path).</summary>
    public static void WriteIco(string path)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var pngs = sizes.Select(s =>
        {
            using var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) DrawAppIcon(g, s);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }).ToList();

        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0);
            w.Write((short)1); w.Write((short)32);
            w.Write(pngs[i].Length); w.Write(offset);
            offset += pngs[i].Length;
        }
        foreach (var p in pngs) w.Write(p);
    }

    static Icon? _appIcon;
    public static Icon AppIcon => _appIcon ??= LoadAppIcon();

    static Icon LoadAppIcon()
    {
        using var s = typeof(Visual).Assembly.GetManifestResourceStream("app.ico");
        if (s != null) return new Icon(s);
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp)) DrawAppIcon(g, 32);
        IntPtr h = bmp.GetHicon();
        var ic = (Icon)Icon.FromHandle(h).Clone();
        Native.DestroyIcon(h);
        return ic;
    }
}

internal static class TrayIconFactory
{
    static readonly Dictionary<string, Icon> Cache = new();

    public static Icon Get(string code, bool paused)
    {
        string key = code + (paused ? "-p" : "");
        if (Cache.TryGetValue(key, out var ic)) return ic;

        int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var bg = paused ? Color.FromArgb(0x76, 0x76, 0x76) : Visual.LangColor(code);
            using (var path = Visual.Rounded(new RectangleF(0, 0, size - 1, size - 1), size * 0.22f))
            using (var b = new SolidBrush(bg))
                g.FillPath(b, path);

            string text = code.Length > 2 ? code[..2] : code;
            using var font = new Font("Segoe UI", size * 0.46f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(text, font, Brushes.White, new RectangleF(0, 0.5f, size, size), sf);
        }
        IntPtr h = bmp.GetHicon();
        ic = (Icon)Icon.FromHandle(h).Clone();
        Native.DestroyIcon(h);
        Cache[key] = ic;
        return ic;
    }
}

/// <summary>Small badge that flashes near the caret when the language changes. Never takes focus.</summary>
internal sealed class OsdForm : Form
{
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    string _code = "", _name = "";
    long _shownAt;
    const int HoldMs = 650, FadeMs = 250;

    public OsdForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        Opacity = 0.96;
        _timer.Tick += (_, _) => Animate();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 /*NOACTIVATE*/ | 0x00000080 /*TOOLWINDOW*/
                        | 0x00000020 /*TRANSPARENT*/ | 0x00000008 /*TOPMOST*/;
            return cp;
        }
    }

    float K => Theme.UserScale * DeviceDpi / 96f;
    Font CodeFont => Theme.Font(this, 14f, FontStyle.Bold, "Segoe UI");
    Font NameFont => Theme.Font(this, 11f, FontStyle.Regular, "Segoe UI");

    public void Flash(string code, string name, Point anchor)
    {
        _code = code;
        _name = name;

        var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
        var s1 = TextRenderer.MeasureText(code, CodeFont, Size.Empty, flags);
        var s2 = string.IsNullOrEmpty(name) ? Size.Empty : TextRenderer.MeasureText(name, NameFont, Size.Empty, flags);
        int pad = (int)(12 * K), gap = (int)(8 * K);
        int w = pad * 2 + s1.Width + (s2.Width > 0 ? gap + s2.Width : 0);
        int h = Math.Max(s1.Height, s2.Height) + (int)(12 * K);

        var wa = Screen.FromPoint(anchor).WorkingArea;
        int x = Math.Clamp(anchor.X + 4, wa.Left, Math.Max(wa.Left, wa.Right - w));
        int y = anchor.Y + 6;
        if (y + h > wa.Bottom) y = anchor.Y - h - 30;
        Bounds = new Rectangle(x, y, w, h);
        BackColor = Visual.LangColor(code);
        using (var path = Visual.Rounded(new RectangleF(0, 0, w, h), 8 * K))
        {
            Region?.Dispose();
            Region = new Region(path);
        }

        Opacity = 0.96;
        _shownAt = Environment.TickCount64;
        if (!Visible) Show();
        Invalidate();
        _timer.Start();
    }

    void Animate()
    {
        long t = Environment.TickCount64 - _shownAt;
        if (t < HoldMs) return;
        if (t >= HoldMs + FadeMs) { _timer.Stop(); Hide(); return; }
        Opacity = 0.96 * (1 - (t - HoldMs) / (double)FadeMs);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        int pad = (int)(12 * K), gap = (int)(8 * K);
        var s1 = TextRenderer.MeasureText(_code, CodeFont, Size.Empty, flags);
        TextRenderer.DrawText(e.Graphics, _code, CodeFont, new Rectangle(pad, 0, s1.Width + 2, Height), Color.White, BackColor, flags);
        if (!string.IsNullOrEmpty(_name))
            TextRenderer.DrawText(e.Graphics, _name, NameFont,
                new Rectangle(pad + s1.Width + gap, 0, Width - pad - s1.Width - gap, Height), Color.White, BackColor, flags);
    }
}
