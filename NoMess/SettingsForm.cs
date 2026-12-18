using System.Diagnostics;

namespace NoMess;

/// <summary>What the settings window needs from the running app.</summary>
internal interface IAppHost
{
    AppConfig Config { get; }
    HotkeyEngine Engine { get; }
    bool Enabled { get; set; }
    /// <summary>Save and apply; visual = theme, size or language changed.</summary>
    void ConfigChanged(bool visual);
    /// <summary>Show the badge for the current keyboard language.</summary>
    void PreviewBadge();
}

/// <summary>
/// Places controls at explicit positions inside a container of known width and mirrors
/// them for right-to-left languages. Used instead of nested auto-size layout panels,
/// whose measuring cost grows exponentially with depth.
/// </summary>
internal sealed class Placer
{
    readonly Control _parent;
    readonly int _width;
    readonly bool _rtl;

    public Placer(Control parent, int width, bool rtl) { _parent = parent; _width = width; _rtl = rtl; }

    public T Put<T>(T c, int x, int y, int w, int h) where T : Control
    {
        if (c is Label l) l.AutoSize = false;
        if (c is TControl t) t.AutoSize = false;
        c.Bounds = _rtl ? new Rectangle(_width - x - w, y, w, h) : new Rectangle(x, y, w, h);
        _parent.Controls.Add(c);
        return c;
    }

    /// <summary>Place at its preferred size; returns that size.</summary>
    public Size Put(Control c, int x, int y)
    {
        var s = Pref(c);
        Put(c, x, y, s.Width, s.Height);
        return s;
    }

    public static Size Pref(Control c) => c is Label l ? l.GetPreferredSize(new Size(l.MaximumSize.Width, 0)) : c.GetPreferredSize(Size.Empty);
}

/// <summary>Helpers shared by the themed windows.</summary>
internal abstract class ThemedForm : Form
{
    protected readonly ToolTip Tips = new();

    protected ThemedForm()
    {
        AutoScaleMode = AutoScaleMode.None;
        Icon = Visual.AppIcon;
        DoubleBuffered = true;
        KeyPreview = true;
    }

    protected int S(float px) => Theme.S(this, px);
    protected Font F(float pt, FontStyle s = FontStyle.Regular) => Theme.Font(this, pt, s);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.StyleWindow(this);
    }

    protected void ApplyChrome()
    {
        BackColor = Theme.P.Bg;
        ForeColor = Theme.P.Text;
        Font = F(10);
        RightToLeft = I18n.Rtl ? RightToLeft.Yes : RightToLeft.No;
        RightToLeftLayout = false;
        Theme.StyleWindow(this);
    }

    protected Label Lbl(string text, float pt, Color color, int maxWidth, FontStyle style = FontStyle.Regular, Color? back = null) => new()
    {
        Text = text,
        Font = F(pt, style),
        ForeColor = color,
        BackColor = back ?? Theme.P.Card,
        AutoSize = true,
        MaximumSize = new Size(Math.Max(1, maxWidth), 0),
        UseMnemonic = false,
        Margin = new Padding(0),
        TextAlign = I18n.Rtl ? ContentAlignment.TopRight : ContentAlignment.TopLeft,
    };

    protected Control Separator() => new Panel { BackColor = Theme.P.Border, Margin = new Padding(0) };
}

internal sealed class SettingsForm : ThemedForm
{
    readonly IAppHost _host;
    Panel? _scroller;
    ToggleSwitch? _enabledSwitch;
    Label? _enabledLabel;
    List<LayoutInfo> _layouts = LayoutSwitcher.Installed();

    AppConfig Cfg => _host.Config;
    int CardW => S(660);
    int Pad => S(20);
    int CardPad => S(20);
    int InnerW => CardW - 2 * CardPad;
    bool Rtl => I18n.Rtl;

