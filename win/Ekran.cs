using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Vakit;

/// Ein Teil des Bildes, fertig gezeichnet als Pixel (wird nur bei Änderung neu gezeichnet)
sealed class Parca
{
    readonly RenderTargetBitmap _b;
    readonly Matrix _m;
    readonly int _x, _y, _w, _h;
    readonly int[] _p;
    string _key;
    public double Opacity = 1;
    public Parca(Rect design, double s, double ox, double oy)
    {
        _x = (int)Math.Floor(design.X * s + ox);
        _y = (int)Math.Floor(design.Y * s + oy);
        _w = Math.Max(1, (int)Math.Ceiling(design.Right * s + ox - _x));
        _h = Math.Max(1, (int)Math.Ceiling(design.Bottom * s + oy - _y));
        _b = new RenderTargetBitmap(_w, _h, 96, 96, PixelFormats.Pbgra32);
        _p = new int[_w * _h];
        _m = new Matrix(s, 0, 0, s, ox - _x, oy - _y);
    }
    /// true = neu gezeichnet
    public bool Draw(string key, Action<DrawingContext> a)
    {
        if (key == _key) return false;
        _key = key;
        var d = new DrawingVisual();
        TextOptions.SetTextRenderingMode(d, TextRenderingMode.Grayscale);
        using (var dc = d.RenderOpen()) { dc.PushTransform(new MatrixTransform(_m)); a(dc); }
        _b.Clear();
        _b.Render(d);
        _b.CopyPixels(_p, _w * 4, 0);
        return true;
    }
    public void Compose(int[] dst) => Array.Copy(_p, dst, _p.Length); // unterste Ebene, ganzer Bildschirm
    /// Über das Gesamtbild legen
    public void Over(int[] dst, int W, int H)
    {
        var o = (uint)Math.Round(Opacity * 256);
        if (o == 0) return;
        System.Threading.Tasks.Parallel.For(Math.Max(0, _y), Math.Min(H, _y + _h), y =>
        {
            var r = (y - _y) * _w - _x;
            for (int x = Math.Max(0, _x), e = Math.Min(W, _x + _w); x < e; x++)
            {
                var f = (uint)_p[r + x];
                if (f == 0) continue;
                if (o != 256) f = ((f & 0xFF00FF) * o >> 8 & 0xFF00FF) | ((f >> 8 & 0xFF00FF) * o & 0xFF00FF00);
                var ia = 255 - (f >> 24);
                if (ia == 0) { dst[y * W + x] = (int)f; continue; }
                var c = (uint)dst[y * W + x];
                uint rb = (c & 0xFF00FF) * ia + 0x800080, ag = (c >> 8 & 0xFF00FF) * ia + 0x800080;
                rb = (rb + (rb >> 8 & 0xFF00FF)) >> 8 & 0xFF00FF;
                ag = ag + (ag >> 8 & 0xFF00FF) & 0xFF00FF00;
                dst[y * W + x] = (int)(f + (rb | ag));
            }
        });
    }
}

/// Die komplette Anzeige. Alle Maße im Entwurf 1920×1080, passend zum Bildschirm skaliert.
sealed class Sahne : FrameworkElement
{
    readonly VisualCollection _c;
    int _w, _h;
    double _s, _ox, _oy, _k = 1;
    Arka _arka;
    DrawingVisual _bg, _dot, _glow, _logo, _deco, _over;
    Parca _static, _count;
    int[] _fore;
    bool _dirty;
    Parca[] _cells, _daily;
    BitmapSource _shA, _shB, _shC;
    readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
    long _sec = -1;
    int _tick, _dailyCur;
    double _fade = 1;
    string _dailyKey, _overKey;
    bool _ayet = true;
    readonly double[] _op = { -1, -1, -1, -1, -1, -1 };
    double _lastT;
    public bool Frozen; // nur für den Test der Donma-Bekçisi

