using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NoMess;

/// <summary>
/// Colours for one theme. Text pairs are chosen for WCAG AA or better:
/// Text/Card ≥ 13:1, TextDim/Card ≥ 6.5:1, AccentText/Accent ≥ 5.3:1, Warn/Card ≥ 7:1.
/// </summary>
internal sealed record Palette(
    bool Dark, Color Bg, Color Card, Color Hover, Color Border, Color Text, Color TextDim,
    Color Accent, Color AccentHover, Color AccentText, Color ControlBg, Color ControlBorder,
    Color KeyFace, Color KeyEdge, Color Warn, Color Danger);

internal static class Theme
{
    public static readonly Palette Light = new(
        Dark: false,
        Bg: Hex(0xF3F3F3), Card: Hex(0xFFFFFF), Hover: Hex(0xF0F0F0), Border: Hex(0xE1E1E1),
        Text: Hex(0x1B1B1B), TextDim: Hex(0x5C5C5C),
        Accent: Hex(0x0F6CBD), AccentHover: Hex(0x115EA3), AccentText: Hex(0xFFFFFF),
        ControlBg: Hex(0xFBFBFB), ControlBorder: Hex(0xC4C4C4),
        KeyFace: Hex(0xF5F5F5), KeyEdge: Hex(0xBDBDBD), Warn: Hex(0x8A4B00), Danger: Hex(0xB3261E));

    public static readonly Palette Dark = new(
        Dark: true,
        Bg: Hex(0x1F1F1F), Card: Hex(0x2B2B2B), Hover: Hex(0x353535), Border: Hex(0x3B3B3B),
        Text: Hex(0xF3F3F3), TextDim: Hex(0xC8C8C8),
        Accent: Hex(0x60CDFF), AccentHover: Hex(0x8AD9FF), AccentText: Hex(0x000000),
        ControlBg: Hex(0x333333), ControlBorder: Hex(0x5A5A5A),
        KeyFace: Hex(0x3C3C3C), KeyEdge: Hex(0x5E5E5E), Warn: Hex(0xFFC46B), Danger: Hex(0xFF99A4));

    public static Palette P { get; private set; } = Light;
    public static ThemeMode Mode { get; private set; } = ThemeMode.System;
    /// <summary>User interface size multiplier (1.0 = 100 %).</summary>
    public static float UserScale { get; set; } = 1f;

    static Color Hex(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

    public static void Apply(ThemeMode mode)
    {
        Mode = mode;
        bool dark = mode == ThemeMode.Dark || (mode == ThemeMode.System && SystemPrefersDark());
        P = dark ? Dark : Light;
    }

    public static bool SystemPrefersDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    // ---------- scaling ----------

    /// <summary>Pixels for a design size (in 96-dpi px) on a control's monitor, including the user's size setting.</summary>
    public static int S(Control c, float px) => (int)Math.Round(px * K(c));
    public static float K(Control c) => UserScale * c.DeviceDpi / 96f;

    static readonly Dictionary<(string, float, FontStyle), Font> Fonts = new();

    /// <summary>A UI font sized in points at 100 %, scaled for the control's DPI and the user's size setting.</summary>
    public static Font Font(Control c, float pt, FontStyle style = FontStyle.Regular, string? family = null)
    {
        family ??= I18n.FontFamily;
        float px = (float)Math.Round(pt * 96f / 72f * K(c), 1);
        var key = (family, px, style);
        if (!Fonts.TryGetValue(key, out var f))
            Fonts[key] = f = new Font(family, px, style, GraphicsUnit.Pixel);
        return f;
    }

    static string? _iconFamily;
    /// <summary>Segoe Fluent Icons (Windows 11) or Segoe MDL2 Assets (Windows 10).</summary>
    public static string IconFamily => _iconFamily ??=
        I18n.FontExists("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";

    public const string GlyphAdd = "\uE710", GlyphEdit = "\uE70F", GlyphDelete = "\uE74D",
                        GlyphChevron = "\uE70D", GlyphMinus = "\uE738", GlyphFolder = "\uE838",
                        GlyphOpen = "\uE8A7", GlyphKeyboard = "\uE765", GlyphWarn = "\uE7BA",
                        GlyphPlay = "\uE768", GlyphMove = "\uE7C2";

    // ---------- window chrome ----------

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    /// <summary>Dark/light title bar and a caption colour that blends with the window.</summary>
    public static void StyleWindow(Form f)
    {
        if (!f.IsHandleCreated) return;
        int dark = P.Dark ? 1 : 0;
        DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);            // DWMWA_USE_IMMERSIVE_DARK_MODE
        int caption = ColorRef(P.Bg);
        DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);         // DWMWA_CAPTION_COLOR (Win11)
        int text = ColorRef(P.Text);
        DwmSetWindowAttribute(f.Handle, 36, ref text, 4);            // DWMWA_TEXT_COLOR (Win11)
        int corner = 2;
        DwmSetWindowAttribute(f.Handle, 33, ref corner, 4);          // rounded corners (Win11)
    }

    /// <summary>Dark scroll bars for scrollable panels.</summary>
    public static void StyleScrollbars(Control c)
    {
        if (c.IsHandleCreated) SetWindowTheme(c.Handle, P.Dark ? "DarkMode_Explorer" : "Explorer", null);
    }

    // ---------- menus ----------

    public static void StyleMenu(ToolStripDropDown menu, Control scaleSource)
    {
        menu.Renderer = new MenuRenderer();
        menu.Font = Font(scaleSource, 10f);
        menu.BackColor = P.Card;
        menu.ForeColor = P.Text;
        menu.RightToLeft = I18n.Rtl ? RightToLeft.Yes : RightToLeft.No;
        menu.Padding = new Padding(S(scaleSource, 4));
        foreach (ToolStripItem i in menu.Items)
        {
            i.ForeColor = P.Text;
            i.Padding = new Padding(S(scaleSource, 4), S(scaleSource, 5), S(scaleSource, 4), S(scaleSource, 5));
        }
    }

    sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? P.Text : P.TextDim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var r = new Rectangle(2, 0, e.Item.Width - 4, e.Item.Height);
            using var b = new SolidBrush(P.Hover);
            using var path = Visual.Rounded(r, 4);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillPath(b, path);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            TextRenderer.DrawText(e.Graphics, "\uE73E", new Font(IconFamily, r.Height * 0.7f, GraphicsUnit.Pixel),
                r, P.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = P.Text;
            base.OnRenderArrow(e);
        }
    }

    sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => P.Card;
        public override Color ImageMarginGradientBegin => P.Card;
        public override Color ImageMarginGradientMiddle => P.Card;
        public override Color ImageMarginGradientEnd => P.Card;
        public override Color MenuBorder => P.Border;
        public override Color MenuItemBorder => P.Hover;
        public override Color MenuItemSelected => P.Hover;
        public override Color SeparatorDark => P.Border;
        public override Color SeparatorLight => P.Border;
        public override Color CheckBackground => P.Card;
        public override Color CheckSelectedBackground => P.Hover;
        public override Color CheckPressedBackground => P.Hover;
    }
}
