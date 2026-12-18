using System.Drawing.Drawing2D;

namespace NoMess;

/// <summary>Base for the owner-drawn controls: theme colours, scaling, hover, focus ring, keyboard click.</summary>
internal abstract class TControl : Control
{
    protected bool Hover, Pressed;

    protected TControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
               | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        TabStop = true;
        AutoSize = true;
    }

    protected static Palette P => Theme.P;
    protected int S(float px) => Theme.S(this, px);
    protected Font F(float pt, FontStyle s = FontStyle.Regular) => Theme.Font(this, pt, s);
    protected Font Icons(float pt) => Theme.Font(this, pt, FontStyle.Regular, Theme.IconFamily);
    protected bool IsRtl => RightToLeft == RightToLeft.Yes;

    protected abstract Size Measure();
    public override Size GetPreferredSize(Size proposedSize) => Measure();
    public void FitSize() => Size = Measure();

    protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover = Pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Pressed = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Parent?.PerformLayout(); Invalidate(); }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyUp(e);
    }

    protected Graphics Prep(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        return e.Graphics;
    }

    protected void FocusRing(Graphics g, Rectangle r, float radius)
    {
        if (!Focused || !ShowFocusCues) return;
        using var pen = new Pen(P.Text, Math.Max(1, S(2)));
        using var path = Visual.Rounded(Rectangle.Inflate(r, -1, -1), radius);
        g.DrawPath(pen, path);
    }

    protected void DrawLabel(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags extra = 0)
    {
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | extra;
        if (IsRtl) flags |= TextFormatFlags.RightToLeft;
        TextRenderer.DrawText(g, s, f, r, c, flags);
    }

    protected static Size Measure(string s, Font f) =>
        TextRenderer.MeasureText(s, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
}

internal enum ButtonKind { Normal, Primary, Subtle }

internal sealed class FlatButton : TControl
{
    public ButtonKind Kind { get; set; }
    public string? Glyph { get; set; }

    public FlatButton(string text, ButtonKind kind = ButtonKind.Normal, string? glyph = null)
    {
        Text = text;
        Kind = kind;
        Glyph = glyph;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = text;
    }

    protected override Size Measure()
    {
        int h = S(32);
        if (string.IsNullOrEmpty(Text)) return new Size(h, h);
        int w = Measure(Text, F(10)).Width + S(Kind == ButtonKind.Subtle ? 20 : 28);
        if (Glyph != null) w += Measure(Glyph, Icons(9.5f)).Width + S(8);
        return new Size(Math.Max(w, S(Kind == ButtonKind.Primary ? 96 : 64)), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        float rad = S(5);
        Color fill = Kind switch
        {
            ButtonKind.Primary => Hover ? P.AccentHover : P.Accent,
            ButtonKind.Subtle => Hover ? P.Hover : Color.Transparent,
            _ => Hover ? P.Hover : P.ControlBg
        };
        using (var path = Visual.Rounded(r, rad))
        {
            if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            if (Kind == ButtonKind.Normal) using (var pen = new Pen(P.ControlBorder)) g.DrawPath(pen, path);
        }
        Color fg = Kind == ButtonKind.Primary ? P.AccentText : P.Text;
        if (!Enabled) fg = P.TextDim;
        int offset = Pressed ? 1 : 0;

        if (string.IsNullOrEmpty(Text))
        {
            if (Glyph != null) DrawLabel(g, Glyph, Icons(10.5f), new Rectangle(0, offset, Width, Height), fg, TextFormatFlags.HorizontalCenter);
        }
        else
        {
            var ts = Measure(Text, F(10));
            int gw = Glyph != null ? Measure(Glyph, Icons(9.5f)).Width + S(8) : 0;
            int x = (Width - ts.Width - gw) / 2;
            if (Glyph != null)
            {
                int gx = IsRtl ? x + ts.Width + S(8) : x;
                DrawLabel(g, Glyph, Icons(9.5f), new Rectangle(gx, offset, gw, Height), fg);
            }
            int tx = IsRtl ? x : x + gw;
            DrawLabel(g, Text, F(10), new Rectangle(tx, offset, ts.Width + 2, Height), fg);
        }
        FocusRing(g, r, rad);
    }
}

internal sealed class ToggleSwitch : TControl
{
    bool _on;
    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => _on;
        set { if (_on == value) return; _on = value; Invalidate(); CheckedChanged?.Invoke(this, EventArgs.Empty); }
    }

