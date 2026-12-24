using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vakit;

/// Schriften, Farben und Textsatz – gleiche Maße wie im alten Programm (Entwurf 1920×1080)
static class C
{
    public static Color Rgb(uint v) => Color.FromArgb((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    public static Color A(this Color c, double a) => Color.FromArgb((byte)Math.Round(a * 255), c.R, c.G, c.B);
    public static readonly Color Bg = Rgb(0xFF06140F), Gold = Rgb(0xFFE3BF72), Gold2 = Rgb(0xFFB8903F), Text = Rgb(0xFFF4EFE4),
        Muted = Rgb(0x9EF4EFE4), Line = Rgb(0x38E3BF72), Clear = Color.FromArgb(0, 0, 0, 0);

    static readonly Dictionary<Color, Brush> Solids = new();
    public static Brush Solid(Color c)
    {
        if (Solids.TryGetValue(c, out var b)) return b;
        if (Solids.Count > 500) Solids.Clear();
        b = new SolidColorBrush(c);
        b.Freeze();
        return Solids[c] = b;
    }
    public static Pen Pen(Color c, double w) { var p = new Pen(Solid(c), w); p.Freeze(); return p; }
    public static Brush Lin(Point a, Point b, params (double o, Color c)[] s)
    {
        var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = a, EndPoint = b };
        foreach (var (o, c) in s) g.GradientStops.Add(new GradientStop(c, o));
        g.Freeze();
        return g;
    }
    public static Brush Rad(Point c, double r, params (double o, Color c)[] s)
    {
        var g = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = c, GradientOrigin = c, RadiusX = r, RadiusY = r };
        foreach (var (o, k) in s) g.GradientStops.Add(new GradientStop(k, o));
        g.Freeze();
        return g;
    }
}

sealed class Yazi
{
    readonly Typeface _t;
    readonly double _asc, _desc;
    Yazi(string fam, double asc, double desc)
    {
        _t = new Typeface(new FontFamily(new Uri("pack://application:,,,/NamazVakitleri;component/"), $"./fonts/#{fam}, ./fonts/#Amiri, Segoe UI"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        (_asc, _desc) = (asc, desc);
    }
    static readonly Dictionary<int, Yazi> M = new[] { 400, 600, 700, 800 }.ToDictionary(w => w, w => new Yazi($"Mnr{w}", 1.066, 0.3));
    public static Yazi Mnr(int w) => M[w];
    public static readonly Yazi Tab700 = new("MnrTab700", 1.066, 0.3), Tab800 = new("MnrTab800", 1.066, 0.3),
        Marcellus = new("Marcellus", 0.97412109375, 0.27978515625), Amiri = new("Amiri", 1.124, 0.634);

    // Standardhöhe 1,43 und Abstand 0,25 stammen aus dem alten Programm; Zeilenabstand wird oben und unten gleich verteilt
    public double High(double size, double h = 1.43) => R(h * size);
    double Base(double size, double h) => R(_asc * size + (h - _asc - _desc) * size / 2);
    static double R(double v) => Math.Round(v, MidpointRounding.AwayFromZero);

    static readonly CultureInfo Cu = CultureInfo.GetCultureInfo("tr-TR");
    static bool Rtl(string s) => s.Any(c => c >= 0x0600 && c <= 0x06FF);
    FormattedText F(string s, double size, Brush b, bool rtl = false) =>
        new(s, Cu, rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, _t, size, b, null, TextFormattingMode.Ideal, 1.0);

    public double Wide(string s, double size, double ls = .25)
    {
        var rtl = Rtl(s);
        return F(s, size, Brushes.White, rtl).WidthIncludingTrailingWhitespace + (rtl ? 0 : s.Length * ls);
    }

    /// Eine Zeile. x = linke Kante, bei align 0.5 = Mitte, bei 1 = rechte Kante. Gibt die Breite zurück.
    public double Draw(DrawingContext dc, string s, double size, Brush b, double x, double y, double align = 0, double ls = .25, double h = 1.43)
    {
        var rtl = Rtl(s);
        var w = Wide(s, size, ls);
        var left = x - w * align;
        var by = y + Base(size, h);
        if (ls == 0 || rtl)
        {
            var f = F(s, size, b, rtl);
            dc.DrawText(f, new Point(rtl ? left + w : left, by - f.Baseline));
            return w;
        }
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == ' ') continue;
            var f = F(s[i].ToString(), size, b);
            // Position = Breite bis einschließlich dieses Zeichens minus eigene Breite (mit Unterschneidung)
            var px = F(s[..(i + 1)], size, b).WidthIncludingTrailingWhitespace - f.WidthIncludingTrailingWhitespace;
            dc.DrawText(f, new Point(left + px + (i + .5) * ls, by - f.Baseline));
        }
        return w;
    }