    public Sahne() => _c = new VisualCollection(this);
    protected override int VisualChildrenCount => _c.Count;
    protected override Visual GetVisualChild(int i) => _c[i];
    // Fläche für Mausbewegung und Doppelklick
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);

    const double CardY = 251.5, CardH = 450, NextX = 70, NextW = 784.8, DailyX = 890.8, DailyW = 959.2, CellY = 735.5, CellH = 269.5, CellW = 1670 / 6.0;
    const double HeadY = 44.5; // 43 + 4 + 66 + 2 + 34 = 149 von 150
    const double LogoY = 44 + (150 - 144.9) / 2;
    static double CellX(int i) => 70 + i * (CellW + 22);

    /// Größe in echten Pixeln, k = Windows-Skalierung
    public void Setup(int w, int h, double k)
    {
        if (w == _w && h == _h && k == _k && _arka != null || w < 50 || h < 50) return;
        (_w, _h, _k) = (w, h, k);
        _s = Math.Min(w / 1920.0, h / 1080.0);
        _ox = (w - 1920 * _s) / 2;
        _oy = (h - 1080 * _s) / 2;
        _c.Clear();
        RenderTransform = new ScaleTransform(1 / k, 1 / k);
        _arka = new Arka(w, h, k);
        Parca P(double x, double y, double pw, double ph) => new(new Rect(x, y, pw, ph), _s, _ox, _oy);
        DrawingVisual D() { var v = new DrawingVisual { Transform = new MatrixTransform(_s, 0, 0, _s, _ox, _oy) }; return v; }
        _bg = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(_bg, BitmapScalingMode.NearestNeighbor);
        using (var dc = _bg.RenderOpen()) dc.DrawImage(_arka.Bmp, new Rect(0, 0, w, h));
        _static = new Parca(new Rect(-_ox / _s, -_oy / _s, w / _s, h / _s), _s, _ox, _oy);
        _dot = D();
        _count = P(NextX, CardY, NextW, CardH);
        _glow = D();
        _logo = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(_logo, BitmapScalingMode.NearestNeighbor);
        using (var dc = _logo.RenderOpen())
        {
            // Logo aus vier Ebenen, in der Kopfzeile (150 hoch) mittig
            double lx = 70 * _s + _ox, ly = LogoY * _s + _oy, lw = 150 * _s, lh = 144.9 * _s;
            int x0 = (int)lx, y0 = (int)ly, w0 = (int)Math.Ceiling(lx + lw) - x0, h0 = (int)Math.Ceiling(ly + lh) - y0;
            foreach (var n in new[] { "arch", "book", "dome", "cres" })
                dc.DrawImage(Kucult.To($"cami_{n}", lx - x0, ly - y0, lw, lh, w0, h0), new Rect(x0, y0, w0, h0));
        }
        _fore = new int[w * h];
        _daily = new[] { P(DailyX, CardY, DailyW, CardH), P(DailyX, CardY, DailyW, CardH) };
        _cells = Enumerable.Range(0, 6).Select(i => P(CellX(i) - 80, CellY - 80, CellW + 160, CellH + 160)).ToArray();
        _deco = D();
        _over = new DrawingVisual();
        BitmapSource Sh(double sw, double sh, double r, double blur, Color c)
        {
            var sg = (blur * 0.57735 + 0.5) * _s;
            return Golge.Make(new Size(sw * _s, sh * _s), r * _s, sg, Mar(blur), c);
        }
        _shA = Sh(NextW, CardH, 36, 30, C.Rgb(0x80000000));
        _shB = Sh(DailyW, CardH, 36, 30, C.Rgb(0x80000000));
        _shC = Sh(CellW, CellH, 30, 40, C.Gold.A(.25));
        foreach (var v in new Visual[] { _bg, _dot, _glow, _logo, _deco, _over }) _c.Add(v);
        for (var i = 0; i < 6; i++) _op[i] = -1;
        _sec = -1;
        _dailyKey = _overKey = null;
        _fade = 1;
        Step(true);
    }
    int Mar(double blur) => (int)Math.Ceiling((blur * 0.57735 + 0.5) * _s * 3) + 1;

    void Shadow(DrawingContext dc, BitmapSource b, double x, double y, double blur) =>
        dc.DrawImage(b, new Rect(x - Mar(blur) / _s, y - Mar(blur) / _s, b.PixelWidth / _s, b.PixelHeight / _s));

    static void Box(DrawingContext dc, Rect r, double rad, Brush fill, Color border, double bw)
    {
        dc.DrawRoundedRectangle(fill, null, r, rad, rad);
        r.Inflate(-bw / 2, -bw / 2);
        dc.DrawRoundedRectangle(null, C.Pen(border, bw), r, rad - bw / 2, rad - bw / 2);
    }
    static void Glass(DrawingContext dc, Rect r) =>
        Box(dc, r, 36, C.Lin(r.TopLeft, r.BottomRight, (0, Colors.White.A(.09)), (1, Colors.White.A(.03))), C.Line, 1);

    /// Ein Zeitschritt (ca. 15 × pro Sekunde)
    public void Step(bool force = false)
    {
        if (_arka == null || Frozen) return;
        var t = _sw.Elapsed.TotalSeconds;
        var dt = Math.Min(.3, t - _lastT);
        _lastT = t;
        var s = Prayer.Status();
        var sec = s.Now.Ticks / TimeSpan.TicksPerSecond;
        var blue = Ramazan.DayNo(s.Berlin) != null || Ramazan.Bayram(s.Berlin) || FastInfo.Of(s) != null;
        if (sec != _sec || force)
        {
            _sec = sec;
            Ramazan.Tick();
            // Ayet und Hadis wechseln sich alle 45 Sekunden ab
            if (++_tick % 45 == 0) _ayet = !_ayet;
            Second(s);
        }
        Anim(t, dt, blue, s);
        Over();
        if (_dirty)
        {
            _static.Compose(_fore);
            _count.Over(_fore, _w, _h);
            foreach (var d in _daily) d.Over(_fore, _w, _h);
            foreach (var c in _cells) c.Over(_fore, _w, _h);
        }
        _arka.Draw(t, blue, _fore, _dirty);
        _dirty = false;
    }

    void Second(Status s)
    {
        var b = s.Berlin;
        var f = FastInfo.Of(s);
        var dual = f is { Combined: false };
        var day = Ramazan.DayNo(b);
        var bay = Ramazan.Bayram(b);
        var note = Prayer.Source switch
        {
            "diyanet" => "Vakitler: Diyanet İşleri Başkanlığı · Vilsbiburg",
            "diyanet-onceki-yil" => "Vakitler: Diyanet (geçen yılın tablosu) · 1–2 dk fark olabilir",
            _ => "Vilsbiburg için otomatik hesaplanır · Diyanet takviminden 1–2 dk farklı olabilir",
        };
        if (!Ekran.Full) note += "   ·   Esc: tam ekrandan çık · F11: tam ekran";
        _dirty |= _static.Draw($"{b:yyyyMMddHHmm}|{s.Next}|{s.NextT.Ticks}|{f?.Kind}{f?.Combined}{f?.Target.Ticks}|{day}|{bay}|{note}", dc => Static(dc, s, f, dual, day, bay, note));
        _dirty |= _count.Draw(Status.Clk(s.SecsLeft) + s.Next + dual, dc => Count(dc, s, f, dual));
        for (var i = 0; i < 6; i++)
        {
            var n = i;
            bool active = i == s.Cur && i != 1, next = i == s.Next && !s.Tomorrow;
            _dirty |= _cells[i].Draw($"{active}{next}{Prayer.Hm(s.Today[i])}", dc => Cell(dc, n, active, next, Prayer.Hm(s.Today[n])));
        }
        Daily1(b, bay);
    }

    void Static(DrawingContext dc, Status s, FastInfo f, bool dual, int? day, bool bay, string note)
    {
        var b = s.Berlin;
        // Kopfzeile
        Yazi.Amiri.Draw(dc, "بِسْمِ اللّٰهِ الرَّحْمٰنِ الرَّحِيمِ", 30, C.Solid(C.Gold), 250, HeadY);
        Yazi.Marcellus.Draw(dc, "Muslim-gemeinde Vilsbiburg e.V.", 46, C.Solid(C.Text), 250, HeadY + 47, 0, 1.2);
        var extra = bay ? "   ·   Ramazan Bayramı" : day != null ? $"   ·   Ramazan'ın {day}. günü" : "";
        Yazi.Mnr(600).Draw(dc, "Merkez Camii · Namaz Vakitleri" + extra, 24, C.Solid(C.Gold), 250, HeadY + 115);
        Yazi.Tab700.Draw(dc, $"{b:HH}:{b:mm}", 92, C.Solid(C.Text), 1850, 44, 1, 2, 1);
        Yazi.Mnr(600).Draw(dc, L.Miladi(b), 26, C.Solid(C.Text), 1850, 144, 1);
        Yazi.Mnr(400).Draw(dc, L.Hicri(b), 24, C.Solid(C.Gold), 1850, 181, 1);
        dc.DrawRectangle(C.Lin(new(70, 0), new(1850, 0), (0, C.Clear), (.5, C.Gold), (1, C.Clear)), null, new Rect(70, 216, 1780, 1.5));
        // Karten
        Shadow(dc, _shA, NextX, CardY + 14, 30);
        Shadow(dc, _shB, DailyX, CardY + 14, 30);
        Glass(dc, new Rect(NextX, CardY, NextW, CardH));
        Glass(dc, new Rect(DailyX, CardY, DailyW, CardH));
        // Nächstes Gebet
        var cx = NextX + NextW / 2;
        var y = NextTop(dual);
        var kick = f is { Combined: true } ? f.Kind == "iftar" ? "İFTAR VAKTİ" : "SAHUR · İMSAK VAKTİ" : "SIRADAKİ VAKİT";
        var kw = Yazi.Mnr(700).Wide(kick, 30, 6);
        var left = cx - (30 + 14 + kw) / 2;
        _dotAt = new Point(left + 15, y + 21.5);
        Yazi.Mnr(700).Draw(dc, kick, 30, C.Solid(C.Gold), left + 44, y, 0, 6);
        y += 43 + (dual ? 8 : 14);
        double ms = dual ? 52 : 60;
        Yazi.Marcellus.Draw(dc, $"{L.Tr[s.Next]}{(s.Tomorrow ? " · yarın" : "")}  ·  {Prayer.Hm(s.NextT)}", ms, C.Solid(C.Text), cx, y, .5);
        y += Yazi.Marcellus.High(ms) + 2;
        double a = dual ? 30 : 36, d = dual ? 24 : 28, rh = Yazi.Amiri.High(a);
        double w1 = Yazi.Amiri.Wide(L.Ar[s.Next], a), w2 = Yazi.Mnr(400).Wide("   ·   ", 26), w3 = Yazi.Mnr(600).Wide(L.De[s.Next], d);
        var x = cx - (w1 + w2 + w3) / 2;
        Yazi.Amiri.Draw(dc, L.Ar[s.Next], a, C.Solid(C.Gold), x, y);
        Yazi.Mnr(400).Draw(dc, "   ·   ", 26, C.Solid(C.Muted), x + w1, y + (rh - Yazi.Mnr(400).High(26)) / 2);
        Yazi.Mnr(600).Draw(dc, L.De[s.Next], d, C.Solid(C.Muted), x + w1 + w2, y + (rh - Yazi.Mnr(600).High(d)) / 2);
        y += rh + Yazi.Tab700.High(dual ? 104 : 140, 1.05);
        if (!dual) Yazi.Mnr(600).Draw(dc, "kaldı", 28, C.Solid(C.Muted), cx, y, .5);
        else
        {
            y += 8;
            dc.DrawRectangle(C.Lin(new(NextX + 41, 0), new(NextX + NextW - 41, 0), (0, C.Clear), (.5, C.Gold), (1, C.Clear)), null, new Rect(NextX + 41, y, NextW - 82, 1.5));
            y += 11.5;
            var (t1, t2, r) = DualText(f, s, cx);
            var top = y + (69 - 68) / 2.0;
            Yazi.Mnr(800).Draw(dc, t1, 26, C.Solid(C.Gold), r, top, 1, 4);
            Yazi.Mnr(600).Draw(dc, t2, 22, C.Solid(C.Muted), r, top + 37, 1);
        }
        Yazi.Mnr(400).Draw(dc, note, 19, C.Solid(C.Muted), 960, 1023, .5);
        Yazi.Mnr(600).Draw(dc, $"v{Surum.AppVersion}", 17, C.Solid(C.Text.A(.75)), 1894, 1068 - Yazi.Mnr(600).High(17), 1);
    }
    Point _dotAt;

    static double NextTop(bool dual) => CardY + CardH / 2 - (dual
        ? 43 + 8 + Yazi.Marcellus.High(52) + 2 + Yazi.Amiri.High(30) + Yazi.Tab700.High(104, 1.05) + 8 + 1.5 + 10 + Yazi.Tab700.High(66, 1.05)
        : 43 + 14 + Yazi.Marcellus.High(60) + 2 + Yazi.Amiri.High(36) + Yazi.Tab700.High(140, 1.05) + Yazi.Mnr(600).High(28)) / 2;

    static (string, string, double) DualText(FastInfo f, Status s, double cx)
    {
        var ift = f.Kind == "iftar";
        string t1 = ift ? "İFTARA KALAN" : "SAHURA KALAN", t2 = $"{(ift ? "Akşam" : "İmsak")} · {Prayer.Hm(f.Target)}";
        var w = Math.Max(Yazi.Mnr(800).Wide(t1, 26, 4), Yazi.Mnr(600).Wide(t2, 22));
        var big = Yazi.Tab700.Wide(Status.Clk(Status.Secs(f.Target, s.Now)), 66, 4);
        return (t1, t2, cx - (w + 26 + big) / 2 + w);
    }

    static void Big(DrawingContext dc, string t, double size, double x, double y, double align)
    {
        var h = Yazi.Tab700.High(size, 1.05);
        Yazi.Tab700.Draw(dc, t, size, C.Lin(new(0, y), new(0, y + h), (0, Colors.White), (.5, Colors.White), (1, C.Gold)), x, y, align, 4, 1.05);
    }

    void Count(DrawingContext dc, Status s, FastInfo f, bool dual)
    {
        var cx = NextX + NextW / 2;
        var y = NextTop(dual) + 43 + (dual ? 8 + Yazi.Marcellus.High(52) + 2 + Yazi.Amiri.High(30) : 14 + Yazi.Marcellus.High(60) + 2 + Yazi.Amiri.High(36));
        Big(dc, Status.Clk(s.SecsLeft), dual ? 104 : 140, cx, y, .5);
        if (!dual) return;
        y += Yazi.Tab700.High(104, 1.05) + 19.5;
        Big(dc, Status.Clk(Status.Secs(f.Target, s.Now)), 66, DualText(f, s, cx).Item3 + 26, y, 0);
    }

    void Cell(DrawingContext dc, int i, bool active, bool next, string time)
    {
        var r = new Rect(CellX(i), CellY, CellW, CellH);
        if (active) Shadow(dc, _shC, r.X, r.Y, 40);
        Box(dc, r, 30, active
                ? C.Lin(new(0, r.Top), new(0, r.Bottom), (0, C.Gold.A(.30)), (1, C.Gold.A(.08)))
                : C.Lin(r.TopLeft, r.BottomRight, (0, Colors.White.A(.08)), (1, Colors.White.A(.02))),
            active ? C.Gold : next ? C.Gold.A(.55) : C.Line, active ? 3 : 1.5);
        double cx = r.X + r.Width / 2, y = r.Y + (r.Height - (43 + 46 + 30 + 4 + 82)) / 2;
        Yazi.Amiri.Draw(dc, L.Ar[i], 36, C.Solid(C.Gold.A(active ? 1 : .85)), cx, y, .5, .25, 1.2);
        Yazi.Mnr(800).Draw(dc, L.Tr[i], 40, C.Solid(active ? C.Gold : C.Text), cx, y + 43, .5, .25, 1.15);
        Yazi.Mnr(600).Draw(dc, L.De[i], 23, C.Solid(C.Muted), cx, y + 89, .5, .25, 1.3);
        Yazi.Tab800.Draw(dc, time, 78, C.Solid(C.Text), cx, y + 123, .5, .25, 1.05);
    }

    // ---------- Ayet / Hadis / Bayram ----------
    void Daily1(DateTime b, bool bay)
    {
        var it = bay ? null : _ayet ? Daily.Ayet(b) ?? Daily.Hadis(b) : Daily.Hadis(b) ?? Daily.Ayet(b);
        var key = bay ? "bayram" : $"{_ayet}{it?.Src}{it?.Tr}";
        if (key == _dailyKey) return;
        var first = _dailyKey == null;
        _dailyKey = key;
        _dailyCur = 1 - _dailyCur;
        _daily[_dailyCur].Draw(key, dc => { if (bay) BayramText(dc); else if (it != null) DailyText(dc, it); });
        _fade = first || bay ? 1 : 0;
        _daily[_dailyCur].Opacity = _fade;
        _daily[1 - _dailyCur].Opacity = 1 - _fade;
        _dirty = true;
    }

    void BayramText(DrawingContext dc)
    {
        double cx = DailyX + DailyW / 2, h1 = Yazi.Amiri.High(84, 1.3), h2 = Yazi.Marcellus.High(64), h3 = Yazi.Mnr(600).High(30);
        var y = CardY + (CardH - (h1 + 10 + h2 + h2 + 18 + h3)) / 2;
        Yazi.Amiri.Draw(dc, "عِيدٌ مُبَارَكٌ", 84, C.Solid(C.Gold), cx, y, .5, 0, 1.3);
        Yazi.Marcellus.Draw(dc, "Ramazan Bayramınız", 64, C.Solid(C.Text), cx, y += h1 + 10, .5);
        Yazi.Marcellus.Draw(dc, "Mübarek Olsun", 64, C.Solid(C.Gold), cx, y += h2, .5);
        Yazi.Mnr(600).Draw(dc, "Gesegnetes Ramadanfest", 30, C.Solid(C.Muted), cx, y + h2 + 18, .5);
    }

    void DailyText(DrawingContext dc, DailyItem it)
    {
        const double pw = DailyW - 88 - 2, ph = CardH - 56 - 2;
        var ar = it.Ar.Length == 0 ? new() : Yazi.Amiri.Wrap(it.Ar, 42, pw);
        var tr = it.Tr.Length == 0 ? new() : Yazi.Mnr(400).Wrap(it.Tr, 31, pw);
        var src = Yazi.Mnr(600).Wrap(it.Src, 23, pw);
        double lk = Yazi.Mnr(700).High(28), la = Yazi.Amiri.High(42, 1.65), lt = Yazi.Mnr(400).High(31, 1.45), ls = Yazi.Mnr(600).High(23);
        var h = lk + (ar.Count > 0 ? 22 + ar.Count * la : 0) + (tr.Count > 0 ? 18 + tr.Count * lt : 0) + 16 + src.Count * ls;
        var k = Math.Min(1, ph / h);
        // Mitte der Innenfläche (oben 30, unten 26 Abstand)
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, DailyX + 45 + pw / 2, CardY + 31 + ph / 2 - h * k / 2));
        var kick = _ayet ? "GÜNÜN AYETİ" : "GÜNÜN HADİSİ";
        double kw = Yazi.Mnr(700).Wide(kick, 28, 5), y = 0;
        Yazi.Mnr(700).Draw(dc, kick, 28, C.Solid(C.Gold), 0, 0, .5, 5);
        foreach (var x in new[] { -kw / 2 - 68, kw / 2 + 18 }) dc.DrawRectangle(C.Solid(C.Gold.A(.5)), null, new Rect(x, lk / 2 - 1, 50, 2));
        y += lk;
        if (ar.Count > 0) y += 22;
        foreach (var l in ar) { Yazi.Amiri.Draw(dc, l, 42, C.Solid(C.Gold), 0, y, .5, 0, 1.65); y += la; }
        if (tr.Count > 0) y += 18;
        foreach (var l in tr) { Yazi.Mnr(400).Draw(dc, l, 31, C.Solid(C.Text.A(.9)), 0, y, .5, .25, 1.45); y += lt; }
        y += 16;
        foreach (var l in src) { Yazi.Mnr(600).Draw(dc, l, 23, C.Solid(C.Muted), 0, y, .5); y += ls; }
        dc.Pop();
    }

    // ---------- Bewegung ----------
    static double Ease(double x)
    {
        // Cubic(0.25, 0.1, 0.25, 1)
        double lo = 0, hi = 1, t = x;
        for (var i = 0; i < 20; i++)
        {
            t = (lo + hi) / 2;
            var bx = 3 * .25 * t * (1 - t) * (1 - t) + 3 * .25 * t * t * (1 - t) + t * t * t;
            if (bx < x) lo = t; else hi = t;
        }
        return 3 * .1 * t * (1 - t) * (1 - t) + 3 * t * t * (1 - t) + t * t * t;
    }

    void Anim(double t, double dt, bool blue, Status s)
    {
        var p = t / 2 % 1;
        using (var dc = _dot.RenderOpen())
        {
            dc.DrawEllipse(C.Solid(C.Gold.A(.7 * (1 - p))), null, _dotAt, 6 + p * 10.2, 6 + p * 10.2);
            dc.DrawEllipse(C.Solid(C.Gold), null, _dotAt, 6, 6);
        }
        var q = t / 2 % 2;
        var g = new Point(70 + 150 * .51, LogoY + 150 * .255);
        using (var dc = _glow.RenderOpen())
            dc.DrawEllipse(C.Rad(g, 24, (0, C.Gold.A(.45 * (.35 + .65 * Ease(q > 1 ? 2 - q : q)))), (1, C.Clear)), null, g, 24, 24);
        if (_fade < 1)
        {
            _fade = Math.Min(1, _fade + dt / .9);
            _daily[_dailyCur].Opacity = _fade;
            _daily[1 - _dailyCur].Opacity = 1 - _fade;
            _dirty = true;
        }
        for (var i = 0; i < 6; i++)
        {
            var o = i < s.Cur || i == s.Cur && i == 1 ? .45 : 1;
            if (_op[i] == o) continue;
            _op[i] = _op[i] < 0 ? o : _op[i] < o ? Math.Min(o, _op[i] + dt * .55 / .6) : Math.Max(o, _op[i] - dt * .55 / .6);
            _cells[i].Opacity = _op[i];
            _dirty = true;
        }
        using (var dc = _deco.RenderOpen()) if (blue) Sus.Draw(dc, t / 12 % 1);
    }

    void Over()
    {
        string u = Updater.Status, n = Rep.Notice;
        var key = $"{u}|{n}";
        if (key == _overKey) return;
        _overKey = key;
        using var dc = _over.RenderOpen();
        dc.PushTransform(new ScaleTransform(_k, _k));
        double w = _w / _k, h = _h / _k;
        if (n != null)
        {
            var f = Yazi.Mnr(700);
            double tw = f.Wide(n, 22) + 58, th = f.High(22) + 30;
            Box(dc, new Rect((w - tw) / 2, h - 40 - th, tw, th), Math.Min(40, th / 2), C.Solid(C.Bg.A(.95)), C.Gold, 1);
            f.Draw(dc, n, 22, C.Solid(C.Gold), w / 2, h - 40 - th + 15, .5);
        }
        if (u != null)
        {
            dc.DrawRectangle(C.Solid(C.Bg.A(.92)), null, new Rect(0, 0, w, h));
            Yazi.Mnr(600).Draw(dc, u, 28, C.Solid(C.Text), w / 2, h / 2 - Yazi.Mnr(600).High(28) / 2, .5);
        }
    }
}

