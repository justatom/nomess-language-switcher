namespace NoMess;

/// <summary>Big box that shows the recorded shortcut as key caps, or a prompt while recording.</summary>
internal sealed class CaptureBox : TControl
{
    public List<string> KeyLabels { get; set; } = new();
    public string? Prefix { get; set; }
    public bool Recording { get; set; }
    public string Placeholder { get; set; } = "";

    public CaptureBox() { AccessibleRole = AccessibleRole.Text; }

    protected override Size Measure() => new(Width > 0 ? Width : S(400), S(76));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = Visual.Rounded(r, S(8)))
        {
            using var b = new SolidBrush(Hover && !Recording ? P.Hover : P.ControlBg);
            g.FillPath(b, path);
            using var pen = new Pen(Recording ? P.Accent : P.ControlBorder, Recording ? Math.Max(2, S(2)) : 1);
            g.DrawPath(pen, path);
        }
        if (Recording || KeyLabels.Count == 0)
        {
            DrawLabel(g, Placeholder, F(11), r, Recording ? P.Text : P.TextDim, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        }
        else
        {
            var size = KeycapView.MeasureCaps(this, KeyLabels, Prefix, 12f);
            KeycapView.DrawCaps(g, this, KeyLabels, Prefix, 12f,
                new Point((Width - size.Width) / 2, (Height - size.Height) / 2), size.Height);
        }
        FocusRing(g, r, S(8));
    }
}

internal sealed class BindingDialog : ThemedForm
{
    readonly HotkeyEngine _engine;
    readonly List<LayoutInfo> _layouts;
    readonly Binding _working;
    readonly bool _isNew;
    CaptureBox _box = null!;
    DropButton _action = null!;
    ToggleSwitch _suppress = null!;
    Label _warn = null!;
    Label _error = null!;

    public Binding? Result { get; private set; }
    int W => S(520);
    int InnerW => W - 2 * S(24);

    public BindingDialog(Binding? existing, List<LayoutInfo> layouts, HotkeyEngine engine)
    {
        _engine = engine;
        _layouts = layouts;
        _isNew = existing == null;
        _working = existing?.Clone() ?? new Binding { Kind = TriggerKind.Combo, Key = 0 };

        Text = I18n.T(_isNew ? "dialog.add" : "dialog.edit");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ApplyChrome();
        Build();
        if (_isNew) Shown += (_, _) => StartRecord();
    }

    Label _h1 = null!, _h2 = null!, _hint = null!, _supTitle = null!, _supDesc = null!;
    FlatButton _again = null!, _cancel = null!, _save = null!;

    void Build()
    {
        var p = Theme.P;
        _h1 = Lbl(I18n.T("dialog.key"), 10.5f, p.Text, InnerW, FontStyle.Bold, p.Bg);
        _box = new CaptureBox { AccessibleName = I18n.T("dialog.key") };
        _box.Click += (_, _) => StartRecord();
        _hint = Lbl(I18n.T("dialog.hint"), 9.5f, p.TextDim, InnerW, back: p.Bg);
        _again = new FlatButton(I18n.T("dialog.record"), ButtonKind.Normal, Theme.GlyphKeyboard);
        _again.Click += (_, _) => StartRecord();
        _h2 = Lbl(I18n.T("dialog.action"), 10.5f, p.Text, InnerW, FontStyle.Bold, p.Bg);

        _action = new DropButton { MinTextWidth = InnerW - S(52), AccessibleName = I18n.T("dialog.action") };
        _action.Items.Add(I18n.T("action.toggle"));
        foreach (var l in _layouts) _action.Items.Add(I18n.T("action.set", $"{l.Code} · {l.Name}"));
        int sel = 0;
        if (_working.Action == BindingAction.SetLayout)
        {
            int idx = _layouts.FindIndex(l => l.Hex == _working.Layout);
            if (idx >= 0) sel = idx + 1;
        }
        _action.Selected = sel;

        _suppress = new ToggleSwitch { Checked = _working.Suppress, AccessibleName = I18n.T("dialog.suppress") };
        _suppress.CheckedChanged += (_, _) => { _working.Suppress = _suppress.Checked; UpdateWarn(); };
        int tw = InnerW - S(60);
        _supTitle = Lbl(I18n.T("dialog.suppress"), 10.5f, p.Text, tw, back: p.Bg);
        _supDesc = Lbl(I18n.T("dialog.suppress.desc"), 9.5f, p.TextDim, tw, back: p.Bg);

        _warn = Lbl("", 9.5f, p.Warn, InnerW, back: p.Bg);
        _error = Lbl("", 9.5f, p.Danger, InnerW, FontStyle.Bold, p.Bg);

        _cancel = new FlatButton(I18n.T("dialog.cancel"));
        _save = new FlatButton(I18n.T("dialog.save"), ButtonKind.Primary);
        _cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; };
        _save.Click += (_, _) => Confirm();

