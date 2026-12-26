using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Vakit;

/// Liest den Bildschirm aus, so wie Windows ihn zeichnet: verkleinert (480×270) oder in anderer Größe.
sealed class Kamera : IDisposable
{
    public const int W = 480, H = 270;
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc, int m);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, byte[] bi, uint u, out IntPtr bits, IntPtr s, uint o);
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, uint rop);

    readonly IntPtr _screen, _mem, _bmp, _old, _bits;
    readonly int _w, _h, _satir;
    public Kamera(int w = W, int h = H)
    {
        (_w, _h, _satir) = (w, h, (w * 3 + 3) & ~3);
        _screen = GetDC(IntPtr.Zero);
        _mem = CreateCompatibleDC(_screen);
        var bi = new byte[40];
        BitConverter.GetBytes(40).CopyTo(bi, 0);
        BitConverter.GetBytes(w).CopyTo(bi, 4);
        BitConverter.GetBytes(-h).CopyTo(bi, 8);
        bi[12] = 1;
        bi[14] = 24;
        _bmp = CreateDIBSection(_mem, bi, 0, out _bits, IntPtr.Zero, 0);
        if (_screen == IntPtr.Zero || _mem == IntPtr.Zero || _bmp == IntPtr.Zero) throw new InvalidOperationException("Ekran okunamadı");
        _old = SelectObject(_mem, _bmp);
        SetStretchBltMode(_mem, 3);
    }
    public byte[] Bild()
    {
        if (!StretchBlt(_mem, 0, 0, _w, _h, _screen, 0, 0, Native.GetSystemMetrics(0), Native.GetSystemMetrics(1), 0x00CC0020)) return null;
        GdiFlush();
        var b = new byte[_satir * _h];
        Marshal.Copy(_bits, b, 0, b.Length);
        return b;
    }

    /// Ein einzelnes, scharfes Bild in voller Bildschirmgröße (PNG)
    public static (byte[] png, int w, int h) Foto()
    {
        int w = Native.GetSystemMetrics(0), h = Native.GetSystemMetrics(1);
        using var k = new Kamera(w, h);
        var b = k.Bild() ?? throw new InvalidOperationException("Ekran okunamadı");
        var e = new PngBitmapEncoder();
        e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, b, k._satir)));
        using var ms = new MemoryStream();
        e.Save(ms);
        return (ms.ToArray(), w, h);
    }
    public void Dispose()
    {
        if (_mem != IntPtr.Zero) { SelectObject(_mem, _old); DeleteObject(_bmp); DeleteDC(_mem); }
        if (_screen != IntPtr.Zero) ReleaseDC(IntPtr.Zero, _screen);
    }
}

/// Nimmt bei jedem Vakit-Wechsel 10 Sekunden auf (5 s davor, 5 s danach), sucht selbst nach
/// Flackern und Standbild und behält nur die letzten Aufnahmen.
static class Kayit
{
    const int Fps = 15, Secs = 10, Bw = 20, Bh = 18, Cols = Kamera.W / Bw, Rows = Kamera.H / Bh;
    public static volatile bool Active;
    static DateTime _done;
    static System.Threading.Timer _t, _r;
    static int _asking;
    static bool _force;

    public static void Start(string[] args)
    {
        _force = args.Contains("--kayit-gonder");
        var test = args.Contains("--istek-test");
        _t = new System.Threading.Timer(_ => Tick(), null, 500, 500);
        if (!Rep.Enabled && !test) return;
        var pc = test ? "TEST" : Rep.Device;
        _r = new System.Threading.Timer(_ => _ = Istek(pc), null, test ? 5000 : 45000, test ? 10000 : 60000);
    }

    static void Tick()
    {
        try
        {
            var s = Prayer.Status();
            if (s.SecsLeft == 15) Olay.Peak = 0;
            if (Active || s.SecsLeft > 5 || s.SecsLeft < 1 || _done == s.NextT) return;
            _done = s.NextT;
            if (Ekran.Full) _ = Run(s.NextKey, s.NextT, 0);
        }
        catch { }
    }