/// Ramazan-Schmuck: hängende Kandile (Laternen), Hilal und funkelnde Sterne.
static class Sus
{
    static readonly double[][] Lanterns = { new[] { 1090, 30, .78, 0 }, new[] { 1175, 78, 1, .33 }, new[] { 1260, 18, .7, .66 }, new[] { 1345, 58, .88, .15 }, new[] { 1430, 26, .66, .5 } };
    static readonly double[][] Stars = {
        new[] { 610, 26, 3.2 }, new[] { 700, 60, 2.2 }, new[] { 790, 18, 2.6 }, new[] { 880, 48, 3.4 }, new[] { 960, 14, 2.0 },
        new[] { 1560, 22, 2.4 }, new[] { 1640, 14, 3.0 }, new[] { 1700, 28, 2.2 }, new[] { 1770, 12, 2.8 }, new[] { 1850, 26, 2.0 },
        new[] { 40, 24, 2.4 }, new[] { 300, 18, 2.8 }, new[] { 420, 50, 2.0 }, new[] { 520, 14, 2.4 } };
    static readonly Color Light = C.Rgb(0xFFF7DFA0);
    static Geometry G(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }
    static readonly Geometry Dome = G("M-18,26 Q-16,10 0,8 Q16,10 18,26 Z"), Body = G("M-16,30 L16,30 26,58 16,86 -16,86 -26,58 Z"), Tip = G("M-10,91 L10,91 0,108 Z"), Star8 = MakeStar();
    static readonly Brush GoldP = C.Lin(new(-30, 0), new(30, 0), (0, C.Gold2), (.5, Light), (1, C.Gold2));
    static Geometry MakeStar()
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
            for (var i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4 - Math.PI / 2, r = i % 2 == 0 ? 1 : .32;
                var p = new Point(Math.Cos(a) * r, Math.Sin(a) * r);
                if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, false, false);
            }
        g.Freeze();
        return g;
    }

    static void Star(DrawingContext dc, double x, double y, double r, Color c)
    {
        dc.DrawEllipse(C.Solid(c.A(c.A / 255.0 * .18)), null, new Point(x, y), r * 1.6, r * 1.6);
        dc.PushTransform(new MatrixTransform(r, 0, 0, r, x, y));
        dc.DrawGeometry(C.Solid(c), null, Star8);
        dc.Pop();
    }

    public static void Draw(DrawingContext dc, double t)
    {
        for (var i = 0; i < Stars.Length; i++)
        {
            var tw = .35 + .65 * (.5 + .5 * Math.Sin((t + i * .137) * 4 * Math.PI));
            Star(dc, Stars[i][0], Stars[i][1], Stars[i][2] * 2.2, C.Gold.A(.85 * tw));
        }
        // Hilal
        var c = new Point(1515, 92);
        dc.DrawEllipse(C.Rad(c, 72, (0, C.Gold.A(.35)), (1, C.Gold.A(0))), null, c, 72, 72);
        dc.DrawGeometry(C.Lin(new(1485, 62), new(1545, 122), (0, Light), (.5, C.Gold), (1, C.Gold2)), null, Moon);
        Star(dc, 1515 + 18.6, 92 - 1.5, 10.2, Light);
        foreach (var l in Lanterns) Lantern(dc, l[0], l[1], l[2], l[3], t);
    }
    static readonly Geometry Moon = MakeMoon();
    static Geometry MakeMoon()
    {
        var g = Geometry.Combine(new EllipseGeometry(new Point(1515, 92), 30, 30), new EllipseGeometry(new Point(1515 + 12.6, 92 - 5.4), 25.8, 25.8), GeometryCombineMode.Exclude, null, .02, ToleranceType.Absolute);
        g.Freeze();
        return g;
    }

    static void Lantern(DrawingContext dc, double x, double cord, double k, double phase, double t)
    {
        var swing = Math.Sin((t + phase) * 2 * Math.PI) * .045; // ~2,5°
        var fl = .75 + .25 * (.5 + .5 * Math.Sin((t * 5 + phase * 7) * 2 * Math.PI));
        dc.PushTransform(new TranslateTransform(x, 0));
        dc.PushTransform(new RotateTransform(swing * 180 / Math.PI));
        dc.DrawLine(C.Pen(C.Gold.A(.7), 1.6), new(0, 0), new(0, cord));
        dc.PushTransform(new TranslateTransform(0, cord));
        dc.PushTransform(new ScaleTransform(k, k));
        dc.DrawEllipse(null, C.Pen(C.Gold, 2), new(0, 4), 4, 4);
        dc.DrawGeometry(GoldP, null, Dome);
        dc.DrawRectangle(GoldP, null, new Rect(-22, 25, 44, 5));
        // Glaskörper mit warmem Licht
        var m = new Point(0, 58);
        var warm = C.Rgb(0xFFFFC766);
        dc.DrawEllipse(C.Rad(m, 58, (0, warm.A(.32 * fl)), (1, warm.A(0))), null, m, 58, 58);
        byte Mix(int a, int b) => (byte)Math.Round(a + (b - a) * (1 - fl));
        var core = Color.FromRgb(255, Mix(0xE6, 0xB3), Mix(0xA8, 0x47));
        dc.DrawGeometry(C.Rad(m, 26, (0, core), (.55, C.Rgb(0xFFE08A2E).A(.85)), (1, C.Rgb(0xFF7A3E12).A(.9))), C.Pen(C.Gold, 2.4), Body);
        var thin = C.Pen(C.Gold, 1.4);
        dc.DrawLine(thin, new(0, 30), new(0, 86));
        dc.DrawLine(thin, new(-26, 58), new(26, 58));
        dc.DrawRectangle(GoldP, null, new Rect(-18, 86, 36, 5));
        dc.DrawGeometry(GoldP, null, Tip);
        dc.DrawEllipse(C.Solid(C.Gold), null, new(0, 111), 3, 3);
        for (var i = 0; i < 4; i++) dc.Pop();
    }
}

