using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NoMess;

/// <summary>
/// A CSS background: a colour, or one or more linear/radial gradient layers, parsed from text
/// as copied from webgradients.com ("background-image: linear-gradient(120deg, #f6d365 0%, #fda085 100%);"),
/// coolors.co ("background: linear-gradient(90deg, rgb(0, 255, 135) 0%, …)"), a palette URL
/// ("coolors.co/264653-2a9d8f") or a plain colour list.
/// </summary>
internal sealed class CssBackground
{
    public sealed class Layer
    {
        public bool Radial;
        public float Angle = 180;                  // linear: CSS degrees, 0 = to top, clockwise
        public PointF Center = new(0.5f, 0.5f);    // radial: fraction of the box
        public SizeF? RadiusFraction;              // radial: explicit size in % of the box
        public float? CirclePx;                    // radial: explicit circle radius in CSS px
        public bool Circle;
        public List<(Color Color, float Pos)> Stops = new();
    }

    /// <summary>Gradient layers, topmost first (CSS order).</summary>
    public List<Layer> Layers { get; } = new();
    public Color? Base { get; set; }

    public bool IsSolid => Layers.Count == 0;
    public bool IsSimpleLinear => Layers.Count == 1 && !Layers[0].Radial && Base == null;
    public Color FirstColor => Layers.Count > 0 ? Layers[^1].Stops[0].Color : Base ?? Color.Gray;

    public static CssBackground Solid(Color c) => new() { Base = c };

    public static CssBackground Linear(float angle, IEnumerable<Color> colors)
    {
        var list = colors.ToList();
        var l = new Layer { Angle = angle };
        for (int i = 0; i < list.Count; i++) l.Stops.Add((list[i], list.Count == 1 ? 0 : i / (float)(list.Count - 1)));
        var bg = new CssBackground();
        bg.Layers.Add(l);
        return bg;
    }

    // ---------- parsing ----------

    static readonly Regex GradientStart = new(@"^(-webkit-|-moz-|-o-|-ms-)?(repeating-)?(linear|radial)-gradient\s*\(", RegexOptions.IgnoreCase);
    static readonly Regex ColorToken = new(@"#[0-9a-fA-F]{8}\b|#[0-9a-fA-F]{6}\b|#[0-9a-fA-F]{3,4}\b|(rgba?|hsla?)\([^)]*\)", RegexOptions.IgnoreCase);
    static readonly Regex BareHexList = new(@"(?<![0-9a-fA-F#])[0-9a-fA-F]{6}(?:-[0-9a-fA-F]{6})+(?![0-9a-fA-F])");

    public static CssBackground? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string s = Regex.Replace(text, @"/\*.*?\*/", " ", RegexOptions.Singleline);

        // the declaration that holds the gradient (coolors puts a plain fallback colour first)
        string decl = s.Split(';').LastOrDefault(d => d.Contains("gradient(", StringComparison.OrdinalIgnoreCase)) ?? s;
        var prop = Regex.Match(decl, @"^\s*[a-zA-Z-]+\s*:(?!//)");
        string value = (prop.Success ? decl[prop.Length..] : decl).Replace("!important", "", StringComparison.OrdinalIgnoreCase).Trim();

        var bg = new CssBackground();
        if (value.Contains("gradient(", StringComparison.OrdinalIgnoreCase))
        {
            foreach (string raw in SplitTop(value, ','))
            {
                string item = raw.Trim();
                var m = GradientStart.Match(item);
                if (!m.Success) { if (TryColor(item, out var c)) bg.Base = c; continue; }
                int open = m.Length - 1;
                int close = MatchParen(item, open);
                if (close < 0) continue;
                bool legacy = m.Groups[1].Success;
                var layer = m.Groups[3].Value.Equals("radial", StringComparison.OrdinalIgnoreCase)
                    ? ParseRadial(item[(open + 1)..close])
                    : ParseLinear(item[(open + 1)..close], legacy);
                if (layer != null && layer.Stops.Count > 0) bg.Layers.Add(layer);
                string rest = item[(close + 1)..].Trim();
                if (rest.Length > 0 && TryColor(rest, out var bc)) bg.Base = bc;
            }
            if (bg.Layers.Count > 0 || bg.Base != null) return bg;
        }