    /// Zeilenumbruch an Leerzeichen (und nach Bindestrichen)
    public List<string> Wrap(string s, double size, double max)
    {
        var lines = new List<string>();
        var cur = "";
        foreach (var w in System.Text.RegularExpressions.Regex.Matches(s, @"[^\s\-–]*[\-–]?\s*").Select(m => m.Value).Where(v => v.Length > 0))
        {
            if (cur.Length > 0 && Wide((cur + w).TrimEnd(), size) > max) { lines.Add(cur.TrimEnd()); cur = ""; }
            cur += w;
        }
        if (cur.Trim().Length > 0) lines.Add(cur.TrimEnd());
        return lines;
    }
}

/// Weicher Schatten (Gauß) eines abgerundeten Rechtecks als Bild
static class Golge
{
    public static BitmapSource Make(Size px, double r, double sigma, int margin, Color col)
    {
        int w = (int)Math.Ceiling(px.Width) + 2 * margin, h = (int)Math.Ceiling(px.Height) + 2 * margin;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) dc.DrawRoundedRectangle(Brushes.Black, null, new Rect(margin, margin, px.Width, px.Height), r, r);
        var rt = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rt.Render(v);
        var p = new byte[w * h * 4];
        rt.CopyPixels(p, w * 4, 0);
        var a = new float[w * h];
        for (var i = 0; i < a.Length; i++) a[i] = p[i * 4 + 3];
        var n = (int)Math.Ceiling(sigma * 3);
        var k = Enumerable.Range(-n, 2 * n + 1).Select(i => (float)Math.Exp(-i * i / (2 * sigma * sigma))).ToArray();
        var sum = k.Sum();
        for (var i = 0; i < k.Length; i++) k[i] /= sum;
        var t = new float[w * h];
        Parallel.For(0, h, y =>
        {
            for (var x = 0; x < w; x++)
            {
                float s = 0;
                for (int i = Math.Max(-n, -x), e = Math.Min(n, w - 1 - x); i <= e; i++) s += a[y * w + x + i] * k[i + n];
                t[y * w + x] = s;
            }
        });
        Parallel.For(0, h, y =>
        {
            var row = new float[w];
            for (int i = Math.Max(-n, -y), e = Math.Min(n, h - 1 - y); i <= e; i++)
            {
                var f = k[i + n];
                var o = (y + i) * w;
                for (var x = 0; x < w; x++) row[x] += t[o + x] * f;
            }
            for (var x = 0; x < w; x++)
            {
                var al = row[x] / 255f * (col.A / 255f);
                var o = (y * w + x) * 4;
                p[o] = (byte)(col.B * al + .5f);
                p[o + 1] = (byte)(col.G * al + .5f);
                p[o + 2] = (byte)(col.R * al + .5f);
                p[o + 3] = (byte)(255 * al + .5f);
            }
        });
        var bs = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, p, w * 4);
        bs.Freeze();
        return bs;
    }
}

/// Hintergrund: Licht + langsam wanderndes Ornament-Muster, selbst zusammengerechnet (sparsam und ohne Grafikkarte)
sealed class Arka
{
    const int Ph = 4; // Zwischenschritte pro Pixel
    public readonly WriteableBitmap Bmp;
    readonly int _w, _h, _tile;
    readonly int[] _base;       // 0x00RRGGBB
    readonly ushort[] _mask;    // 0..256
    readonly byte[][] _pat;     // Deckkraft je Zwischenschritt
    readonly int[] _lut = new int[256 * 4];
    int _step = -1;
    bool _blue;

