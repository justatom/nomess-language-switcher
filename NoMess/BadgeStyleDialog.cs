using System.Diagnostics;
using System.Globalization;

namespace NoMess;

/// <summary>Edit how the badge looks for one keyboard language, with a live preview.</summary>
internal sealed class BadgeStyleDialog : ThemedForm
{
    readonly BadgeStyle _st;
    readonly LayoutInfo _layout;
    readonly string _langName;
    readonly bool _showName;
    string? _lastGradient;

    readonly Panel _scroller = new() { Dock = DockStyle.Fill, AutoScroll = true };
    readonly Panel _content = new();
    readonly Panel _footer = new() { Dock = DockStyle.Bottom };
    readonly List<Control> _transient = new();

    BadgePreview _preview = null!;
    Label _contrast = null!;
    TextField _text = null!;
    FontPicker _font = null!;
    ToggleSwitch _bold = null!;
    ColorButton _textColor = null!, _solidColor = null!;
    Segmented _bgKind = null!;
    GradientGrid _presets = null!;
    Segmented _presetSource = null!;
    TextField _presetSearch = null!;
    Label _presetStatus = null!;
    TextField _css = null!;
    FlatButton _apply = null!, _linkWeb = null!, _linkCoolors = null!;
    Label _cssError = null!;
    Stepper _angle = null!, _bgOpacity = null!, _opacity = null!;
    readonly List<ColorButton> _stops = new();
    bool _loading;

    public BadgeStyle Result => _st;
    /// <summary>Dev renders: size to the full content instead of the screen.</summary>
    public static bool NoHeightLimit;
    int W => S(580);
    int X0 => S(24);
    int InnerW => W - 2 * X0;