    public ToggleSwitch() { AccessibleRole = AccessibleRole.CheckButton; }

    protected override Size Measure() => new(S(48), S(28));
    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        int w = S(40), h = S(20);
        var track = new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
        using var path = Visual.Rounded(track, h / 2f);
        int d = S(Hover ? 14 : 12);
        bool right = _on ^ IsRtl;
        int cx = right ? track.Right - h / 2 : track.Left + h / 2;
        var knob = new Rectangle(cx - d / 2, track.Top + (h - d) / 2, d, d);

        if (_on)
        {
            using var b = new SolidBrush(Hover ? P.AccentHover : P.Accent);
            g.FillPath(b, path);
            using var kb = new SolidBrush(P.AccentText);
            g.FillEllipse(kb, knob);
        }
        else
        {
            if (Hover) using (var hb = new SolidBrush(P.Hover)) g.FillPath(hb, path);
            using var pen = new Pen(P.TextDim, Math.Max(1, S(1)));
            g.DrawPath(pen, path);
            using var kb = new SolidBrush(P.TextDim);
            g.FillEllipse(kb, knob);
        }
        FocusRing(g, Rectangle.Inflate(track, S(3), S(3)), h / 2f + S(3));
    }
}

internal sealed class Segmented : TControl
{
    readonly string[] _items;
    int _sel, _hoverIdx = -1;
    public event EventHandler? SelectedChanged;

    public Segmented(params string[] items) { _items = items; AccessibleRole = AccessibleRole.PageTabList; }

    public int Selected
    {
        get => _sel;
        set { if (_sel == value) return; _sel = value; Invalidate(); SelectedChanged?.Invoke(this, EventArgs.Empty); }
    }

    int SegW(int i) => Measure(_items[i], F(10)).Width + S(28);
    protected override Size Measure() => new(Enumerable.Range(0, _items.Length).Sum(SegW) + S(8), S(36));

    Rectangle Seg(int i)
    {
        int x = S(4);
        int[] order = Enumerable.Range(0, _items.Length).ToArray();
        if (IsRtl) Array.Reverse(order);
        foreach (int j in order)
        {
            if (j == i) return new Rectangle(x, S(4), SegW(j), Height - S(8));
            x += SegW(j);
        }
        return Rectangle.Empty;
    }

    int Hit(Point p) { for (int i = 0; i < _items.Length; i++) if (Seg(i).Contains(p)) return i; return -1; }

    protected override void OnMouseMove(MouseEventArgs e) { int h = Hit(e.Location); if (h != _hoverIdx) { _hoverIdx = h; Invalidate(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(EventArgs e) { _hoverIdx = -1; base.OnMouseLeave(e); }
    protected override void OnMouseClick(MouseEventArgs e) { int h = Hit(e.Location); if (h >= 0) Selected = h; base.OnMouseClick(e); }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int dir = e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Left ? -1 : 0;
        if (IsRtl) dir = -dir;
        if (dir != 0) Selected = Math.Clamp(_sel + dir, 0, _items.Length - 1);
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Visual.Rounded(r, S(6)))
        {
            using var b = new SolidBrush(P.ControlBg);
            g.FillPath(b, path);
            using var pen = new Pen(P.ControlBorder);
            g.DrawPath(pen, path);
        }
        for (int i = 0; i < _items.Length; i++)
        {
            var s = Seg(i);
            if (i == _sel || i == _hoverIdx)
            {
                using var sp = Visual.Rounded(s, S(4));
                using var sb = new SolidBrush(i == _sel ? P.Accent : P.Hover);
                g.FillPath(sb, sp);
            }
            DrawLabel(g, _items[i], F(10, i == _sel ? FontStyle.Bold : FontStyle.Regular), s,
                i == _sel ? P.AccentText : P.Text, TextFormatFlags.HorizontalCenter);
        }
        FocusRing(g, r, S(6));
    }
}

internal sealed class Stepper : TControl
{
    int _value;
    public int Min { get; init; }
    public int Max { get; init; }
    public int Step { get; init; } = 1;
    public Func<int, string> Format { get; init; } = v => v.ToString();
    public event EventHandler? ValueChanged;

    public Stepper() { AccessibleRole = AccessibleRole.SpinButton; }