        ShowTrigger();
    }

    /// <summary>Position everything top to bottom (explicit layout; mirrored for RTL by <see cref="Placer"/>).</summary>
    void FitHeight()
    {
        int x = S(24), y = S(20);
        var place = new Placer(this, W, I18n.Rtl);
        SuspendLayout();

        y += place.Put(_h1, x, y).Height + S(8);
        place.Put(_box, x, y, InnerW, S(76)); y += S(76) + S(8);
        y += place.Put(_hint, x, y).Height + S(10);
        y += place.Put(_again, x, y).Height + S(16);
        y += place.Put(_h2, x, y).Height + S(8);
        var ds = Placer.Pref(_action);
        place.Put(_action, x, y, InnerW, ds.Height); y += ds.Height;

        bool sup = _working.Kind == TriggerKind.Combo;
        foreach (var c in new Control[] { _supTitle, _supDesc, _suppress }) c.Visible = sup;
        if (sup)
        {
            y += S(14);
            var st = Placer.Pref(_supTitle);
            var sd = Placer.Pref(_supDesc);
            var ss = Placer.Pref(_suppress);
            int h = Math.Max(st.Height + sd.Height, ss.Height);
            int ty = y + (h - st.Height - sd.Height) / 2;
            place.Put(_supTitle, x, ty, st.Width, st.Height);
            place.Put(_supDesc, x, ty + st.Height, sd.Width, sd.Height);
            place.Put(_suppress, x + InnerW - ss.Width, y + (h - ss.Height) / 2, ss.Width, ss.Height);
            y += h;
        }

        bool hasWarn = _warn.Text.Length > 0, hasError = _error.Text.Length > 0; // (Visible reads false while the form is hidden)
        _warn.Visible = hasWarn;
        if (hasWarn) { y += S(12); y += place.Put(_warn, x, y).Height; }
        _error.Visible = hasError;
        if (hasError) { y += S(8); y += place.Put(_error, x, y).Height; }

        y += S(22);
        var bs = Placer.Pref(_save);
        var cs = Placer.Pref(_cancel);
        place.Put(_save, x + InnerW - bs.Width, y, bs.Width, bs.Height);
        place.Put(_cancel, x + InnerW - bs.Width - S(8) - cs.Width, y, cs.Width, cs.Height);
        y += Math.Max(bs.Height, cs.Height) + S(20);

        ClientSize = new Size(W, y);
        ResumeLayout(false);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_engine.Capturing) return;
        if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; e.Handled = true; }
        else if (e.KeyCode == Keys.Enter && ActiveControl is not FlatButton) { Confirm(); e.Handled = true; }
        base.OnKeyDown(e);
    }

    bool HasTrigger => _working.Kind == TriggerKind.Tap ? _working.TapKeys.Count > 0 : _working.Key != 0;

    void ShowTrigger()
    {
        _box.KeyLabels = HasTrigger ? KeyNames.Parts(_working) : new List<string>();
        _box.Prefix = _working.Kind == TriggerKind.Tap ? I18n.T("trigger.tap") : null;
        _box.Placeholder = I18n.T("dialog.press");
        _box.Invalidate();
        UpdateWarn();
    }

    void UpdateWarn()
    {
        _warn.Text = WarningFor(_working);
        FitHeight();
    }

    static string WarningFor(Binding b)
    {
        if (b.Kind == TriggerKind.Tap)
        {
            var flags = b.TapKeys.Select(KeyNames.ToFlag).Aggregate(ModFlags.None, (a, f) => a | f);
            if (flags == (ModFlags.Alt | ModFlags.Shift) || flags == (ModFlags.Ctrl | ModFlags.Shift))
                return I18n.T("warn.winconflict");
        }
        else if (b.Key == 0xC0 && b.Mods == ModFlags.None && b.Suppress)
            return I18n.T("warn.grave");
        else if (b.Key == 0x20 && b.Mods == ModFlags.Win)
            return I18n.T("warn.winspace");
        return "";
    }

    void StartRecord()
    {
        if (_engine.Capturing) return;
        _error.Text = "";
        _box.Recording = true;
        _box.Invalidate();
        _engine.BeginCapture(t =>
        {
            if (IsDisposed) return;
            _box.Recording = false;
            if (t is { } trig)
            {
                _working.Kind = trig.Kind;
                _working.TapKeys = trig.TapKeys;
                _working.Mods = trig.Mods;
                _working.Key = trig.Key;
            }
            ShowTrigger();
        });
    }

    void Confirm()
    {
        if (!HasTrigger)
        {
            _error.Text = I18n.T("dialog.nokey");
            UpdateWarn();
            return;
        }
        int sel = _action.Selected;
        _working.Action = sel <= 0 ? BindingAction.Toggle : BindingAction.SetLayout;
        _working.Layout = sel <= 0 ? null : _layouts[sel - 1].Hex;
        _working.Suppress = _suppress.Checked;
        Result = _working;
        DialogResult = DialogResult.OK;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _engine.CancelCapture();
        base.OnFormClosed(e);
    }
}