    public Arka(int w, int h, double k)
    {
        (_w, _h) = (w, h);
        _tile = Math.Max(8, (int)Math.Round(96 * k));
        Bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
        _base = new int[w * h];
        _mask = new ushort[w * h];
        Parallel.For(0, h, y =>
        {
            var v = (y + .5) / h;
            double r0 = 8 + (6 - 8) * v, g0 = 27 + (20 - 27) * v, b0 = 20 + (15 - 20) * v;
            for (var x = 0; x < w; x++)
            {
                double r = r0, g = g0, b = b0, dx = x + .5 - w / 2.0;
                // Licht von oben (Farbe → durchsichtiges Schwarz)
                var t = Math.Min(1, Math.Sqrt(dx * dx + (y + .5) * (y + .5)) / (2.2 * w / Math.Max(w, h) * Math.Min(w, h)));
                double a = 1 - t, q = 1 - t;
                r += a * (0x0F * q - r); g += a * (0x3A * q - g); b += a * (0x2B * q - b);
                // goldener Schein
                double dy = y + .5 - h * .22, d = Math.Sqrt(dx * dx + dy * dy) / (w * .75);
                if (d < 1)
                {
                    a = .16 * (1 - d); q = 1 - d;
                    r += a * (0xE3 * q - r); g += a * (0xBF * q - g); b += a * (0x72 * q - b);
                }
                _base[y * w + x] = (int)(r + .5) << 16 | (int)(g + .5) << 8 | (int)(b + .5);
                dy = y + .5 - h * .24;
                d = Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / (w * .95));
                _mask[y * w + x] = (ushort)(256 * (d < .5 ? 1 - .65 * d * 2 : .35 * (1 - (d - .5) * 2)) + .5);
            }
        });
        _pat = Enumerable.Range(0, Ph).Select(i => Pattern(i / (double)Ph)).ToArray();
        // Blaues Thema: Farbton von 1B3F8F, Helligkeit bleibt (BlendMode.color)
        for (var i = 0; i < _lut.Length; i++) _lut[i] = SetLum(0x1B / 255.0, 0x3F / 255.0, 0x8F / 255.0, i / (double)(_lut.Length - 1));
    }

    static int SetLum(double r, double g, double b, double l)
    {
        static double Lum(double r, double g, double b) => .3 * r + .59 * g + .11 * b;
        var d = l - Lum(r, g, b);
        r += d; g += d; b += d;
        double lu = Lum(r, g, b), n = Math.Min(r, Math.Min(g, b)), x = Math.Max(r, Math.Max(g, b));
        if (n < 0) { r = lu + (r - lu) * lu / (lu - n); g = lu + (g - lu) * lu / (lu - n); b = lu + (b - lu) * lu / (lu - n); }
        if (x > 1) { r = lu + (r - lu) * (1 - lu) / (x - lu); g = lu + (g - lu) * (1 - lu) / (x - lu); b = lu + (b - lu) * (1 - lu) / (x - lu); }
        static int B(double v) => (int)(Math.Clamp(v, 0, 1) * 255 + .5);
        return B(r) << 16 | B(g) << 8 | B(b);
    }

    byte[] Pattern(double shift)
    {
        var v = new DrawingVisual();
        var pen = C.Pen(Colors.White.A(.16), 1);
        var dia = Geometry.Parse("M48,14.06 L81.94,48 48,81.94 14.06,48 Z");
        using (var dc = v.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(_tile / 96.0, _tile / 96.0));
            for (var j = -1; j <= 1; j++)
                for (var i = -1; i <= 1; i++)
                {
                    dc.PushTransform(new TranslateTransform(i * 96 + shift * 96 / _tile, j * 96 + shift * 96 / _tile));
                    dc.DrawRectangle(null, pen, new Rect(24, 24, 48, 48));
                    dc.DrawGeometry(null, pen, dia);
                    dc.DrawEllipse(null, pen, new Point(48, 48), 12, 12);
                    dc.DrawLine(pen, new Point(0, 0), new Point(24, 24));
                    dc.DrawLine(pen, new Point(96, 0), new Point(72, 24));
                    dc.DrawLine(pen, new Point(0, 96), new Point(24, 72));
                    dc.DrawLine(pen, new Point(96, 96), new Point(72, 72));
                    dc.Pop();
                }
        }
        var rt = new RenderTargetBitmap(_tile, _tile, 96, 96, PixelFormats.Pbgra32);
        rt.Render(v);
        var p = new byte[_tile * _tile * 4];
        rt.CopyPixels(p, _tile * 4, 0);
        return Enumerable.Range(0, _tile * _tile).Select(i => p[i * 4 + 3]).ToArray();
    }

    /// t = Sekunden seit Start; eine Kachel in 90 s wie bisher. Gibt true zurück, wenn neu gezeichnet wurde.
    public unsafe bool Draw(double t, bool blue, int[] fore, bool changed)
    {
        var step = (int)(t / 90 * _tile * Ph) % (_tile * Ph);
        if (step == _step && blue == _blue && !changed) return false;
        (_step, _blue) = (step, blue);
        var pat = _pat[step % Ph];
        int off = step / Ph, w = _w, tile = _tile;
        Bmp.Lock();
        try
        {
            var ptr = Bmp.BackBuffer;
            var stride = Bmp.BackBufferStride;
            Parallel.For(0, _h, y =>
            {
                var o = (int*)(ptr + y * stride);
                var py = (y - off + tile) % tile * tile;
                var px = (tile - off) % tile;
                fixed (int* b = &_base[y * w])
                fixed (ushort* m = &_mask[y * w])
                fixed (byte* pr = &pat[py])
                fixed (int* lut = _lut)
                fixed (int* fo = &fore[y * w])
                    for (var x = 0; x < w; x++)
                    {
                        var c = b[x];
                        int r = c >> 16, g = c >> 8 & 255, bl = c & 255;
                        int a = pr[px];
                        if (++px == tile) px = 0;
                        if (a != 0)
                        {
                            a *= m[x]; // 0..65280
                            r += ((0xE3 - r) * a + 32640) / 65280;
                            g += ((0xBF - g) * a + 32640) / 65280;
                            bl += ((0x72 - bl) * a + 32640) / 65280;
                        }
                        c = blue ? lut[(77 * r + 151 * g + 28 * bl) * 257 >> 14] : r << 16 | g << 8 | bl;
                        // Vordergrund (Karten, Texte) darüberlegen
                        uint f = (uint)fo[x], ia = 255 - (f >> 24);
                        if (ia == 0) c = (int)f;
                        else if (ia != 255)
                        {
                            uint rb = ((uint)c & 0xFF00FF) * ia + 0x800080, gg = ((uint)c >> 8 & 0xFF) * ia + 0x80;
                            rb = (rb + (rb >> 8 & 0xFF00FF)) >> 8 & 0xFF00FF;
                            gg = (gg + (gg >> 8)) >> 8;
                            c = (int)(f + (rb | gg << 8));
                        }
                        o[x] = c & 0xFFFFFF;
                    }
            });
            Bmp.AddDirtyRect(new Int32Rect(0, 0, _w, _h));
        }
        finally { Bmp.Unlock(); }
        return true;
    }
}