    /// Anfragen aus dem Protokoll-Repo: Aufnahme, Foto oder Neustart
    static async Task Istek(string pc)
    {
        // Kurz vor einem Vakit nicht: die automatische Aufnahme hat Vorrang
        if (Active || Prayer.Status().SecsLeft < 120 || Interlocked.Exchange(ref _asking, 1) == 1) return;
        try
        {
            var (rec, pic, res) = await Rep.Requests(pc);
            if (res > 0)
            {
                Rep.Log($"Yeniden açma isteği alındı: #{res}");
                Prefs.Set("res_wait", res);
                Program.Restart("Uzaktan yeniden açma isteği");
            }
            else if (pic > 0)
            {
                Rep.Log($"Resim isteği alındı: #{pic}");
                await Rep.Answer(pic, Ekran.Full ? await Foto() : "Resim çekilmedi: program tam ekranda değil.");
            }
            else if (rec > 0)
            {
                Rep.Log($"Kayıt isteği alındı: #{rec}");
                if (Ekran.Full) await Run("istek", Prayer.NowUtc, rec);
                else await Rep.Answer(rec, "Kayıt yapılmadı: program tam ekranda değil.");
            }
        }
        catch (Exception e) { Rep.Log($"İstek hatası: {e.Message}"); }
        finally { _asking = 0; }
    }

