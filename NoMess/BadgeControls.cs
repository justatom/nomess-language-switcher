using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NoMess;

/// <summary>Themed single-line text box with a rounded border and an optional placeholder.</summary>
internal sealed class TextField : Control
{
    public readonly TextBox Box = new() { BorderStyle = BorderStyle.None };
    string? _placeholder;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

    public TextField()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Box.HandleCreated += (_, _) => ApplyPlaceholder();
        Cursor = Cursors.IBeam;
        Click += (_, _) => Box.Focus();
    }

    /// <summary>Keep left-to-right in RTL languages (CSS, hex, font names).</summary>
    public bool Ltr { get; set; }

    public string Placeholder { get => _placeholder ?? ""; set { _placeholder = value; ApplyPlaceholder(); } }
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => Box.Text; set => Box.Text = value ?? ""; }

    void ApplyPlaceholder()
    {
        if (Box.IsHandleCreated && _placeholder != null) SendMessage(Box.Handle, 0x1501 /*EM_SETCUEBANNER*/, (IntPtr)1, _placeholder);
    }

    public override Size GetPreferredSize(Size proposedSize) => new(Theme.S(this, 200), Theme.S(this, 36));

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Box.Font = Theme.Font(this, 10);
        Box.BackColor = Theme.P.ControlBg;
        Box.ForeColor = Theme.P.Text;
        Box.RightToLeft = Ltr ? RightToLeft.No : RightToLeft;
        int pad = Theme.S(this, 10);
        Box.SetBounds(pad, (Height - Box.PreferredHeight) / 2, Width - pad * 2, Box.PreferredHeight);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.P.Card);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = Visual.Rounded(r, Theme.S(this, 6));
        using (var b = new SolidBrush(Theme.P.ControlBg)) g.FillPath(b, path);
        bool focus = Box.Focused;
        using var pen = new Pen(focus ? Theme.P.Accent : Theme.P.ControlBorder, focus ? Math.Max(1, Theme.S(this, 2)) : 1);
        g.DrawPath(pen, path);
    }
}

/// <summary>Font family picker: type to search (auto-complete), or open the themed list.</summary>
internal sealed class FontPicker : Control
{
    static string[]? _families;
    public static string[] Families => _families ??= new InstalledFontCollection().Families
        .Select(f => f.Name).Where(n => !n.StartsWith('@')).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray();

    public readonly TextField Field = new() { Ltr = true };
    readonly FlatButton _drop = new("", ButtonKind.Subtle, Theme.GlyphChevron);
    public event EventHandler? FontPicked;

    public FontPicker()
    {
        Controls.Add(Field);
        Controls.Add(_drop);
        _drop.BringToFront();
        var src = new AutoCompleteStringCollection();
        src.AddRange(Families);
        Field.Box.AutoCompleteCustomSource = src;
        Field.Box.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        Field.Box.AutoCompleteSource = AutoCompleteSource.CustomSource;
        Field.Box.TextChanged += (_, _) => { if (I18n.FontExists(Field.Text)) FontPicked?.Invoke(this, EventArgs.Empty); };
        _drop.Click += (_, _) => ShowList();
        _drop.AccessibleName = "Fonts";
    }

    public string FontName { get => Field.Text; set { Field.Text = value; Field.Box.SelectionLength = 0; } }