    public int Value
    {
        get => _value;
        set
        {
            int v = Math.Clamp(value, Min, Max);
            if (v == _value) return;
            _value = v;
            AccessibleValue();
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    void AccessibleValue() => AccessibleDescription = Format(_value);

    int ValueW => Math.Max(Measure(Format(Max), F(10, FontStyle.Bold)).Width, Measure(Format(Min), F(10, FontStyle.Bold)).Width) + S(20);
    protected override Size Measure() => new(S(36) * 2 + ValueW, S(36));

    Rectangle Minus => new(0, 0, S(36), Height);
    Rectangle Plus => new(Width - S(36), 0, S(36), Height);
    int _hoverPart; // -1 minus, 1 plus

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = Minus.Contains(e.Location) ? -1 : Plus.Contains(e.Location) ? 1 : 0;
        if (h != _hoverPart) { _hoverPart = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hoverPart = 0; base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (Minus.Contains(e.Location)) Value -= Step;
        else if (Plus.Contains(e.Location)) Value += Step;
        base.OnMouseClick(e);
    }

    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Right or Keys.Up) Value += Step;
        if (e.KeyCode is Keys.Left or Keys.Down) Value -= Step;
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Visual.Rounded(r, S(6)))
        {
            using var b = new SolidBrush(P.ControlBg);
            g.FillPath(b, path);
            using var pen = new Pen(P.ControlBorder);
            g.DrawPath(pen, path);
        }
        void Btn(Rectangle br, string glyph, bool enabled, bool hover)
        {
            var inner = Rectangle.Inflate(br, -S(4), -S(4));
            if (hover && enabled) using (var hp = Visual.Rounded(inner, S(4))) using (var hb = new SolidBrush(P.Hover)) g.FillPath(hb, hp);
            DrawLabel(g, glyph, Icons(9f), br, enabled ? P.Text : P.Border, TextFormatFlags.HorizontalCenter);
        }
        Btn(Minus, Theme.GlyphMinus, _value > Min, _hoverPart == -1);
        Btn(Plus, Theme.GlyphAdd, _value < Max, _hoverPart == 1);
        // numbers and units stay left-to-right in every language
        TextRenderer.DrawText(g, Format(_value), F(10, FontStyle.Bold), new Rectangle(S(36), 0, Width - S(72), Height), P.Text,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        FocusRing(g, r, S(6));
    }
}

/// <summary>Combo-box look-alike that opens a themed menu; handles long lists (scrolls).</summary>
internal sealed class DropButton : TControl
{
    public List<string> Items { get; } = new();
    public string? ExtraItem { get; set; }
    public int MinTextWidth { get; set; }
    int _sel;
    public event EventHandler? SelectedChanged;
    public event EventHandler? ExtraClicked;

    public DropButton() { AccessibleRole = AccessibleRole.ComboBox; }

    public int Selected
    {
        get => _sel;
        set { if (_sel == value) return; _sel = value; AccessibleName = Current; Invalidate(); SelectedChanged?.Invoke(this, EventArgs.Empty); }
    }

    string Current => _sel >= 0 && _sel < Items.Count ? Items[_sel] : "";

    protected override Size Measure()
    {
        int tw = Math.Max(MinTextWidth, Items.Count == 0 ? 0 : Items.Max(i => Measure(i, F(10)).Width));
        return new Size(tw + S(52), S(36));
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        for (int i = 0; i < Items.Count; i++)
        {
            int idx = i;
            var it = new ToolStripMenuItem(Items[i]) { Checked = i == _sel };
            it.Click += (_, _) => Selected = idx;
            menu.Items.Add(it);
        }
        if (ExtraItem != null)
        {
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(ExtraItem, null, (_, _) => ExtraClicked?.Invoke(this, EventArgs.Empty));
        }
        Theme.StyleMenu(menu, this);
        menu.MinimumSize = new Size(Width, 0);
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(this, new Point(IsRtl ? Width : 0, Height + S(2)), IsRtl ? ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight);
    }

    protected override bool IsInputKey(Keys k) => k is Keys.Up or Keys.Down || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Down) Selected = Math.Min(_sel + 1, Items.Count - 1);
        if (e.KeyCode == Keys.Up) Selected = Math.Max(_sel - 1, 0);
        base.OnKeyDown(e);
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
        int chevW = S(36);
        var textR = IsRtl ? new Rectangle(chevW, 0, Width - chevW - S(12), Height) : new Rectangle(S(12), 0, Width - chevW - S(12), Height);
        DrawLabel(g, Current, F(10), textR, P.Text, TextFormatFlags.EndEllipsis);
        var chevR = IsRtl ? new Rectangle(0, 0, chevW, Height) : new Rectangle(Width - chevW, 0, chevW, Height);
        DrawLabel(g, Theme.GlyphChevron, Icons(8f), chevR, P.TextDim, TextFormatFlags.HorizontalCenter);
        FocusRing(g, r, S(6));
    }
}