/// Fenster: immer Vollbild (Moschee-Bildschirm). Esc = Vollbild verlassen.
sealed class Ekran : Window
{
    public static volatile bool Full = true;
    public static Ekran Win;
    readonly Sahne _s = new();
    readonly DispatcherTimer _anim, _guard, _mouse;
    HwndSource _src;

    public Ekran(string[] args)
    {
        Win = this;
        Title = "Namaz Vakitleri";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = C.Solid(C.Bg);
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/NamazVakitleri;component/img/cami_logo.png"));
        (Left, Top, Width, Height) = (0, 0, 1280, 720);
        Content = _s;
        Full = !args.Contains("--nofull");
        SourceInitialized += (_, _) => Init();
        SizeChanged += (_, _) => Fit();
        DpiChanged += (_, _) => Fit();
        Closing += (_, e) => { e.Cancel = true; SetFull(true); }; // Nicht beenden – der Bildschirm soll weiterlaufen
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) SetFull(false);
            else if (e.Key == Key.F11) SetFull(!Full);
        };
        MouseDoubleClick += (_, _) => SetFull(!Full);
        _mouse = new() { Interval = TimeSpan.FromSeconds(3) };
        _mouse.Tick += (_, _) => { _mouse.Stop(); Cursor = Cursors.None; };
        var last = new Point(-1, -1);
        MouseMove += (_, e) => { var p = e.GetPosition(this); if (p == last) return; last = p; Cursor = Cursors.Arrow; _mouse.Stop(); _mouse.Start(); };
        _mouse.Start();
        _anim = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(60) };
        _anim.Tick += (_, _) => { _s.Step(); Olay.Frame(); };
        _anim.Start();
        _guard = new() { Interval = TimeSpan.FromSeconds(5) };
        _guard.Tick += (_, _) => Guard();
        _guard.Start();
        // Beim Start einmalig nach vorne holen: nach einem Neustart liegt sonst kurz die Taskleiste davor
        var n = 0;
        var front = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        front.Tick += (_, _) =>
        {
            if (++n >= 5) front.Stop();
            if (!Full || !Prefs.Front) return;
            if (n == 1) Native.SetForegroundWindow(Native.Hwnd);
            if (Native.FindCover() != null) Native.Raise();
        };
        front.Start();
        // Test der Donma-Bekçisi: nach 20 s absichtlich einfrieren (nur das Bild bzw. das ganze Fenster)
        var hang = args.Contains("--asili-test");
        if (hang || args.Contains("--donma-test"))
        {
            var f = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            f.Tick += (_, _) => { f.Stop(); _s.Frozen = true; Rep.Log("Test: görüntü bilerek donduruldu"); if (hang) System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite); };
            f.Start();
        }
    }

    void Init()
    {
        Native.Hwnd = new WindowInteropHelper(this).Handle;
        _src = HwndSource.FromHwnd(Native.Hwnd);
        _src.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
        _src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool done) =>
        {
            Olay.Message(msg, w, l);
            if (msg == 0x007E) Dispatcher.BeginInvoke(Place);
            return IntPtr.Zero;
        });
        var g = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); // Bildschirm an/aus laut Windows
        Native.RegisterPowerSettingNotification(Native.Hwnd, ref g, 0);
        Place();
    }

    /// Fenster in echten Pixeln über den ganzen Bildschirm legen (bzw. als kleines Fenster mittig)
    void Place()
    {
        int sw = Native.GetSystemMetrics(0), sh = Native.GetSystemMetrics(1);
        var z = new IntPtr(Full && Prefs.Front ? -1 : -2);
        if (Full) Native.SetWindowPos(Native.Hwnd, z, 0, 0, sw, sh, 0x0010);
        else
        {
            var k = _src.CompositionTarget.TransformToDevice.M11;
            int w = Math.Min(sw, (int)(1280 * k)), h = Math.Min(sh, (int)(720 * k));
            Native.SetWindowPos(Native.Hwnd, z, (sw - w) / 2, (sh - h) / 2, w, h, 0x0010);
        }
        Fit();
    }

    void Fit()
    {
        if (_src?.CompositionTarget == null) return;
        var m = _src.CompositionTarget.TransformToDevice;
        _s.Setup((int)Math.Round(ActualWidth * m.M11), (int)Math.Round(ActualHeight * m.M22), m.M11);
    }

    public void SetFull(bool v)
    {
        Full = v;
        if (WindowState != WindowState.Normal) WindowState = WindowState.Normal;
        if (!IsVisible) Show();
        Place();
        Activate();
    }

    public void ApplyFront() => Place();

    /// Neu zeichnen und nach vorne holen (Donma-Bekçisi, aus anderem Thread)
    public static void Refresh() => Win?.Dispatcher.BeginInvoke(() =>
    {
        Win._s.InvalidateVisual();
        Win.InvalidateVisual();
        Win._anim.Stop();
        Win._anim.Start();
        Native.RedrawWindow(Native.Hwnd, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100);
        if (Prefs.Front) Native.Raise();
    });

    // ---------- Alle 5 s nachsehen (nur lesen); eingegriffen wird nur, wenn wirklich etwas davor liegt ----------
    int _seen, _tries;
    IntPtr _seenH;
    DateTime _pause;
    void Guard()
    {
        try
        {
            if (!Full) { if (Native.IdleSeconds() >= 600) SetFull(true); return; }
            if (!Prefs.Front) return;
            if (WindowState == WindowState.Minimized || Native.IsIconic(Native.Hwnd)) { Rep.Event("Pencere küçültülmüştü, geri açıldı"); WindowState = WindowState.Normal; Place(); }
            if (!IsVisible) { Rep.Event("Pencere gizliydi, geri açıldı"); Show(); }
            if (!Native.IsTopmost()) { Rep.Event("„Hep önde“ kapanmıştı, tekrar açıldı"); Native.Raise(); }
            var c = Native.FindCover();
            if (c == null) { _seen = 0; return; }
            if (c.Hwnd != _seenH) { _seenH = c.Hwnd; _seen = _tries = 0; Rep.Event($"Öne pencere geçti: {c}"); }
            // Zwei Mal hintereinander gesehen und niemand arbeitet gerade am PC
            if (++_seen < 2 || Native.IdleSeconds() < 15 || DateTime.Now < _pause) return;
            // Drängt sich dasselbe Fenster immer wieder vor, nicht dagegen anflackern
            if (++_tries > 3) { _tries = 0; _pause = DateTime.Now.AddMinutes(10); Rep.Event($"{c} sürekli öne geçiyor, 10 dakika beklenecek"); return; }
            Native.Raise();
            _seen = 0;
            Rep.Log("Vakitler tekrar öne alındı");
        }
        catch (Exception e) { Rep.Error(e); }
    }

    /// Bild in Full-HD als Datei (nur zum Prüfen beim Bauen)
    public static void RenderFile(string path)
    {
        var s = new Sahne();
        s.Setup(1920, 1080, 1);
        s.Measure(new Size(1920, 1080));
        s.Arrange(new Rect(0, 0, 1920, 1080));
        s.Step(true);
        var b = new RenderTargetBitmap(1920, 1080, 96, 96, PixelFormats.Pbgra32);
        b.Render(s);
        var e = new PngBitmapEncoder();
        e.Frames.Add(BitmapFrame.Create(b));
        using var f = File.Create(path);
        e.Save(f);
    }
}