    public override Size GetPreferredSize(Size proposedSize) => new(Theme.S(this, 220), Theme.S(this, 36));

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int b = Height - Theme.S(this, 4);
        Field.SetBounds(0, 0, Width, Height);
        bool rtl = RightToLeft == RightToLeft.Yes;
        _drop.SetBounds(rtl ? Theme.S(this, 2) : Width - b - Theme.S(this, 2), Theme.S(this, 2), b, b);
        Field.Box.Width = Width - b - Theme.S(this, 16);
        if (rtl) Field.Box.Left = b + Theme.S(this, 6);
    }

    void ShowList()
    {
        int s(float px) => Theme.S(this, px);
        var list = new ListBox
        {
            BorderStyle = BorderStyle.None, IntegralHeight = false, BackColor = Theme.P.Card, ForeColor = Theme.P.Text,
            Font = Theme.Font(this, 10), Size = new Size(Width, s(320)), DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = s(28),
        };
        list.Items.AddRange(Families.Cast<object>().ToArray());
        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sel ? Theme.P.Accent : Theme.P.Card)) e.Graphics.FillRectangle(b, e.Bounds);
            TextRenderer.DrawText(e.Graphics, (string)list.Items[e.Index], list.Font, Rectangle.Inflate(e.Bounds, -s(8), 0),
                sel ? Theme.P.AccentText : Theme.P.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        };
        int cur = Array.FindIndex(Families, f => f.Equals(Field.Text, StringComparison.OrdinalIgnoreCase));
        var drop = new ToolStripDropDown { Padding = new Padding(1), BackColor = Theme.P.Border };
        void Choose()
        {
            if (list.SelectedItem is string f) { Field.Text = f; Field.Box.SelectionLength = 0; }
            drop.Close();
        }
        list.MouseClick += (_, _) => Choose();
        list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { Choose(); e.SuppressKeyPress = true; } };
        var host = new ToolStripControlHost(list) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = list.Size };
        drop.Items.Add(host);
        drop.Closed += (_, _) => BeginInvoke(drop.Dispose);
        drop.Show(this, new Point(0, Height + s(2)));
        if (list.IsHandleCreated && Theme.P.Dark) Theme.StyleScrollbars(list);
        if (cur >= 0) { list.SelectedIndex = cur; list.TopIndex = Math.Max(0, cur - 5); }
        list.Focus();
    }
}

/// <summary>Colour swatch button; click opens a themed palette popup.</summary>
internal sealed class ColorButton : TControl
{
    Color _color = Color.White;
    public event EventHandler? ColorChanged;

    public ColorButton() { AccessibleRole = AccessibleRole.PushButton; }

    public Color Value
    {
        get => _color;
        set { if (_color.ToArgb() == value.ToArgb()) return; _color = value; AccessibleDescription = CssBackground.Hex(value); Invalidate(); ColorChanged?.Invoke(this, EventArgs.Empty); }
    }

    protected override Size Measure() => new(Measure("#DDDDDD", F(10)).Width + S(56), S(36));

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        ColorPopup.Show(this, _color, c => Value = c);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Visual.Rounded(r, S(6)))
        {
            using var b = new SolidBrush(Hover ? P.Hover : P.ControlBg);
            g.FillPath(b, path);
            using var pen = new Pen(P.ControlBorder);
            g.DrawPath(pen, path);
        }
        int sw = S(22);
        var swR = new Rectangle(IsRtl ? Width - S(8) - sw : S(8), (Height - sw) / 2, sw, sw);
        using (var sp = Visual.Rounded(swR, S(4)))
        {
            using var sb = new SolidBrush(_color);
            g.FillPath(sb, sp);
            using var pen = new Pen(P.ControlBorder);
            g.DrawPath(pen, sp);
        }
        var tr = IsRtl ? new Rectangle(S(8), 0, Width - sw - S(24), Height) : new Rectangle(swR.Right + S(8), 0, Width - sw - S(24), Height);
        TextRenderer.DrawText(g, CssBackground.Hex(_color), F(10), tr, P.Text,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        FocusRing(g, r, S(6));
    }
}

/// <summary>Palette popup: swatches, a hex box and the Windows colour dialog for anything else.</summary>
internal static class ColorPopup
{
    static Color[]? _palette;
    static Color[] Palette => _palette ??= Build();

    static Color[] Build()
    {
        var list = new List<Color>();
        foreach (var hex in new[] { "#FFFFFF", "#F3F3F3", "#D9D9D9", "#BFBFBF", "#A6A6A6", "#808080", "#595959", "#404040", "#262626", "#000000" })
            list.Add(CssBackground.ColorOr(hex, Color.White));
        float[] hues = { 0, 25, 45, 60, 130, 170, 195, 215, 265, 320 };
        foreach (float l in new[] { 0.85f, 0.66f, 0.47f, 0.32f, 0.2f })
            foreach (float h in hues) list.Add(CssBackground.Hsl(h, 0.78f, l));
        return list.ToArray();
    }