    public BadgeStyleDialog(BadgeStyle style, LayoutInfo layout, bool showName)
    {
        _st = style.Clone();
        _layout = layout;
        _langName = layout.Name.Split(" — ")[0];
        _showName = showName;
        if (CssBackground.Parse(_st.Background) is { IsSolid: false }) _lastGradient = _st.Background;

        Text = I18n.T("style.title", $"{layout.Code} · {_langName}");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ApplyChrome();
        _scroller.BackColor = _content.BackColor = _footer.BackColor = Theme.P.Bg;
        _scroller.Controls.Add(_content);
        _scroller.HandleCreated += (_, _) => Theme.StyleScrollbars(_scroller);
        Controls.Add(_scroller);
        Controls.Add(_footer);
        CreateControls();
        LoadValues();
        DoLayout();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; e.Handled = true; }
        base.OnKeyDown(e);
    }

    void CreateControls()
    {
        var p = Theme.P;
        _preview = new BadgePreview { Backdrop = true };
        _contrast = Lbl("", 9.5f, p.TextDim, InnerW, back: p.Bg);

        _text = new TextField();
        _text.Box.TextChanged += (_, _) => { if (!_loading) { _st.Text = string.IsNullOrWhiteSpace(_text.Text) ? null : _text.Text; Refresh(); } };
        _font = new FontPicker();
        _font.FontPicked += (_, _) =>
        {
            if (_loading) return;
            _st.Font = _font.FontName;
            Refresh();
        };
        _bold = new ToggleSwitch();
        _bold.CheckedChanged += (_, _) => { if (!_loading) { _st.Bold = _bold.Checked; Refresh(); } };
        _textColor = new ColorButton();
        _textColor.ColorChanged += (_, _) => { if (!_loading) { _st.TextColor = CssBackground.Hex(_textColor.Value); Refresh(); } };

        _bgKind = new Segmented(I18n.T("style.solid"), I18n.T("style.gradient"));
        _bgKind.SelectedChanged += (_, _) =>
        {
            if (_loading) return;
            var bg = CssBackground.Parse(_st.Background) ?? CssBackground.Solid(Color.SlateGray);
            if (_bgKind.Selected == 0)
            {
                if (!bg.IsSolid) _lastGradient = _st.Background;
                _st.Background = CssBackground.Hex(Color.FromArgb(255, bg.FirstColor));
            }
            else
            {
                var c = Color.FromArgb(255, bg.FirstColor);
                _st.Background = _lastGradient ?? CssBackground.Linear(135, new[] { c, Shift(c) }).ToCss();
            }
            LoadValues();
            DoLayout();
        };
        _solidColor = new ColorButton();
        _solidColor.ColorChanged += (_, _) => { if (!_loading) { _st.Background = CssBackground.Hex(_solidColor.Value); Refresh(); } };

        _presets = new GradientGrid(GradientPresets.All) { VisibleRows = 5, EmptyText = I18n.T("style.presets.none") };
        _presets.Picked += preset => SetGradient(preset.Css);
        _presets.HoverChanged += ShowPresetStatus;
        _presetSource = new Segmented(I18n.T("style.presets.all"), "WebGradients", "Coolors");
        _presetSource.SelectedChanged += (_, _) => FilterPresets();
        _presetSearch = new TextField { Placeholder = I18n.T("style.presets.search") };
        _presetSearch.Box.TextChanged += (_, _) => FilterPresets();
        _presetStatus = Lbl("", 9.5f, p.TextDim, InnerW, back: p.Bg);
        _presetStatus.AutoEllipsis = true;

        _css = new TextField { Ltr = true, Placeholder = "linear-gradient(120deg, #f6d365 0%, #fda085 100%)" };
        _css.Box.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { ApplyCss(); e.SuppressKeyPress = true; } };
        _apply = new FlatButton(I18n.T("style.apply"), ButtonKind.Normal);
        _apply.Click += (_, _) => ApplyCss();
        _linkWeb = new FlatButton("webgradients.com", ButtonKind.Subtle, Theme.GlyphOpen);
        _linkWeb.Click += (_, _) => Open("https://webgradients.com/");
        _linkCoolors = new FlatButton("coolors.co/gradients", ButtonKind.Subtle, Theme.GlyphOpen);
        _linkCoolors.Click += (_, _) => Open("https://coolors.co/gradients");
        _cssError = Lbl("", 9.5f, p.Danger, InnerW, FontStyle.Bold, p.Bg);

        _angle = new Stepper { Min = 0, Max = 345, Step = 15, Format = v => $"{v}°" };
        _angle.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            var bg = CssBackground.Parse(_st.Background);
            if (bg is not { IsSimpleLinear: true }) return;
            bg.Layers[0].Angle = _angle.Value;
            SetGradient(bg.ToCss(), relayout: false);
        };
        _bgOpacity = new Stepper { Min = 0, Max = 100, Step = 5, Format = v => $"{v}%" };
        _bgOpacity.ValueChanged += (_, _) => { if (!_loading) { _st.BackgroundOpacity = _bgOpacity.Value; Refresh(); } };
        _opacity = new Stepper { Min = 10, Max = 100, Step = 5, Format = v => $"{v}%" };
        _opacity.ValueChanged += (_, _) => { if (!_loading) { _st.Opacity = _opacity.Value; Refresh(); } };

        // footer
        var reset = new FlatButton(I18n.T("style.reset"), ButtonKind.Subtle);
        reset.Click += (_, _) =>
        {
            var d = BadgeStyleDefaults.For(_layout.Code);
            foreach (var prop in typeof(BadgeStyle).GetProperties()) prop.SetValue(_st, prop.GetValue(d));
            _lastGradient = null;
            LoadValues();
            DoLayout();
        };
        var cancel = new FlatButton(I18n.T("dialog.cancel"));
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        var save = new FlatButton(I18n.T("dialog.save"), ButtonKind.Primary);
        save.Click += (_, _) => DialogResult = DialogResult.OK;
        var fp = new Placer(_footer, W, I18n.Rtl);
        var bs = Placer.Pref(save); var cs = Placer.Pref(cancel); var rs = Placer.Pref(reset);
        int fy = S(14);
        fp.Put(reset, X0 - S(8), fy, rs.Width, rs.Height);
        fp.Put(save, W - X0 - bs.Width, fy, bs.Width, bs.Height);
        fp.Put(cancel, W - X0 - bs.Width - S(8) - cs.Width, fy, cs.Width, cs.Height);
        _footer.Height = fy + bs.Height + S(18);
        _footer.Paint += (_, e) => { using var pen = new Pen(Theme.P.Border); e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0); };
        AcceptButton = null;
    }

    /// <summary>Dev renders: preset filter as if the user had chosen it.</summary>
    internal void DevFilter(int source, string query) { _presetSource.Selected = source; _presetSearch.Text = query; }

    void FilterPresets()
    {
        GradientSource? src = _presetSource.Selected switch { 1 => GradientSource.WebGradients, 2 => GradientSource.Coolors, _ => null };
        _presets.SetFilter(src, _presetSearch.Text);
        ShowPresetStatus(null);
    }

    /// <summary>Name of the hovered (or else the chosen) preset, or how many match.</summary>
    void ShowPresetStatus(GradientPreset? hovered)
    {
        var p = hovered ?? _presets.Selected;
        string count = I18n.T("style.presets.count", _presets.MatchCount);
        _presetStatus.Text = p == null ? count : $"{p.Name} · {p.Source} #{p.Number:000}   ({count})";
    }

    static Color Shift(Color c)
    {
        // a second colour for a new gradient: same family, noticeably lighter or darker
        float l = c.GetBrightness();
        return CssBackground.Hsl(c.GetHue() + 35, Math.Max(0.45f, c.GetSaturation()), l > 0.55f ? l - 0.25f : l + 0.2f);
    }

    static void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    void ApplyCss()
    {
        var bg = CssBackground.Parse(_css.Text);
        if (bg == null) { _cssError.Text = I18n.T("style.css.bad"); DoLayout(); return; }
        _cssError.Text = "";
        SetGradient(_css.Text.Trim());
    }

    void SetGradient(string css, bool relayout = true)
    {
        _st.Background = css;
        if (CssBackground.Parse(css) is { IsSolid: false }) _lastGradient = css;
        _cssError.Text = "";
        LoadValues();
        if (relayout) DoLayout(); else Refresh();
    }

    /// <summary>Copy the style into the controls.</summary>
    void LoadValues()
    {
        _loading = true;
        try
        {
            _text.Text = _st.Text ?? "";
            _text.Placeholder = I18n.T("style.label.hint", _layout.Code);
            _font.FontName = I18n.FontExists(_st.Font) ? _st.Font : "Segoe UI";
            _bold.Checked = _st.Bold;
            _textColor.Value = CssBackground.ColorOr(_st.TextColor, Color.White);
            var bg = CssBackground.Parse(_st.Background) ?? CssBackground.Solid(Color.SlateGray);
            _bgKind.Selected = bg.IsSolid ? 0 : 1;
            _solidColor.Value = Color.FromArgb(255, bg.FirstColor);
            _presets.SelectedCss = _st.Background;
            ShowPresetStatus(null);
            if (!bg.IsSolid) _css.Text = bg.IsSimpleLinear ? bg.ToCss() : _st.Background;
            if (bg.IsSimpleLinear) _angle.Value = (int)Math.Round(((bg.Layers[0].Angle % 360) + 360) % 360);
            _bgOpacity.Value = _st.BackgroundOpacity;
            _opacity.Value = _st.Opacity;

            foreach (var b in _stops) b.Dispose();
            _stops.Clear();
            if (bg.IsSimpleLinear)
            {
                var layer = bg.Layers[0];
                for (int i = 0; i < layer.Stops.Count && i < 8; i++)
                {
                    int idx = i;
                    var cb = new ColorButton { Value = layer.Stops[i].Color };
                    cb.ColorChanged += (_, _) =>
                    {
                        var cur = CssBackground.Parse(_st.Background);
                        if (cur is not { IsSimpleLinear: true } || idx >= cur.Layers[0].Stops.Count) return;
                        cur.Layers[0].Stops[idx] = (cb.Value, cur.Layers[0].Stops[idx].Pos);
                        _st.Background = cur.ToCss();
                        _lastGradient = _st.Background;
                        _css.Text = _st.Background;
                        Refresh();
                    };
                    _stops.Add(cb);
                }
            }
        }
        finally { _loading = false; }
        Refresh();
    }

    /// <summary>Redraw the preview and the contrast line.</summary>
    new void Refresh()
    {
        float k = DeviceDpi / 96f * 1.3f;
        string label = string.IsNullOrWhiteSpace(_st.Text) ? _layout.Code : _st.Text!;
        try { _preview.SetBadge(BadgeRenderer.Render(_st, label, _showName ? _langName : null, k), (int)(_st.Opacity * 2.55)); }
        catch { _preview.SetBadge(null, 255); }

        if (_st.BackgroundOpacity < 60)
        {
            // "Contrast — depends on …": the word from the translated template, without the ratio
            string word = I18n.T("style.contrast", "\u0001").Replace("\u0001:1", "").Replace("\u0001", "").Trim(' ', ':', '：');
            _contrast.Text = word + " — " + I18n.T("style.contrast.depends");
            _contrast.ForeColor = Theme.P.TextDim;
        }
        else
        {
            double r = BadgeRenderer.WorstContrast(_st);
            string verdict = r >= 4.5 ? "good" : r >= 3 ? "ok" : "bad";
            _contrast.Text = I18n.T("style.contrast", r.ToString("0.0", CultureInfo.InvariantCulture)) + " — " + I18n.T("style.contrast." + verdict);
            _contrast.ForeColor = verdict == "bad" ? Theme.P.Warn : Theme.P.TextDim;
        }
    }

    // ---------- layout ----------

    /// <summary>A thin rule between groups; returns the new y.</summary>
    int Rule(Placer place, int y)
    {
        place.Put(Track(Separator()), X0, y + S(6), InnerW, Math.Max(1, S(1)));
        return y + S(6) + Math.Max(1, S(1)) + S(16);
    }
    Label Dim(string t, int w) => Track(Lbl(t, 9.5f, Theme.P.TextDim, w, back: Theme.P.Bg));
    T Track<T>(T c) where T : Control { _transient.Add(c); return c; }

    /// <summary>Title on the start side, control on the end side; returns the new y.</summary>
    int Row(Placer place, int y, string title, Control right, int? rightW = null)
    {
        var rs = Placer.Pref(right);
        int rw = rightW ?? rs.Width;
        var tl = Track(Lbl(title, 10.5f, Theme.P.Text, InnerW - rw - S(16), back: Theme.P.Bg));
        var ts = Placer.Pref(tl);
        int h = Math.Max(ts.Height, rs.Height);
        place.Put(tl, X0, y + (h - ts.Height) / 2, ts.Width, ts.Height);
        right.AccessibleName ??= title;
        place.Put(right, X0 + InnerW - rw, y + (h - rs.Height) / 2, rw, rs.Height);
        return y + h + S(10);
    }

    void DoLayout()
    {
        int scroll = -_scroller.AutoScrollPosition.Y;
        SuspendLayout();
        _content.Controls.Clear();
        foreach (var c in _transient) c.Dispose();
        _transient.Clear();
        var place = new Placer(_content, W, I18n.Rtl);
        int y = S(20);

        place.Put(_preview, X0, y, InnerW, S(110)); y += S(110) + S(8);
        y += place.Put(_contrast, X0, y).Height + S(6);
        y = Rule(place, y);
        y = Row(place, y, I18n.T("style.label"), _text, S(220));
        y = Row(place, y, I18n.T("style.font"), _font, S(220));
        y = Row(place, y, I18n.T("style.bold"), _bold);
        y = Row(place, y, I18n.T("style.textcolor"), _textColor);
        y = Rule(place, y);
        y = Row(place, y, I18n.T("style.background"), _bgKind);
        var bg = CssBackground.Parse(_st.Background) ?? CssBackground.Solid(Color.SlateGray);
        if (bg.IsSolid)
        {
            y = Row(place, y, I18n.T("style.color"), _solidColor);
        }
        else
        {
            y = Row(place, y, I18n.T("style.presets"), _presetSource);
            place.Put(_presetSearch, X0, y, InnerW, S(36)); y += S(36) + S(10);
            _presets.Columns = InnerW >= S(500) ? 8 : 6;
            int gh = _presets.HeightFor(InnerW);
            place.Put(_presets, X0, y, InnerW, gh); y += gh + S(8);
            var ps = Placer.Pref(_presetStatus);
            place.Put(_presetStatus, X0, y, InnerW, ps.Height); y += ps.Height + S(2);
            y += place.Put(Dim(I18n.T("style.presets.credit"), InnerW), X0, y).Height + S(16);

            y += place.Put(Track(Lbl(I18n.T("style.css"), 10.5f, Theme.P.Text, InnerW, back: Theme.P.Bg)), X0, y).Height + S(8);
            var aps = Placer.Pref(_apply);
            place.Put(_css, X0, y, InnerW - aps.Width - S(8), S(36));
            place.Put(_apply, X0 + InnerW - aps.Width, y + (S(36) - aps.Height) / 2, aps.Width, aps.Height);
            y += S(36) + S(6);
            y += place.Put(Dim(I18n.T("style.css.hint"), InnerW), X0, y).Height + S(4);
            var w1 = Placer.Pref(_linkWeb); var w2 = Placer.Pref(_linkCoolors);
            place.Put(_linkWeb, X0 - S(8), y, w1.Width, w1.Height);
            place.Put(_linkCoolors, X0 - S(8) + w1.Width + S(4), y, w2.Width, w2.Height);
            y += w1.Height + S(4);
            if (_cssError.Text.Length > 0) y += place.Put(_cssError, X0, y).Height + S(6);
            y += S(8);

            if (bg.IsSimpleLinear)
            {
                y = Row(place, y, I18n.T("style.angle"), _angle);
                y += place.Put(Track(Lbl(I18n.T("style.stops"), 10.5f, Theme.P.Text, InnerW, back: Theme.P.Bg)), X0, y).Height + S(8);
                int x = 0, rowH = 0;
                foreach (var sb in _stops)
                {
                    var ss = Placer.Pref(sb);
                    if (x > 0 && x + ss.Width > InnerW) { x = 0; y += rowH + S(8); }
                    place.Put(sb, X0 + x, y, ss.Width, ss.Height);
                    x += ss.Width + S(8);
                    rowH = ss.Height;
                }
                y += rowH + S(12);
            }
            else
            {
                y += place.Put(Dim(I18n.T("style.layered"), InnerW), X0, y).Height + S(12);
            }
        }
        y = Rule(place, y - S(10));
        y = Row(place, y, I18n.T("style.bgopacity"), _bgOpacity);
        y = Row(place, y, I18n.T("style.opacity"), _opacity);
        y += S(10);

        _content.Location = Point.Empty;
        _content.Size = new Size(W, y);
        int sb2 = SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi);
        var wa = Screen.FromControl(this).WorkingArea;
        int borderH = Height - ClientSize.Height;
        int clientH = NoHeightLimit ? y + _footer.Height : Math.Min(y + _footer.Height, (int)(wa.Height * 0.9) - borderH);
        bool scrolls = y + _footer.Height > clientH;
        ClientSize = new Size(W + (scrolls ? sb2 : 0), clientH);
        ResumeLayout(true);
        _scroller.AutoScrollPosition = new Point(0, scroll);
    }
}