        // no gradient: colours in order (one = solid, several = left-to-right gradient)
        var colors = new List<Color>();
        foreach (Match m in ColorToken.Matches(s)) if (TryColor(m.Value, out var c)) colors.Add(c);
        if (colors.Count == 0)
            foreach (Match m in BareHexList.Matches(s))
                foreach (var h in m.Value.Split('-')) if (TryColor("#" + h, out var c)) colors.Add(c);
        if (colors.Count == 0 && TryColor(value, out var named)) colors.Add(named);
        if (colors.Count == 0) return null;
        return colors.Count == 1 ? Solid(colors[0]) : Linear(90, colors);
    }

    static Layer? ParseLinear(string inner, bool legacy)
    {
        var args = SplitTop(inner, ',').Select(a => a.Trim()).Where(a => a.Length > 0).ToList();
        if (args.Count == 0) return null;
        var layer = new Layer();
        int start = 0;
        if (TryDirection(args[0], legacy, out float ang)) { layer.Angle = ang; start = 1; }
        layer.Stops = ParseStops(args.Skip(start));
        return layer;
    }

    static Layer? ParseRadial(string inner)
    {
        var args = SplitTop(inner, ',').Select(a => a.Trim()).Where(a => a.Length > 0).ToList();
        if (args.Count == 0) return null;
        var layer = new Layer { Radial = true };
        int start = 0;
        if (!StartsWithColor(args[0]))
        {
            start = 1;
            string d = args[0].ToLowerInvariant();
            string size = d, pos = "";
            int at = Regex.Match(d, @"(^|\s)at\s").Index;
            if (Regex.IsMatch(d, @"(^|\s)at\s"))
            {
                size = d[..at];
                pos = d[(d.IndexOf("at", at, StringComparison.Ordinal) + 2)..];
            }
            layer.Circle = size.Contains("circle");
            var lens = Regex.Matches(size, @"(-?[\d.]+)(px|%)").Select(m => (v: Num(m.Groups[1].Value), u: m.Groups[2].Value)).ToList();
            if (lens.Count >= 1 && lens[0].u == "px" && (layer.Circle || lens.Count == 1)) { layer.CirclePx = lens[0].v; layer.Circle = true; }
            else if (lens.Count >= 1 && lens[0].u == "%")
                layer.RadiusFraction = new SizeF(lens[0].v / 100f, (lens.Count > 1 ? lens[1].v : lens[0].v) / 100f);
            if (pos.Length > 0) layer.Center = ParsePosition(pos);
        }
        layer.Stops = ParseStops(args.Skip(start));
        return layer;
    }

    static PointF ParsePosition(string pos)
    {
        float x = 0.5f, y = 0.5f;
        var tokens = pos.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var pct = new List<float>();
        foreach (var t in tokens)
        {
            switch (t)
            {
                case "left": x = 0; break;
                case "right": x = 1; break;
                case "top": y = 0; break;
                case "bottom": y = 1; break;
                case "center": break;
                default:
                    if (t.EndsWith('%')) pct.Add(Num(t.TrimEnd('%')) / 100f);
                    break;
            }
        }
        if (pct.Count >= 1) x = pct[0];
        if (pct.Count >= 2) y = pct[1];
        return new PointF(x, y);
    }

    static bool TryDirection(string a, bool legacy, out float angle)
    {
        angle = 180;
        string s = a.ToLowerInvariant().Trim();
        var m = Regex.Match(s, @"^(-?[\d.]+)(deg|rad|grad|turn)$");
        if (m.Success)
        {
            float v = Num(m.Groups[1].Value);
            angle = m.Groups[2].Value switch { "rad" => v * 180f / MathF.PI, "grad" => v * 0.9f, "turn" => v * 360f, _ => v };
            if (legacy) angle = 90 - angle; // -webkit- angles start at east and run anticlockwise
            return true;
        }
        bool to = s.StartsWith("to ");
        if (!to && !legacy) return false;
        string words = to ? s[3..] : s;
        bool top = words.Contains("top"), bottom = words.Contains("bottom"), left = words.Contains("left"), right = words.Contains("right");
        if (!(top || bottom || left || right)) return false;
        if (!to) { (top, bottom, left, right) = (bottom, top, right, left); } // legacy names the start side
        angle = (top, bottom, left, right) switch
        {
            (true, _, false, true) => 45, (_, true, false, true) => 135, (_, true, true, _) => 225, (true, _, true, _) => 315,
            (true, _, _, _) => 0, (_, _, _, true) => 90, (_, true, _, _) => 180, _ => 270,
        };
        return true;
    }

    static bool StartsWithColor(string a)
    {
        var first = FirstToken(a);
        return TryColor(first, out _);
    }

    static string FirstToken(string a)
    {
        a = a.Trim();
        int p = a.IndexOf('(');
        int sp = a.IndexOf(' ');
        if (p > 0 && (sp < 0 || p < sp)) { int c = MatchParen(a, p); return c > 0 ? a[..(c + 1)] : a; }
        return sp < 0 ? a : a[..sp];
    }

    static List<(Color, float)> ParseStops(IEnumerable<string> args)
    {
        var raw = new List<(Color c, float? p)>();
        foreach (var a in args)
        {
            string tok = FirstToken(a);
            if (!TryColor(tok, out var c)) continue; // colour hints and unknown tokens are skipped
            var poss = Regex.Matches(a[tok.Length..], @"(-?[\d.]+)%").Select(m => Num(m.Groups[1].Value) / 100f).ToList();
            if (poss.Count == 0) raw.Add((c, null));
            foreach (var p in poss.Take(2)) raw.Add((c, p));
        }
        if (raw.Count == 0) return new();
        if (raw.Count == 1) raw.Add((raw[0].c, 1));
        // CSS fix-up: first/last default to 0/100%, positions never go backwards, gaps are spread evenly
        var pos = raw.Select(r => r.p).ToArray();
        pos[0] ??= 0;
        pos[^1] ??= Math.Max(1, pos.Where(x => x.HasValue).Max()!.Value);
        float maxSoFar = pos[0]!.Value;
        for (int i = 1; i < pos.Length; i++) if (pos[i].HasValue) { if (pos[i] < maxSoFar) pos[i] = maxSoFar; maxSoFar = pos[i]!.Value; }
        for (int i = 1; i < pos.Length; i++)
        {
            if (pos[i].HasValue) continue;
            int j = i; while (!pos[j].HasValue) j++;
            float a0 = pos[i - 1]!.Value, a1 = pos[j]!.Value;
            for (int k = i; k < j; k++) pos[k] = a0 + (a1 - a0) * (k - i + 1) / (j - i + 1);
        }
        return raw.Select((r, i) => (r.c, pos[i]!.Value)).ToList();
    }

    // ---------- colours ----------

    public static bool TryColor(string? text, out Color color)
    {
        color = Color.Empty;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string s = text.Trim().ToLowerInvariant();
        if (s.StartsWith('#'))
        {
            string h = s[1..];
            if (!Regex.IsMatch(h, "^[0-9a-f]+$")) return false;
            if (h.Length is 3 or 4) h = string.Concat(h.Select(ch => new string(ch, 2)));
            if (h.Length == 6) h += "ff";
            if (h.Length != 8) return false;
            uint v = uint.Parse(h, NumberStyles.HexNumber);
            color = Color.FromArgb((int)(v & 0xFF), (int)(v >> 24), (int)((v >> 16) & 0xFF), (int)((v >> 8) & 0xFF));
            return true;
        }
        var fn = Regex.Match(s, @"^(rgba?|hsla?)\(([^)]*)\)$");
        if (fn.Success)
        {
            var parts = Regex.Split(fn.Groups[2].Value.Replace("/", " "), @"[\s,]+").Where(p => p.Length > 0).ToArray();
            if (parts.Length < 3) return false;
            float alpha = parts.Length >= 4 ? (parts[3].EndsWith('%') ? Num(parts[3].TrimEnd('%')) / 100f : Num(parts[3])) : 1f;
            int a = (int)Math.Round(Math.Clamp(alpha, 0, 1) * 255);
            if (fn.Groups[1].Value.StartsWith("rgb"))
            {
                int ch(string p) => (int)Math.Round(Math.Clamp(p.EndsWith('%') ? Num(p.TrimEnd('%')) * 2.55f : Num(p), 0, 255));
                color = Color.FromArgb(a, ch(parts[0]), ch(parts[1]), ch(parts[2]));
            }
            else
            {
                float hue = Num(parts[0].Replace("deg", "")), sat = Num(parts[1].TrimEnd('%')) / 100f, lig = Num(parts[2].TrimEnd('%')) / 100f;
                color = Color.FromArgb(a, Hsl(hue, sat, lig));
            }
            return true;
        }
        if (s == "transparent") { color = Color.FromArgb(0, 0, 0, 0); return true; }
        if (Regex.IsMatch(s, "^[a-z]+$"))
        {
            var named = Color.FromName(s);
            if (named.IsKnownColor && !named.IsSystemColor) { color = Color.FromArgb(named.ToArgb()); return true; }
        }
        return false;
    }

    public static Color Hsl(float h, float s, float l)
    {
        h = ((h % 360) + 360) % 360 / 360f;
        float q = l < 0.5f ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
        float f(float t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            if (t < 1 / 6f) return p + (q - p) * 6 * t;
            if (t < 1 / 2f) return q;
            if (t < 2 / 3f) return p + (q - p) * (2 / 3f - t) * 6;
            return p;
        }
        int c(float v) => (int)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return Color.FromArgb(c(f(h + 1 / 3f)), c(f(h)), c(f(h - 1 / 3f)));
    }

    public static string Hex(Color c) => c.A < 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}{c.A:X2}" : $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color ColorOr(string? text, Color fallback) => TryColor(text, out var c) ? c : fallback;

    // ---------- output ----------

    /// <summary>CSS text for solid colours and single linear gradients (what the editor can change).</summary>
    public string ToCss()
    {
        if (IsSolid) return Hex(Base ?? Color.Gray);
        if (!IsSimpleLinear) return "";
        var l = Layers[0];
        string stops = string.Join(", ", l.Stops.Select(s => $"{Hex(s.Color)} {Math.Round(s.Pos * 100, 1).ToString(CultureInfo.InvariantCulture)}%"));
        return $"linear-gradient({Math.Round(l.Angle).ToString(CultureInfo.InvariantCulture)}deg, {stops})";
    }

    // ---------- painting ----------

    /// <summary>Paint into <paramref name="r"/>. <paramref name="alpha"/> (0–1) multiplies every colour; <paramref name="px"/> = device pixels per CSS px.</summary>
    public void Paint(Graphics g, RectangleF r, float alpha = 1f, float px = 1f)
    {
        if (r.Width < 1 || r.Height < 1) return;
        if (Base is { } b) using (var br = new SolidBrush(Mul(b, alpha))) g.FillRectangle(br, r);
        for (int i = Layers.Count - 1; i >= 0; i--)
        {
            var l = Layers[i];
            if (l.Stops.Count == 0) continue;
            if (l.Radial) PaintRadial(g, r, l, alpha, px); else PaintLinear(g, r, l, alpha);
        }
    }

    static Color Mul(Color c, float a) => Color.FromArgb((int)Math.Round(c.A * Math.Clamp(a, 0, 1)), c.R, c.G, c.B);

    static ColorBlend Blend(List<(Color Color, float Pos)> stops, float alpha, bool reverse)
    {
        var list = stops.Select(s => (c: Mul(s.Color, alpha), p: Math.Clamp(s.Pos, 0f, 1f))).ToList();
        if (reverse) list = list.Select(s => (s.c, p: 1 - s.p)).Reverse().ToList();
        if (list[0].p > 0) list.Insert(0, (list[0].c, 0f));
        if (list[^1].p < 1) list.Add((list[^1].c, 1f));
        for (int i = 1; i < list.Count; i++) if (list[i].p <= list[i - 1].p) list[i] = (list[i].c, Math.Min(1, list[i - 1].p + 0.0001f));
        list[0] = (list[0].c, 0f);
        list[^1] = (list[^1].c, 1f);
        return new ColorBlend(list.Count) { Colors = list.Select(x => x.c).ToArray(), Positions = list.Select(x => x.p).ToArray() };
    }

    static void PaintLinear(Graphics g, RectangleF r, Layer l, float alpha)
    {
        double a = l.Angle * Math.PI / 180;
        float sin = (float)Math.Sin(a), cos = (float)Math.Cos(a);
        float len = Math.Abs(r.Width * sin) + Math.Abs(r.Height * cos);
        var c = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2);
        var p0 = new PointF(c.X - sin * len / 2, c.Y + cos * len / 2);
        var p1 = new PointF(c.X + sin * len / 2, c.Y - cos * len / 2);
        if (len < 0.5f || p0 == p1)
        {
            using var sb = new SolidBrush(Mul(l.Stops[0].Color, alpha));
            g.FillRectangle(sb, r);
            return;
        }
        using var br = new LinearGradientBrush(p0, p1, Color.Black, Color.White)
        {
            InterpolationColors = Blend(l.Stops, alpha, false),
            WrapMode = WrapMode.TileFlipXY,
        };
        g.FillRectangle(br, r);
    }

    static void PaintRadial(Graphics g, RectangleF r, Layer l, float alpha, float px)
    {
        float cx = r.X + l.Center.X * r.Width, cy = r.Y + l.Center.Y * r.Height;
        float fx = Math.Max(l.Center.X, 1 - l.Center.X) * r.Width, fy = Math.Max(l.Center.Y, 1 - l.Center.Y) * r.Height;
        float rx, ry;
        if (l.CirclePx is { } cp) rx = ry = cp * px;
        else if (l.RadiusFraction is { } rf) { rx = rf.Width * r.Width; ry = rf.Height * r.Height; }
        else if (l.Circle) rx = ry = MathF.Sqrt(fx * fx + fy * fy);
        else { rx = fx * MathF.Sqrt(2); ry = fy * MathF.Sqrt(2); }
        rx = Math.Max(rx, 1); ry = Math.Max(ry, 1);

        // outside the ellipse CSS repeats the last colour
        using (var outer = new SolidBrush(Mul(l.Stops[^1].Color, alpha))) g.FillRectangle(outer, r);
        using var path = new GraphicsPath();
        path.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
        using var pg = new PathGradientBrush(path) { CenterPoint = new PointF(cx, cy), InterpolationColors = Blend(l.Stops, alpha, true) };
        g.FillPath(pg, path);
    }

    // ---------- helpers ----------

    static float Num(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    static int MatchParen(string s, int open)
    {
        int depth = 0;
        for (int i = open; i < s.Length; i++)
        {
            if (s[i] == '(') depth++;
            else if (s[i] == ')' && --depth == 0) return i;
        }
        return -1;
    }

    static List<string> SplitTop(string s, char sep)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '(') depth++;
            else if (s[i] == ')') depth--;
            else if (s[i] == sep && depth == 0) { parts.Add(s[start..i]); start = i + 1; }
        }
        parts.Add(s[start..]);
        return parts;
    }
}