/// Bild sauber verkleinern (Flächenmittel) – für das Logo
static class Kucult
{
    public static BitmapSource To(string res, double ox, double oy, double w, double h, int W, int H)
    {
        var src = new FormatConvertedBitmap(new BitmapImage(new Uri($"pack://application:,,,/NamazVakitleri;component/img/{res}.png")), PixelFormats.Pbgra32, null, 0);
        int sw = src.PixelWidth, sh = src.PixelHeight;
        var p = new byte[sw * sh * 4];
        src.CopyPixels(p, sw * 4, 0);
        var o = new byte[W * H * 4];
        for (var y = 0; y < H; y++)
            for (var x = 0; x < W; x++)
            {
                double x0 = (x - ox) / w * sw, x1 = (x + 1 - ox) / w * sw, y0 = (y - oy) / h * sh, y1 = (y + 1 - oy) / h * sh, area = (x1 - x0) * (y1 - y0);
                double a = 0, b = 0, c = 0, d = 0;
                for (var v = Math.Max(0, (int)y0); v < Math.Min(sh, y1); v++)
                    for (var u = Math.Max(0, (int)x0); u < Math.Min(sw, x1); u++)
                    {
                        var k = Math.Max(0, Math.Min(u + 1, x1) - Math.Max(u, x0)) * Math.Max(0, Math.Min(v + 1, y1) - Math.Max(v, y0));
                        var i = (v * sw + u) * 4;
                        a += p[i] * k; b += p[i + 1] * k; c += p[i + 2] * k; d += p[i + 3] * k;
                    }
                var j = (y * W + x) * 4;
                o[j] = (byte)(a / area + .5); o[j + 1] = (byte)(b / area + .5); o[j + 2] = (byte)(c / area + .5); o[j + 3] = (byte)(d / area + .5);
            }
        return BitmapSource.Create(W, H, 96, 96, PixelFormats.Pbgra32, null, o, W * 4);
    }
}