    public static void Show(Control owner, Color current, Action<Color> pick)
    {
        int s(float px) => Theme.S(owner, px);
        int cell = s(26), gap = s(4), cols = 10;
        int gridW = cols * cell + (cols - 1) * gap;
        int rows = Palette.Length / cols;

        var panel = new Panel { BackColor = Theme.P.Card, Padding = new Padding(s(10)) };
        var drop = new ToolStripDropDown { Padding = Padding.Empty, BackColor = Theme.P.Card };

        var grid = new SwatchGrid(Palette, cols, cell, gap, current) { Location = new Point(s(10), s(10)), Size = new Size(gridW, rows * cell + (rows - 1) * gap) };
        grid.Picked += c => { pick(c); drop.Close(); };
        panel.Controls.Add(grid);

        int y = grid.Bottom + s(10);
        var hex = new TextField { Ltr = true, Text = CssBackground.Hex(current), Location = new Point(s(10), y), Size = new Size(s(130), s(34)) };
        hex.Box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            if (CssBackground.TryColor(hex.Text.StartsWith('#') || hex.Text.Contains('(') ? hex.Text : "#" + hex.Text, out var c))
            { pick(Color.FromArgb(255, c)); drop.Close(); }
            e.SuppressKeyPress = true;
        };
        panel.Controls.Add(hex);

        var more = new FlatButton(I18n.T("color.more"), ButtonKind.Subtle);
        more.Size = more.GetPreferredSize(Size.Empty);
        more.Location = new Point(s(10) + gridW - more.Width, y + (s(34) - more.Height) / 2);
        more.Click += (_, _) =>
        {
            drop.Close();
            using var dlg = new ColorDialog { Color = current, FullOpen = true, AnyColor = true };
            if (dlg.ShowDialog(owner.FindForm()) == DialogResult.OK) pick(dlg.Color);
        };
        panel.Controls.Add(more);
        panel.Size = new Size(gridW + s(20), y + s(34) + s(10));

        var host = new ToolStripControlHost(panel) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = panel.Size };
        drop.Items.Add(host);
        drop.Closed += (_, _) => owner.BeginInvoke(drop.Dispose);
        drop.Show(owner, new Point(0, owner.Height + s(2)));
        hex.Box.SelectAll();
    }

    sealed class SwatchGrid : Control
    {
        readonly Color[] _colors;
        readonly int _cols, _cell, _gap;
        readonly Color _current;
        int _hover = -1;
        public event Action<Color>? Picked;

        public SwatchGrid(Color[] colors, int cols, int cell, int gap, Color current)
        {
            _colors = colors; _cols = cols; _cell = cell; _gap = gap; _current = current;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
        }

        Rectangle CellRect(int i) => new((i % _cols) * (_cell + _gap), (i / _cols) * (_cell + _gap), _cell, _cell);
        int Hit(Point p) { for (int i = 0; i < _colors.Length; i++) if (CellRect(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != _hover) { _hover = h; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { int h = Hit(e.Location); if (h >= 0) Picked?.Invoke(_colors[h]); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.P.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < _colors.Length; i++)
            {
                var r = CellRect(i);
                using var path = Visual.Rounded(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), Theme.S(this, 4));
                using (var b = new SolidBrush(_colors[i])) g.FillPath(b, path);
                bool sel = _colors[i].ToArgb() == _current.ToArgb();
                using var pen = new Pen(i == _hover || sel ? Theme.P.Text : Theme.P.ControlBorder, i == _hover || sel ? Math.Max(2, Theme.S(this, 2)) : 1);
                g.DrawPath(pen, path);
            }
        }
    }
}

/// <summary>Grid of gradient preset chips.</summary>
internal sealed class GradientGrid : TControl
{
    readonly (string Name, string Css)[] _items;
    readonly CssBackground?[] _parsed;
    readonly ToolTip _tip = new();
    int _hover = -1, _sel = -1;
    public int Columns { get; set; } = 8;
    public event Action<string>? Picked;

