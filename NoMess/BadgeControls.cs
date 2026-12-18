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

/// <summary>
/// Scrollable, filterable grid of gradient preset chips. It keeps a fixed height and scrolls inside;
/// the wheel passes to the page once the grid reaches its top or bottom.
/// </summary>
internal sealed class GradientGrid : TControl
{
    readonly GradientPreset[] _all;
    readonly CssBackground?[] _parsed;
    readonly Dictionary<int, Bitmap> _chips = new();
    Size _chipSize;
    List<int> _view;
    readonly ToolTip _tip = new();
    int _hover = -1, _sel = -1, _focus = -1, _scroll;
    bool _reveal;
    bool _dragThumb; int _dragStartY, _dragStartScroll;
    GradientSource? _source;
    string _query = "";

    public int Columns { get; set; } = 8;
    public int VisibleRows { get; set; } = 5;
    public event Action<GradientPreset>? Picked;
    /// <summary>The preset under the mouse changed (null when none).</summary>
    public event Action<GradientPreset?>? HoverChanged;
    public int MatchCount => _view.Count;
    internal int ScrollOffset => _scroll;
    /// <summary>Shown in the middle of the grid when nothing matches the filter.</summary>
    public string EmptyText { get; set; } = "";

    public GradientGrid(GradientPreset[] all)
    {
        _all = all;
        _parsed = new CssBackground?[all.Length];
        _view = Enumerable.Range(0, all.Length).ToList();
        AccessibleRole = AccessibleRole.List;
    }

    public GradientPreset? Selected => _sel >= 0 ? _all[_sel] : null;

    public string? SelectedCss
    {
        set
        {
            _sel = Array.FindIndex(_all, p => string.Equals(p.Css, value, StringComparison.OrdinalIgnoreCase));
            _focus = _view.IndexOf(_sel);
            _reveal = true;
            Reveal();
            Invalidate();
        }
    }

    /// <summary>Scroll the chosen preset into view, once the grid has a real size.</summary>
    void Reveal()
    {
        if (!_reveal || Height < CellH || Width <= 0) return;
        _reveal = false;
        if (_focus < 0) return;
        // put it on the second row when possible so the rows around it show too
        int row = _focus / Columns;
        ScrollTo((row - 1) * (CellH + Gap));
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _scroll = Math.Clamp(_scroll, 0, MaxScroll);
        Reveal();
    }

    /// <summary>Show only one source and/or presets whose name or colours contain the query.</summary>
    public void SetFilter(GradientSource? source, string query)
    {
        _source = source;
        _query = (query ?? "").Trim();
        string q = _query.TrimStart('#');
        _view = Enumerable.Range(0, _all.Length).Where(i =>
        {
            var p = _all[i];
            if (_source != null && p.Source != _source) return false;
            if (q.Length == 0) return true;
            return p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || p.Css.Contains(q, StringComparison.OrdinalIgnoreCase);
        }).ToList();
        _scroll = 0;
        _focus = _view.IndexOf(_sel);
        _reveal = true;
        Reveal();
        SetHover(-1);
        Invalidate();
    }

    int Gap => S(6);
    int CellH => S(30);
    int Rows => (_view.Count + Columns - 1) / Columns;
    int ContentH => Math.Max(0, Rows * (CellH + Gap) - Gap);
    int MaxScroll => Math.Max(0, ContentH - Height);
    bool Scrolls => ContentH > Height;
    int BarW => S(8);
    int GridW => Width - (Scrolls ? BarW + S(6) : 0);
    int CellW => Math.Max(S(20), (GridW - (Columns - 1) * Gap) / Columns);

    public int HeightFor(int width) => VisibleRows * (CellH + Gap) - Gap;
    protected override Size Measure() => new(Width, HeightFor(Width));

    Rectangle CellRect(int v)
    {
        int col = v % Columns, row = v / Columns;
        int x = col * (CellW + Gap);
        if (IsRtl) x = Width - x - CellW;
        return new Rectangle(x, row * (CellH + Gap) - _scroll, CellW, CellH);
    }

    Rectangle BarRect => IsRtl ? new Rectangle(0, 0, BarW, Height) : new Rectangle(Width - BarW, 0, BarW, Height);

    Rectangle ThumbRect
    {
        get
        {
            var b = BarRect;
            int th = Math.Max(S(24), (int)((long)Height * Height / Math.Max(1, ContentH)));
            int ty = MaxScroll == 0 ? 0 : (int)((long)(Height - th) * _scroll / MaxScroll);
            return new Rectangle(b.X, ty, b.Width, th);
        }
    }

    int Hit(Point p)
    {
        if (Scrolls && BarRect.Contains(p)) return -1;
        int row = (p.Y + _scroll) / (CellH + Gap);
        int x = IsRtl ? Width - p.X : p.X;
        int col = x / (CellW + Gap);
        if (col >= Columns) return -1;
        int v = row * Columns + col;
        return v >= 0 && v < _view.Count && CellRect(v).Contains(p) ? v : -1;
    }

    void ScrollTo(int y)
    {
        int n = Math.Clamp(y, 0, MaxScroll);
        if (n == _scroll) return;
        _scroll = n;
        Invalidate();
    }

    void ScrollIntoView(int v)
    {
        int top = v / Columns * (CellH + Gap);
        if (top < _scroll) ScrollTo(top);
        else if (top + CellH > _scroll + Height) ScrollTo(top + CellH - Height);
    }