/// <summary>Draws a shortcut as key caps: [Ctrl] + [Space], or "Tap [Right Shift]".</summary>
internal sealed class KeycapView : TControl
{
    public List<string> KeyLabels { get; set; } = new();
    public string? Prefix { get; set; }
    public float Pt { get; set; } = 10f;

    public KeycapView() { Cursor = Cursors.Default; TabStop = false; SetStyle(ControlStyles.Selectable, false); }

    protected override Size Measure() => MeasureCaps(this, KeyLabels, Prefix, Pt);

    public static Size MeasureCaps(TControl c, List<string> keys, string? prefix, float pt)
    {
        var f = Theme.Font(c, pt, FontStyle.Bold);
        var fp = Theme.Font(c, pt);
        int s(float px) => Theme.S(c, px);
        int w = 0;
        if (!string.IsNullOrEmpty(prefix)) w += Measure(prefix, fp).Width + s(8);
        for (int i = 0; i < keys.Count; i++)
        {
            w += Math.Max(Measure(keys[i], f).Width + s(18), s(34));
            if (i < keys.Count - 1) w += Measure("+", fp).Width + s(10);
        }
        return new Size(Math.Max(w, 1), (int)(Measure("Hg", f).Height + s(16)));
    }

    public static void DrawCaps(Graphics g, TControl c, List<string> keys, string? prefix, float pt, Point origin, int height)
    {
        var f = Theme.Font(c, pt, FontStyle.Bold);
        var fp = Theme.Font(c, pt);
        int s(float px) => Theme.S(c, px);
        var P = Theme.P;
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter;
        int x = origin.X;
        bool hasPrefix = !string.IsNullOrEmpty(prefix);
        int prefixW = hasPrefix ? Measure(prefix!, fp).Width : 0;
        if (hasPrefix)
        {
            // the word reads first: left in LTR, right in RTL (key caps stay left-to-right)
            int px = I18n.Rtl ? origin.X + MeasureCaps(c, keys, prefix, pt).Width - prefixW : x;
            TextRenderer.DrawText(g, prefix, fp, new Rectangle(px, origin.Y, prefixW, height), P.TextDim, flags);
            if (!I18n.Rtl) x += prefixW + s(8);
        }
        int edge = Math.Max(2, s(2));
        for (int i = 0; i < keys.Count; i++)
        {
            int w = Math.Max(Measure(keys[i], f).Width + s(18), s(34));
            var body = new Rectangle(x, origin.Y + s(2), w, height - s(4) - edge);
            using (var shadow = Visual.Rounded(new Rectangle(body.X, body.Y + edge, body.Width, body.Height), s(5)))
            using (var sb = new SolidBrush(P.KeyEdge)) g.FillPath(sb, shadow);
            using (var face = Visual.Rounded(body, s(5)))
            {
                using var fb = new SolidBrush(P.KeyFace);
                g.FillPath(fb, face);
                using var pen = new Pen(P.KeyEdge);
                g.DrawPath(pen, face);
            }
            TextRenderer.DrawText(g, keys[i], f, body, P.Text, flags);
            x += w;
            if (i < keys.Count - 1)
            {
                int plusW = Measure("+", fp).Width + s(10);
                TextRenderer.DrawText(g, "+", fp, new Rectangle(x, origin.Y, plusW, height - edge), P.TextDim, flags);
                x += plusW;
            }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        DrawCaps(g, this, KeyLabels, Prefix, Pt, Point.Empty, Height);
    }
}

/// <summary>Rounded card surface; children sit on <see cref="Palette.Card"/>.</summary>
internal sealed class Card : Panel
{
    public Card()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.P.Card;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.P.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        float rad = Theme.S(this, 8);
        using var path = Visual.Rounded(r, rad);
        using var b = new SolidBrush(Theme.P.Card);
        g.FillPath(b, path);
        using var pen = new Pen(Theme.P.Border);
        g.DrawPath(pen, path);
    }
}