    public GradientGrid((string, string)[] items)
    {
        _items = items;
        _parsed = items.Select(i => CssBackground.Parse(i.Item2)).ToArray();
        AccessibleRole = AccessibleRole.List;
    }

    public string? SelectedCss { set => _sel = Array.FindIndex(_items, i => string.Equals(i.Css, value, StringComparison.OrdinalIgnoreCase)); }

    int CellW => (Width - (Columns - 1) * S(6)) / Columns;
    int CellH => S(30);
    Rectangle CellRect(int i)
    {
        int col = i % Columns, row = i / Columns;
        if (IsRtl) col = Columns - 1 - col;
        return new Rectangle(col * (CellW + S(6)), row * (CellH + S(6)), CellW, CellH);
    }

    public int HeightFor(int width)
    {
        int rows = (_items.Length + Columns - 1) / Columns;
        return rows * S(30) + (rows - 1) * S(6);
    }

    protected override Size Measure() => new(Width, HeightFor(Width));
    int Hit(Point p) { for (int i = 0; i < _items.Length; i++) if (CellRect(i).Contains(p)) return i; return -1; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Hit(e.Location);
        if (h != _hover) { _hover = h; Invalidate(); _tip.SetToolTip(this, h >= 0 ? _items[h].Name : null); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int h = Hit(e.Location);
        if (h >= 0) { _sel = h; Invalidate(); Picked?.Invoke(_items[h].Css); }
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        for (int i = 0; i < _items.Length; i++)
        {
            var r = CellRect(i);
            using var path = Visual.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), S(5));
            using (var tex = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height)))
            {
                using (var tg = Graphics.FromImage(tex)) _parsed[i]?.Paint(tg, new RectangleF(0, 0, r.Width, r.Height));
                using var tb = new TextureBrush(tex) { WrapMode = WrapMode.Clamp };
                tb.TranslateTransform(r.X, r.Y);
                g.FillPath(tb, path);
            }
            if (i == _sel || i == _hover)
            {
                using var pen = new Pen(P.Text, Math.Max(2, S(2)));
                g.DrawPath(pen, path);
            }
        }
    }
}

/// <summary>Shows a rendered badge, optionally over a half light / half dark backdrop.</summary>
internal sealed class BadgePreview : Control
{
    Bitmap? _bmp;
    public bool Backdrop { get; set; }

    public BadgePreview()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    public int Alpha { get; set; } = 255;

    public void SetBadge(Bitmap? bmp, int alpha)
    {
        _bmp?.Dispose();
        _bmp = bmp;
        Alpha = alpha;
        Invalidate();
    }

    public Size BadgeSize => _bmp?.Size ?? Size.Empty;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Backdrop)
        {
            g.Clear(Theme.P.Card);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = Visual.Rounded(r, Theme.S(this, 8));
            using var light = new SolidBrush(Color.FromArgb(0xF3, 0xF3, 0xF3));
            using var dark = new SolidBrush(Color.FromArgb(0x1F, 0x1F, 0x1F));
            g.SetClip(path);
            g.FillRectangle(light, 0, 0, Width / 2, Height);
            g.FillRectangle(dark, Width / 2, 0, Width - Width / 2, Height);
            g.ResetClip();
            using var pen = new Pen(Theme.P.Border);
            g.DrawPath(pen, path);
        }
        else g.Clear(Parent?.BackColor ?? Theme.P.Card);
        if (_bmp == null) return;
        int x = Backdrop ? (Width - _bmp.Width) / 2 : (RightToLeft == RightToLeft.Yes ? Width - _bmp.Width : 0);
        int y = (Height - _bmp.Height) / 2;
        using var ia = new System.Drawing.Imaging.ImageAttributes();
        ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = Alpha / 255f });
        g.DrawImage(_bmp, new Rectangle(x, y, _bmp.Width, _bmp.Height), 0, 0, _bmp.Width, _bmp.Height, GraphicsUnit.Pixel, ia);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _bmp?.Dispose();
        base.Dispose(disposing);
    }
}