    void SetHover(int v)
    {
        if (v == _hover) return;
        _hover = v;
        Invalidate();
        var p = v >= 0 ? _all[_view[v]] : null;
        _tip.SetToolTip(this, p == null ? null : $"{p.Name} — {p.Source} #{p.Number:000}");
        HoverChanged?.Invoke(p);
    }

    void Pick(int v)
    {
        if (v < 0 || v >= _view.Count) return;
        _sel = _view[v];
        _focus = v;
        ScrollIntoView(v);
        Invalidate();
        Picked?.Invoke(_all[_sel]);
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_MOUSEWHEEL = 0x020A;
        if (m.Msg == WM_MOUSEWHEEL && Scrolls)
        {
            int delta = (short)((long)m.WParam >> 16);
            int step = (CellH + Gap) * Math.Max(1, SystemInformation.MouseWheelScrollLines / 2);
            int target = _scroll - Math.Sign(delta) * step;
            // at the top or bottom, let the page scroll instead
            if ((delta > 0 && _scroll > 0) || (delta < 0 && _scroll < MaxScroll))
            {
                ScrollTo(target);
                SetHover(Hit(PointToClient(Cursor.Position)));
                m.Result = IntPtr.Zero;
                return;
            }
        }
        base.WndProc(ref m);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Scrolls && BarRect.Contains(e.Location) && e.Button == MouseButtons.Left)
        {
            var t = ThumbRect;
            if (t.Contains(e.Location)) { _dragThumb = true; _dragStartY = e.Y; _dragStartScroll = _scroll; }
            else ScrollTo(_scroll + (e.Y < t.Y ? -Height : Height));
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { _dragThumb = false; base.OnMouseUp(e); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragThumb)
        {
            int track = Height - ThumbRect.Height;
            if (track > 0) ScrollTo(_dragStartScroll + (int)((long)(e.Y - _dragStartY) * MaxScroll / track));
        }
        else SetHover(Hit(e.Location));
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { SetHover(-1); base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Pick(Hit(e.Location));
        base.OnMouseClick(e);
    }

    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_view.Count == 0) { base.OnKeyDown(e); return; }
        int f = _focus < 0 ? 0 : _focus;
        int? next = e.KeyCode switch
        {
            Keys.Left => f + (IsRtl ? 1 : -1),
            Keys.Right => f + (IsRtl ? -1 : 1),
            Keys.Up => f - Columns,
            Keys.Down => f + Columns,
            Keys.Home => 0,
            Keys.End => _view.Count - 1,
            Keys.PageUp => f - Columns * VisibleRows,
            Keys.PageDown => f + Columns * VisibleRows,
            _ => null,
        };
        if (next is int n)
        {
            _focus = Math.Clamp(n, 0, _view.Count - 1);
            ScrollIntoView(_focus);
            Invalidate();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter && _focus >= 0) { Pick(_focus); e.Handled = true; return; }
        base.OnKeyUp(e);
    }

    Bitmap Chip(int i, Size size)
    {
        if (size != _chipSize) { foreach (var b in _chips.Values) b.Dispose(); _chips.Clear(); _chipSize = size; }
        if (_chips.TryGetValue(i, out var bmp)) return bmp;
        bmp = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height));
        _parsed[i] ??= CssBackground.Parse(_all[i].Css);
        using (var g = Graphics.FromImage(bmp)) _parsed[i]?.Paint(g, new RectangleF(0, 0, size.Width, size.Height));
        _chips[i] = bmp;
        return bmp;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        if (_view.Count == 0)
        {
            using var border = new Pen(P.ControlBorder) { DashStyle = DashStyle.Dash };
            using var box = Visual.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), S(6));
            g.DrawPath(border, box);
            TextRenderer.DrawText(g, EmptyText, F(10), ClientRectangle, P.TextDim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        int first = Math.Max(0, _scroll / (CellH + Gap) * Columns);
        int last = Math.Min(_view.Count - 1, ((_scroll + Height) / (CellH + Gap) + 1) * Columns - 1);
        var size = new Size(CellW, CellH);
        for (int v = first; v <= last; v++)
        {
            int i = _view[v];
            var r = CellRect(v);
            using var path = Visual.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), S(5));
            using (var tb = new TextureBrush(Chip(i, size)) { WrapMode = WrapMode.Clamp })
            {
                tb.TranslateTransform(r.X, r.Y);
                g.FillPath(tb, path);
            }
            bool focusRing = Focused && v == _focus;
            if (i == _sel || v == _hover || focusRing)
            {
                using var pen = new Pen(i == _sel ? P.Accent : P.Text, Math.Max(2, S(2))) { DashStyle = focusRing && i != _sel && v != _hover ? DashStyle.Dot : DashStyle.Solid };
                g.DrawPath(pen, path);
            }
        }
        if (Scrolls)
        {
            var t = ThumbRect;
            using var track = new SolidBrush(Color.FromArgb(40, P.Text));
            using var thumb = new SolidBrush(Color.FromArgb(_dragThumb || BarRect.Contains(PointToClient(Cursor.Position)) ? 170 : 110, P.Text));
            using var tp = Visual.Rounded(new RectangleF(BarRect.X + S(2), 0, BarW - S(4), Height), (BarW - S(4)) / 2f);
            g.FillPath(track, tp);
            using var thp = Visual.Rounded(new RectangleF(t.X + S(1), t.Y, t.Width - S(2), t.Height), (t.Width - S(2)) / 2f);
            g.FillPath(thumb, thp);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { foreach (var b in _chips.Values) b.Dispose(); _chips.Clear(); _tip.Dispose(); }
        base.Dispose(disposing);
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