    public SettingsForm(IAppHost host)
    {
        _host = host;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        Build();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        BeginInvoke(Rebuild);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { Close(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    /// <summary>Recreate everything (theme, language, or size changed), keeping the scroll position.</summary>
    public void Rebuild()
    {
        if (IsDisposed) return;
        int scroll = _scroller != null ? -_scroller.AutoScrollPosition.Y : 0;
        var topLeft = Location;
        _layouts = LayoutSwitcher.Installed();
        Build();
        Location = topLeft;
        if (_scroller != null) _scroller.AutoScrollPosition = new Point(0, scroll);
    }

    public void SyncEnabled()
    {
        if (_enabledSwitch == null || _enabledLabel == null) return;
        _enabledSwitch.Checked = _host.Enabled;
        _enabledLabel.Text = I18n.T(_host.Enabled ? "header.enabled" : "header.paused");
    }

    void Build()
    {
        SuspendLayout();
        var old = Controls.Cast<Control>().ToList();
        Controls.Clear();
        foreach (var c in old) c.Dispose();
        Tips.RemoveAll();

        Text = App.Name;
        ApplyChrome();

        int sb = SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi);
        int pageW = CardW + 2 * Pad;     // area the cards sit in
        int clientW = pageW + sb;

        var header = new Panel { Dock = DockStyle.Top, BackColor = Theme.P.Bg };
        header.Height = BuildHeader(header, pageW);

        var content = new Panel { BackColor = Theme.P.Bg, Location = Point.Empty };
        var place = new Placer(content, pageW, Rtl);
        int y = 0;
        foreach (var card in new[] { BuildShortcuts(), BuildCycle(), BuildBadge(), BuildGeneral(), BuildAppearance() })
        {
            place.Put(card, Pad, y, CardW, card.Height);
            y += card.Height + S(12);
        }
        y = BuildFooter(place, y) + S(16);
        content.Size = new Size(pageW, y);

        _scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.P.Bg };
        _scroller.Controls.Add(content);
        _scroller.HandleCreated += (_, _) => Theme.StyleScrollbars(_scroller!);

        Controls.Add(header);
        Controls.Add(_scroller);
        _scroller.BringToFront();

        int wantH = header.Height + content.Height;
        var wa = Screen.FromControl(this).WorkingArea;
        int borderW = Width - ClientSize.Width;
        int borderH = Height - ClientSize.Height;
        int clientH = Math.Min(wantH, (int)(wa.Height * 0.92) - borderH);
        // width is fixed, height is free (MaximumSize height 0 would clamp it to 0)
        MinimumSize = Size.Empty;
        MaximumSize = new Size(clientW + borderW, SystemInformation.VirtualScreen.Height * 2);
        MinimumSize = new Size(clientW + borderW, Math.Min(S(360), clientH + borderH));
        ClientSize = new Size(clientW, clientH);
        if (Right > wa.Right) Left = Math.Max(wa.Left, wa.Right - Width);
        if (Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
        ResumeLayout(true);
        if (_scroller.IsHandleCreated) Theme.StyleScrollbars(_scroller);
    }

    int BuildHeader(Panel header, int width)
    {
        var p = Theme.P;
        var place = new Placer(header, width, Rtl);
        int top = S(18), icon = S(40);

        _enabledLabel = Lbl("", 10f, p.Text, S(160), back: p.Bg);
        _enabledSwitch = new ToggleSwitch { Checked = _host.Enabled, AccessibleName = I18n.T("header.enabled") };
        _enabledSwitch.CheckedChanged += (_, _) => { _host.Enabled = _enabledSwitch.Checked; SyncEnabled(); };
        SyncEnabled();
        var swS = Placer.Pref(_enabledSwitch);
        int statusLabelW = Math.Max(Placer.Pref(Lbl(I18n.T("header.enabled"), 10f, p.Text, S(160))).Width,
                                    Placer.Pref(Lbl(I18n.T("header.paused"), 10f, p.Text, S(160))).Width);

        int textX = Pad + icon + S(12);
        int textW = width - textX - Pad - swS.Width - statusLabelW - S(16);
        var title = Lbl(App.Name, 15f, p.Text, textW, FontStyle.Bold, p.Bg);
        var tag = Lbl(I18n.T("app.tagline"), 10f, p.TextDim, textW, back: p.Bg);
        var ts = Placer.Pref(title);
        var gs = Placer.Pref(tag);
        int blockH = Math.Max(icon, ts.Height + gs.Height);

        place.Put(new PictureBox { Image = Visual.AppIcon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, BackColor = p.Bg },
            Pad, top + (blockH - icon) / 2, icon, icon);
        int ty = top + (blockH - ts.Height - gs.Height) / 2;
        place.Put(title, textX, ty, ts.Width, ts.Height);
        place.Put(tag, textX, ty + ts.Height, gs.Width, gs.Height);

        int swX = width - Pad - swS.Width;
        place.Put(_enabledSwitch, swX, top + (blockH - swS.Height) / 2, swS.Width, swS.Height);
        var ls = Placer.Pref(_enabledLabel);
        place.Put(_enabledLabel, swX - S(6) - statusLabelW, top + (blockH - ls.Height) / 2, statusLabelW, ls.Height);
        _enabledLabel.TextAlign = ContentAlignment.MiddleRight; // a RightToLeft label mirrors this itself
        return top + blockH + S(14);
    }

    // ---------- card scaffolding ----------

    sealed class CardBuilder
    {
        public readonly Card Card;
        public readonly Placer Place;
        public int Y;
        readonly SettingsForm _f;

        public CardBuilder(SettingsForm f, string title, Control? headerRight)
        {
            _f = f;
            Card = new Card { Width = f.CardW };
            Place = new Placer(Card, f.CardW, f.Rtl);
            int y = f.S(16);
            var rs = headerRight != null ? Placer.Pref(headerRight) : Size.Empty;
            var tl = f.Lbl(title, 12f, Theme.P.Text, f.InnerW - rs.Width - f.S(12), FontStyle.Bold);
            var ts = Placer.Pref(tl);
            int h = Math.Max(ts.Height, rs.Height);
            Place.Put(tl, f.CardPad, y + (h - ts.Height) / 2, ts.Width, ts.Height);
            if (headerRight != null)
                Place.Put(headerRight, f.CardW - f.CardPad - rs.Width, y + (h - rs.Height) / 2, rs.Width, rs.Height);
            Y = y + h + f.S(8);
        }

        public void Separator()
        {
            Place.Put(_f.Separator(), _f.CardPad, Y, _f.InnerW, Math.Max(1, _f.S(1)));
            Y += Math.Max(1, _f.S(1));
        }

        /// <summary>A full-width wrapped text line.</summary>
        public void Text(string text, float pt, Color color, int after)
        {
            var l = _f.Lbl(text, pt, color, _f.InnerW);
            var s = Placer.Pref(l);
            Place.Put(l, _f.CardPad, Y, s.Width, s.Height);
            Y += s.Height + after;
        }

        /// <summary>Setting row: title + description on the start side, a control on the end side.</summary>
        public void Row(string title, string? desc, Control right, bool separatorAbove)
        {
            if (separatorAbove) Separator();
            int vpad = _f.S(11);
            var rs = Placer.Pref(right);
            int textW = _f.InnerW - rs.Width - _f.S(20);
            var tl = _f.Lbl(title, 10.5f, Theme.P.Text, textW);
            var ts = Placer.Pref(tl);
            Label? dl = string.IsNullOrEmpty(desc) ? null : _f.Lbl(desc, 9.5f, Theme.P.TextDim, textW);
            var ds = dl != null ? Placer.Pref(dl) : Size.Empty;
            int textH = ts.Height + (dl != null ? _f.S(2) + ds.Height : 0);
            int rowH = Math.Max(textH, rs.Height);
            int y = Y + vpad;
            int ty = y + (rowH - textH) / 2;
            Place.Put(tl, _f.CardPad, ty, ts.Width, ts.Height);
            if (dl != null) Place.Put(dl, _f.CardPad, ty + ts.Height + _f.S(2), ds.Width, ds.Height);
            right.AccessibleName ??= title;
            Place.Put(right, _f.CardW - _f.CardPad - rs.Width, y + (rowH - rs.Height) / 2, rs.Width, rs.Height);
            Y = y + rowH + vpad;
        }

        public Card Done()
        {
            Card.Height = Y + _f.S(8);
            return Card;
        }
    }

    // ---------- Shortcuts ----------

    Card BuildShortcuts()
    {
        var p = Theme.P;
        var add = new FlatButton(I18n.T("shortcuts.add"), ButtonKind.Primary, Theme.GlyphAdd);
        add.Click += (_, _) => EditBinding(-1);
        var cb = new CardBuilder(this, I18n.T("shortcuts.title"), add);

        if (Cfg.Bindings.Count == 0)
        {
            cb.Y += S(4);
            cb.Text(I18n.T("shortcuts.empty"), 10f, p.TextDim, S(12));
        }
        for (int i = 0; i < Cfg.Bindings.Count; i++)
        {
            int idx = i;
            var b = Cfg.Bindings[i];
            if (i > 0) cb.Separator();

            var caps = new KeycapView
            {
                KeyLabels = KeyNames.Parts(b),
                Prefix = b.Kind == TriggerKind.Tap ? I18n.T("trigger.tap") : null,
                RightToLeft = RightToLeft.No,
            };
            var edit = new FlatButton("", ButtonKind.Subtle, Theme.GlyphEdit) { AccessibleName = I18n.T("shortcuts.edit") };
            var del = new FlatButton("", ButtonKind.Subtle, Theme.GlyphDelete) { AccessibleName = I18n.T("shortcuts.delete") };
            Tips.SetToolTip(edit, I18n.T("shortcuts.edit"));
            Tips.SetToolTip(del, I18n.T("shortcuts.delete"));
            edit.Click += (_, _) => EditBinding(idx);
            del.Click += (_, _) => { Cfg.Bindings.RemoveAt(idx); _host.ConfigChanged(false); Rebuild(); };

            var cs = Placer.Pref(caps);
            var bs = Placer.Pref(edit);
            int textX = CardPad + cs.Width + S(14);
            int textW = Math.Max(S(120), CardW - CardPad - 2 * bs.Width - S(12) - textX);
            var act = Lbl(DescribeAction(b), 10.5f, p.Text, textW);
            var asz = Placer.Pref(act);
            Label? note = b.Kind == TriggerKind.Combo && !b.Suppress ? Lbl(I18n.T("shortcuts.passthrough"), 9f, p.TextDim, textW) : null;
            var nsz = note != null ? Placer.Pref(note) : Size.Empty;
            int textH = asz.Height + nsz.Height;
            int rowH = Math.Max(Math.Max(cs.Height, textH), bs.Height);
            int y = cb.Y + S(8);

            cb.Place.Put(caps, CardPad, y + (rowH - cs.Height) / 2, cs.Width, cs.Height);
            int ty = y + (rowH - textH) / 2;
            cb.Place.Put(act, textX, ty, asz.Width, asz.Height);
            if (note != null) cb.Place.Put(note, textX, ty + asz.Height, nsz.Width, nsz.Height);
            int bx = CardW - CardPad - 2 * bs.Width - S(4);
            cb.Place.Put(edit, bx, y + (rowH - bs.Height) / 2, bs.Width, bs.Height);
            cb.Place.Put(del, bx + bs.Width + S(4), y + (rowH - bs.Height) / 2, bs.Width, bs.Height);
            cb.Y = y + rowH + S(8);
        }
        return cb.Done();
    }

    string DescribeAction(Binding b)
    {
        if (b.Action == BindingAction.Toggle) return I18n.T("action.toggle");
        var l = _layouts.FirstOrDefault(x => x.Hex == b.Layout);
        return I18n.T("action.set", l != null ? $"{l.Code} · {l.Name}" : b.Layout ?? "?");
    }

    void EditBinding(int index)
    {
        var existing = index >= 0 ? Cfg.Bindings[index] : null;
        using var dlg = new BindingDialog(existing, _layouts, _host.Engine);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Result == null) return;
        if (index >= 0) Cfg.Bindings[index] = dlg.Result; else Cfg.Bindings.Add(dlg.Result);
        int keep = index >= 0 ? index : Cfg.Bindings.Count - 1;
        for (int j = Cfg.Bindings.Count - 1; j >= 0; j--)
            if (j != keep && Cfg.Bindings[j].SameTrigger(dlg.Result)) Cfg.Bindings.RemoveAt(j);
        _host.ConfigChanged(false);
        Rebuild();
    }

    // ---------- Cycle ----------

    Card BuildCycle()
    {
        var cb = new CardBuilder(this, I18n.T("cycle.title"), null);
        cb.Text(I18n.T("cycle.desc"), 9.5f, Theme.P.TextDim, S(2));
        for (int i = 0; i < _layouts.Count; i++)
        {
            var l = _layouts[i];
            var sw = new ToggleSwitch { Checked = Cfg.CycleLayouts.Count == 0 || Cfg.CycleLayouts.Contains(l.Hex) };
            sw.CheckedChanged += (_, _) =>
            {
                var on = Cfg.CycleLayouts.Count == 0 ? _layouts.Select(x => x.Hex).ToList() : new List<string>(Cfg.CycleLayouts);
                if (sw.Checked) { if (!on.Contains(l.Hex)) on.Add(l.Hex); } else on.Remove(l.Hex);
                Cfg.CycleLayouts = on.Count == _layouts.Count || on.Count == 0 ? new List<string>() : on;
                _host.ConfigChanged(false);
            };
            cb.Row($"{l.Code}  ·  {l.Name}", null, sw, i > 0);
        }
        return cb.Done();
    }

    // ---------- Badge ----------

    Card BuildBadge()
    {
        var preview = new FlatButton(I18n.T("badge.preview"), ButtonKind.Normal, Theme.GlyphPlay);
        preview.Click += (_, _) => _host.PreviewBadge();
        var cb = new CardBuilder(this, I18n.T("badge.title"), preview);

        var osd = new ToggleSwitch { Checked = Cfg.ShowOsd };
        osd.CheckedChanged += (_, _) => { Cfg.ShowOsd = osd.Checked; _host.ConfigChanged(false); };
        cb.Row(I18n.T("general.osd"), I18n.T("badge.show.desc"), osd, false);

        var pos = new DropButton { MinTextWidth = S(170) };
        foreach (var key in new[] { "pos.caret", "pos.mouse", "pos.center", "pos.top", "pos.bottom", "pos.fixed" }) pos.Items.Add(I18n.T(key));
        pos.Selected = (int)Cfg.BadgePosition;
        pos.SelectedChanged += (_, _) =>
        {
            var chosen = (BadgePosition)pos.Selected;
            if (chosen == BadgePosition.Fixed) { if (!PickFixedPosition()) { pos.Selected = (int)Cfg.BadgePosition; return; } }
            else Cfg.BadgePosition = chosen;
            _host.ConfigChanged(false);
            BeginInvoke(Rebuild);
        };
        bool screenPos = Cfg.BadgePosition is BadgePosition.Center or BadgePosition.Top or BadgePosition.Bottom;
        cb.Row(I18n.T("badge.position"), screenPos ? I18n.T("badge.position.desc") : null, pos, true);

        if (Cfg.BadgePosition == BadgePosition.Fixed)
        {
            var set = new FlatButton(I18n.T("badge.fixed.set"), ButtonKind.Normal, Theme.GlyphMove);
            set.Click += (_, _) => { if (PickFixedPosition()) _host.ConfigChanged(false); };
            cb.Row(I18n.T("pos.fixed"), I18n.T("badge.fixed.desc"), set, true);
        }

        var size = new Stepper { Min = 50, Max = 300, Step = 10, Format = v => $"{v}%" };
        size.Value = Cfg.BadgeSize;
        size.ValueChanged += (_, _) => { Cfg.BadgeSize = size.Value; _host.ConfigChanged(false); };
        cb.Row(I18n.T("badge.size"), null, size, true);

        var showName = new ToggleSwitch { Checked = Cfg.BadgeShowName };
        showName.CheckedChanged += (_, _) => { Cfg.BadgeShowName = showName.Checked; _host.ConfigChanged(false); BeginInvoke(Rebuild); };
        cb.Row(I18n.T("badge.showname"), I18n.T("badge.showname.desc"), showName, true);

        // one row per keyboard language: its badge + Customize
        cb.Separator();
        cb.Y += S(12);
        cb.Text(I18n.T("badge.styles"), 10.5f, Theme.P.Text, S(4));
        float k = DeviceDpi / 96f * 0.9f;
        foreach (var l in _layouts)
        {
            var layout = l;
            var st = Cfg.StyleFor(l.Hex, l.Code);
            var chip = new BadgePreview { BackColor = Theme.P.Card, RightToLeft = Rtl ? RightToLeft.Yes : RightToLeft.No };
            string langName = l.Name.Split(" — ")[0];
            chip.SetBadge(BadgeRenderer.Render(st, string.IsNullOrWhiteSpace(st.Text) ? l.Code : st.Text!, Cfg.BadgeShowName ? langName : null, k),
                (int)(Math.Clamp(st.Opacity, 10, 100) * 2.55));
            var custom = new FlatButton(I18n.T("badge.customize"), ButtonKind.Normal, Theme.GlyphEdit);
            custom.Click += (_, _) => EditBadgeStyle(layout);

            var csz = chip.BadgeSize;
            var bsz = Placer.Pref(custom);
            int chipW = Math.Min(csz.Width, S(220));
            int textX = CardPad + chipW + S(14);
            var name = Lbl(l.Name, 10f, Theme.P.TextDim, Math.Max(S(80), CardW - CardPad - bsz.Width - S(12) - textX));
            var nsz = Placer.Pref(name);
            int rowH = Math.Max(Math.Max(csz.Height, nsz.Height), bsz.Height);
            int y = cb.Y + S(6);
            cb.Place.Put(chip, CardPad, y, chipW, rowH);
            cb.Place.Put(name, textX, y + (rowH - nsz.Height) / 2, nsz.Width, nsz.Height);
            cb.Place.Put(custom, CardW - CardPad - bsz.Width, y + (rowH - bsz.Height) / 2, bsz.Width, bsz.Height);
            cb.Y = y + rowH + S(6);
        }
        return cb.Done();
    }

    /// <summary>Let the user drag the badge to a spot; true if they saved one.</summary>
    bool PickFixedPosition()
    {
        var hkl = LayoutSwitcher.Current();
        string hex = LayoutSwitcher.ToHex(hkl);
        var info = _layouts.FirstOrDefault(x => x.Hex == hex) ?? _layouts.FirstOrDefault();
        if (info == null) return false;
        using var picker = new BadgePickerForm(Cfg, info.Hex, info.Code, info.Name.Split(" — ")[0]);
        if (picker.ShowDialog(this) != DialogResult.OK) return false;
        picker.ApplyTo(Cfg);
        return true;
    }

    void EditBadgeStyle(LayoutInfo l)
    {
        using var dlg = new BadgeStyleDialog(Cfg.StyleFor(l.Hex, l.Code), l, Cfg.BadgeShowName);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        Cfg.BadgeStyles[l.Hex] = dlg.Result;
        _host.ConfigChanged(false);
        Rebuild();
    }

    // ---------- General ----------

    Card BuildGeneral()
    {
        var startup = new ToggleSwitch { Checked = Cfg.StartWithWindows };
        startup.CheckedChanged += (_, _) => { Cfg.StartWithWindows = startup.Checked; _host.ConfigChanged(false); };

        var tap = new Stepper { Min = 150, Max = 2000, Step = 50, Format = v => $"{v} ms" };
        tap.Value = Cfg.TapTimeoutMs;
        tap.ValueChanged += (_, _) => { Cfg.TapTimeoutMs = tap.Value; _host.ConfigChanged(false); };

        var win = new FlatButton(I18n.T("general.winkeys.open"), ButtonKind.Normal, Theme.GlyphOpen);
        win.Click += (_, _) => OpenWindowsHotkeys();

        var cb = new CardBuilder(this, I18n.T("general.title"), null);
        cb.Row(I18n.T("general.startup"), I18n.T("general.startup.desc"), startup, false);
        cb.Row(I18n.T("general.tap"), I18n.T("general.tap.desc"), tap, true);
        cb.Row(I18n.T("general.winkeys"), I18n.T("general.winkeys.desc"), win, true);
        return cb.Done();
    }

    // ---------- Appearance ----------

    Card BuildAppearance()
    {
        var theme = new Segmented(I18n.T("theme.system"), I18n.T("theme.light"), I18n.T("theme.dark"))
        {
            Selected = (int)Cfg.Theme
        };
        theme.SelectedChanged += (_, _) => { Cfg.Theme = (ThemeMode)theme.Selected; _host.ConfigChanged(true); };

        var scale = new Stepper { Min = 80, Max = 200, Step = 10, Format = v => $"{v}%" };
        scale.Value = Cfg.UiScale;
        scale.ValueChanged += (_, _) => { Cfg.UiScale = scale.Value; _host.ConfigChanged(true); };

        var packs = I18n.Available.ToList();
        var lang = new DropButton { ExtraItem = I18n.T("language.add"), MinTextWidth = S(150) };
        lang.Items.Add(I18n.T("language.system"));
        foreach (var pk in packs) lang.Items.Add(pk.Code == "en" ? pk.Name : $"{pk.Name}  ({pk.Code})");
        int sel = Cfg.UiLanguage.Equals("system", StringComparison.OrdinalIgnoreCase) ? 0
                : packs.FindIndex(x => x.Code.Equals(Cfg.UiLanguage, StringComparison.OrdinalIgnoreCase)) + 1;
        lang.Selected = Math.Max(0, sel);
        lang.SelectedChanged += (_, _) =>
        {
            Cfg.UiLanguage = lang.Selected == 0 ? "system" : packs[lang.Selected - 1].Code;
            _host.ConfigChanged(true);
        };
        lang.ExtraClicked += (_, _) => OpenFolder(I18n.EnsureTemplate());

        var cb = new CardBuilder(this, I18n.T("appearance.title"), null);
        cb.Row(I18n.T("appearance.theme"), null, theme, false);
        cb.Row(I18n.T("appearance.scale"), null, scale, true);
        cb.Row(I18n.T("appearance.language"), null, lang, true);
        return cb.Done();
    }

    int BuildFooter(Placer place, int y)
    {
        var folder = new FlatButton(I18n.T("footer.folder"), ButtonKind.Subtle, Theme.GlyphFolder);
        folder.Click += (_, _) => OpenFolder(Path.GetDirectoryName(AppConfig.FilePath)!);
        var fs = Placer.Pref(folder);
        place.Put(folder, Pad, y, fs.Width, fs.Height);
        var ver = Lbl($"v{App.Version}", 9f, Theme.P.TextDim, S(200), back: Theme.P.Bg);
        var vs = Placer.Pref(ver);
        place.Put(ver, Pad + CardW - vs.Width - S(4), y + (fs.Height - vs.Height) / 2, vs.Width, vs.Height);
        return y + fs.Height;
    }

    static void OpenFolder(string path)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true }); } catch { }
    }

    static void OpenWindowsHotkeys()
    {
        // "Text Services and Input Languages" → Advanced Key Settings
        try
        {
            Process.Start(new ProcessStartInfo("rundll32.exe",
                "Shell32.dll,Control_RunDLL input.dll,,{C07337D3-DB2C-4D0B-9A93-B722A6C106E2}") { UseShellExecute = true });
        }
        catch { }
    }
}