    static async Task<string> Foto()
    {
        try
        {
            var at = Prayer.NowBerlin;
            var (png, w, h) = await Task.Factory.StartNew(() =>
            {
                try { return Kamera.Foto(); }
                finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            return $"{w}x{h}, çekildi: {at:HH:mm:ss}\n\n{await Rep.Upload(png, $"kayit/{at:yyyy-MM-dd_HH-mm}_resim.png")}";
        }
        catch (Exception e) { Rep.Log($"Resim çekilemedi: {e.Message}"); return $"Resim çekilemedi: {e.Message}"; }
    }

    static async Task Run(string vakit, DateTime at, int request)
    {
        Active = true;
        try
        {
            var dir = Path.Combine(Prefs.Dir, "kayit");
            Directory.CreateDirectory(dir);
            var name = $"{Prayer.ToBerlin(at):yyyy-MM-dd_HH-mm}_{vakit}.avi";
            var path = Path.Combine(dir, name);
            Rep.Log($"Kayıt başladı: {vakit} (öncesinde en uzun çizim: {Olay.Peak} ms)");
            Olay.Peak = 0;
            var (frames, gap, still, found) = await Task.Factory.StartNew(() => Kaydet(path), TaskCreationOptions.LongRunning);
            var text = still >= 3000 ? $"RESİM DURMUŞ: {still / 1000.0:0.0} saniye hiç değişmedi".Replace(',', '.')
                : found.Count == 0 ? "temiz, titreme görülmedi" : $"TİTREME: {string.Join("; ", found)}";
            Rep.Log($"Kayıt bitti: {vakit} – {text} ({frames} kare, en uzun ara {gap} ms)");
            // Nur die letzten 12 Aufnahmen behalten
            foreach (var f in Directory.GetFiles(dir, "*.avi").OrderByDescending(x => x, StringComparer.Ordinal).Skip(12)) File.Delete(f);
            if (request > 0)
            {
                var up = await Rep.Upload(path, $"kayit/{name}");
                await Rep.Answer(request, $"{text}\n\n{frames} kare, en uzun ara {gap} ms\n\n{up}");
            }
            else _ = Rep.Recording(path, name, vakit, text, !text.StartsWith("temiz"), _force);
        }
        catch (Exception e)
        {
            Rep.Log($"Kayıt yapılamadı: {e.Message}");
            if (request > 0) await Rep.Answer(request, $"Kayıt yapılamadı: {e.Message}");
        }
        finally { Active = false; }
    }

    static (int, int, int, List<string>) Kaydet(string path)
    {
        var frames = new List<byte[]>();
        var times = new List<int>();
        var c = System.Diagnostics.Stopwatch.StartNew();
        using (var k = new Kamera())
            for (var i = 0; i < Fps * Secs; i++)
            {
                var due = i * 1000 / Fps - (int)c.ElapsedMilliseconds;
                if (due > 0) Thread.Sleep(due);
                if (c.ElapsedMilliseconds > Secs * 1000 + 500) break;
                var b = k.Bild();
                if (b == null) continue;
                times.Add((int)c.ElapsedMilliseconds);
                frames.Add(b);
            }
        Rep.Log($"Kayıt sırasında en uzun çizim: {Olay.Peak} ms");
        if (frames.Count < 20) throw new InvalidOperationException($"çok az kare ({frames.Count})");
        int gap = 0, still = 0, from = 0;
        for (var i = 1; i < frames.Count; i++)
        {
            gap = Math.Max(gap, times[i] - times[i - 1]);
            if (!frames[i].AsSpan().SequenceEqual(frames[i - 1])) from = i;
            still = Math.Max(still, times[i] - times[from]);
        }
        var found = Flackern(frames.Select(Bloecke).ToList(), times);
        var jpg = new List<byte[]>();
        foreach (var f in frames)
        {
            var e = new JpegBitmapEncoder { QualityLevel = 60 };
            e.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Kamera.W, Kamera.H, 96, 96, PixelFormats.Bgr24, null, f, Kamera.W * 3)));
            using var ms = new MemoryStream();
            e.Save(ms);
            jpg.Add(ms.ToArray());
            Thread.Sleep(10); // schwachen PC schonen
        }
        File.WriteAllBytes(path, Avi(jpg, Math.Max(1, frames.Count * 1000 / Math.Max(1, times[^1]))));
        System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
        return (frames.Count, gap, still, found);
    }

    /// Mittlere Helligkeit je Bildblock
    static int[] Bloecke(byte[] f)
    {
        var o = new int[Cols * Rows];
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Cols; c++)
            {
                int sum = 0, n = 0;
                for (var y = r * Bh; y < (r + 1) * Bh; y += 2)
                    for (var x = c * Bw; x < (c + 1) * Bw; x += 2)
                    {
                        var p = (y * Kamera.W + x) * 3;
                        sum += f[p] + f[p + 1] + f[p + 2];
                        n += 3;
                    }
                o[r * Cols + c] = sum / n;
            }
        return o;
    }

    /// Flackern = ein Bildteil ändert sich stark und ist kurz darauf (< 0,7 s) wieder wie vorher.
    public static List<string> Flackern(List<int[]> b, List<int> t)
    {
        var o = new List<string>();
        for (var i = 1; i < b.Count - 1 && o.Count < 10; i++)
            for (var e = i + 1; e < b.Count && t[e] - t[i] < 700; e++)
            {
                int blocks = 0, top = Rows, bottom = 0;
                for (var k = 0; k < Cols * Rows; k++)
                {
                    var bas = b[i - 1][k];
                    if (Math.Abs(b[e][k] - bas) > 10) continue;
                    var all = true;
                    for (var j = i; j < e; j++) if (Math.Abs(b[j][k] - bas) < 25) all = false;
                    if (!all) continue;
                    blocks++;
                    top = Math.Min(top, k / Cols);
                    bottom = Math.Max(bottom, k / Cols);
                }
                if (blocks < 4) continue;
                var pct = (int)Math.Round(blocks * 100.0 / (Cols * Rows));
                var where = top >= Rows - 3 ? "alt kenar" : bottom <= 2 ? "üst kenar" : $"ekranın %{pct}'i";
                o.Add($"{(t[i] / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)}. saniyede {t[e] - t[i]} ms, {where}");
                i = e;
                break;
            }
        // Länger dunkles Bild
        var means = b.Select(f => f.Average()).ToList();
        var med = means.OrderBy(x => x).ElementAt(means.Count / 2);
        var dark = means.Count(x => x < med * 0.35);
        if (dark > 0) o.Add($"{dark} karede ekran karanlık");
        return o;
    }

    /// Einfaches AVI (Motion-JPEG)
    static byte[] Avi(List<byte[]> jpgs, int fps)
    {
        const int W = Kamera.W, H = Kamera.H;
        var max = jpgs.Max(j => j.Length);
        static byte[] S(string s) => System.Text.Encoding.ASCII.GetBytes(s);
        static byte[] U(params uint[] v) => v.SelectMany(BitConverter.GetBytes).ToArray();
        static byte[] Chunk(string id, byte[] d) => S(id).Concat(U((uint)d.Length)).Concat(d).ToArray();
        using var movi = new MemoryStream();
        using var idx = new MemoryStream();
        movi.Write(S("movi"));
        foreach (var j in jpgs)
        {
            idx.Write(S("00dc"));
            idx.Write(U(0x10, (uint)movi.Length, (uint)j.Length));
            movi.Write(S("00dc"));
            movi.Write(U((uint)j.Length));
            movi.Write(j);
            if (j.Length % 2 == 1) movi.WriteByte(0);
        }
        uint n = (uint)jpgs.Count, f = (uint)fps, m = (uint)max;
        var avih = U(1000000 / f, m * f, 0, 0x10, n, 0, 1, m, W, H, 0, 0, 0, 0);
        var strh = S("vidsMJPG").Concat(U(0, 0, 0, 1, f, 0, n, m, 0xFFFFFFFF, 0, 0, W | H << 16)).ToArray();
        var strf = U(40, W, H, 1 | 24 << 16).Concat(S("MJPG")).Concat(U(W * H * 3, 0, 0, 0, 0)).ToArray();
        var strl = S("strl").Concat(Chunk("strh", strh)).Concat(Chunk("strf", strf)).ToArray();
        var hdrl = S("hdrl").Concat(Chunk("avih", avih)).Concat(Chunk("LIST", strl)).ToArray();
        return Chunk("RIFF", S("AVI ").Concat(Chunk("LIST", hdrl)).Concat(Chunk("LIST", movi.ToArray())).Concat(Chunk("idx1", idx.ToArray())).ToArray());
    }
}
