using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Vakit;

/// Genaue Uhrzeit für die Anzeige.
/// 1. Amtliche deutsche Zeit (PTB, NTP): mindestens zwei Server müssen übereinstimmen.
/// 2. Nicht erreichbar: PC-Uhr.
/// 3. GitHub-Zeit nur als Notnagel, wenn die PC-Uhr grob falsch geht (ab 30 s). Sie schwankt selbst um bis zu 10 s
///    und darf deshalb nie für kleine Korrekturen benutzt werden (Fehler bis v2.0.3: Anzeige ging 8 s nach).
static class Clock
{
    static readonly string[] Sunucu = { "ptbtime1.ptb.de", "ptbtime2.ptb.de", "ptbtime3.ptb.de" };
    static readonly string[] Yedek = { "time.windows.com", "de.pool.ntp.org", "time.google.com" };
    const double Kaba = 30000;

    static readonly object Kilit = new();
    static double? _fark;       // richtige Zeit − PC-Uhr in ms, letzte Messung
    static string _kaynak;      // Quelle der letzten Messung
    static long _ntpTik = -1;   // wann zuletzt über NTP bestätigt
    static string _hata;
    static int _mesgul;
    static System.Threading.Timer _t, _s;
    static DateTime _pc;
    static long _tik;

    public static void Start()
    {
        _pc = DateTime.UtcNow; _tik = Environment.TickCount64;
        _t = new System.Threading.Timer(_ => _ = Sync(), null, 2000, 600000);
        _s = new System.Threading.Timer(_ => Sicrama(), null, 2000, 2000);
    }

    /// Stellt Windows seine Uhr um, darf die Anzeige nicht mitspringen: sofort ausgleichen und neu messen.
    static void Sicrama()
    {
        lock (Kilit)
        {
            var pc = DateTime.UtcNow; var tik = Environment.TickCount64;
            var ms = (pc - _pc).TotalMilliseconds - (tik - _tik);
            _pc = pc; _tik = tik;
            if (Math.Abs(ms) < 400) return;
            Rep.Log($"Saat: Windows saatini {ms / 1000:+0.0;-0.0} sn değiştirdi");
            if (_ntpTik >= 0 && tik - _ntpTik < 3600000) { Prayer.Net -= TimeSpan.FromMilliseconds(ms); _fark -= ms; }
        }
        _t?.Change(500, 600000);
    }

    public static async Task Sync()
    {
        if (Interlocked.Exchange(ref _mesgul, 1) == 1) return;
        try
        {
            var o = await Olc(Sunucu);
            var kaynak = "PTB";
            if (o == null) { o = await Olc(Yedek); kaynak = "internet saati"; }
            double? g = null;
            if (o == null) { kaynak = "GitHub"; g = await GitHub(); }
            lock (Kilit)
            {
                if (o != null) _ntpTik = Environment.TickCount64;
                if ((o ?? g) != null) { _fark = o ?? g; _kaynak = kaynak; }
                var eski = Prayer.Net.TotalMilliseconds;
                var yeni = Hedef(o, g, eski);
                if (yeni == eski) return;
                Prayer.Net = TimeSpan.FromMilliseconds(yeni);
                Rep.Log($"Saat: ekran düzeltmesi {eski / 1000:0.0} → {yeni / 1000:0.0} sn ({kaynak})");
            }
        }
        catch (Exception e) { _hata = e.Message; }
        finally { _mesgul = 0; }
    }

    /// Neue Korrektur der Anzeige in ms. Kleine Unterschiede unter 0,3 s bleiben, damit nichts hin- und herspringt.
    public static double Hedef(double? ntp, double? github, double simdi)
    {
        if (ntp is { } n) return Math.Abs(n - simdi) < 300 ? simdi : n;
        if (github is { } g && Math.Abs(g - simdi) >= Kaba) return Math.Abs(g) < Kaba ? 0 : g;
        return simdi;
    }

    /// Zwei Server müssen auf 0,5 s übereinstimmen, sonst gilt die Messung nicht.
    public static double? Uzlasma(IEnumerable<double> olcum)
    {
        var l = olcum.OrderBy(x => x).ToList();
        double? r = null; var en = 500.0;
        for (var i = 1; i < l.Count; i++)
            if (l[i] - l[i - 1] <= en) { en = l[i] - l[i - 1]; r = (l[i] + l[i - 1]) / 2; }
        return r;
    }

    static async Task<double?> Olc(string[] sunucu) =>
        Uzlasma((await Task.WhenAll(sunucu.Select(Ntp))).Where(x => x != null).Select(x => x.Value));

    static async Task<double?> Ntp(string ad)
    {
        try
        {
            using var cts = new CancellationTokenSource(4000);
            var ip = (await Dns.GetHostAddressesAsync(ad, AddressFamily.InterNetwork, cts.Token)).FirstOrDefault();
            if (ip == null) return null;
            using var u = new UdpClient(AddressFamily.InterNetwork);
            u.Connect(ip, 123);
            var q = new byte[48];
            q[0] = 0x23; // Version 4, Client
            var w = Stopwatch.StartNew();
            var t0 = DateTime.UtcNow;
            await u.SendAsync(q.AsMemory(), cts.Token);
            var r = await u.ReceiveAsync(cts.Token);
            return Coz(r.Buffer, t0, w.Elapsed);
        }
        catch (Exception e) { _hata = $"{ad}: {e.Message}"; return null; }
    }

    /// NTP-Antwort auswerten: Abweichung in ms oder null, wenn unbrauchbar.
    public static double? Coz(byte[] d, DateTime t0, TimeSpan sure)
    {
        if (d.Length < 48 || (d[0] & 7) != 4 || d[0] >> 6 == 3 || d[1] is 0 or > 15) return null;
        if (sure > TimeSpan.FromSeconds(1)) return null; // zu langsam, ungenau
        DateTime Oku(int i)
        {
            uint s = (uint)(d[i] << 24 | d[i + 1] << 16 | d[i + 2] << 8 | d[i + 3]), f = (uint)(d[i + 4] << 24 | d[i + 5] << 16 | d[i + 6] << 8 | d[i + 7]);
            long sn = s >= 0x80000000 ? s : s + 0x100000000L; // ab 2036 beginnt die Zählung neu
            return new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(sn).AddMilliseconds(f / 4294967296.0 * 1000);
        }
        return ((Oku(32) - t0).TotalMilliseconds + (Oku(40) - (t0 + sure)).TotalMilliseconds) / 2;
    }

    static async Task<double?> GitHub()
    {
        using var cts = new CancellationTokenSource(15000);
        using var req = new HttpRequestMessage(HttpMethod.Head, "https://github.com/");
        var w = Stopwatch.StartNew();
        var t0 = DateTime.UtcNow;
        using var r = await Vakit.Net.Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
        if (r.Headers.Date is not { } h || w.Elapsed > TimeSpan.FromSeconds(5)) return null;
        return (h.UtcDateTime - t0).TotalMilliseconds;
    }

    public static string Report()
    {
        lock (Kilit)
        {
            if (_fark is not { } f) return $"internet saatine ulaşılamadı{(_hata == null ? "" : $" ({_hata})")} – bilgisayarın saati kullanılıyor";
            var sn = $"{Math.Abs(f) / 1000:0.0} sn {(f > 0 ? "geri" : "ileri")}";
            if (_kaynak == "GitHub") return Math.Abs(f) < Kaba ? "bilgisayarın saati kullanılıyor (PTB saatine ulaşılamadı)" : $"⚠️ bilgisayar saati {sn} – ekran GitHub saatini kullanıyor";
            var yas = (Environment.TickCount64 - _ntpTik) / 60000;
            return $"{(Math.Abs(f) < 5000 ? "" : "⚠️ ")}ekran {_kaynak} saatine göre doğru (bilgisayar saati {sn}, ekran düzeltmesi {Prayer.Net.TotalSeconds:0.0} sn, {yas} dk önce ölçüldü)";
        }
    }

    public static string Test()
    {
        var t = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        byte[] P(double ms)
        {
            var b = new byte[48]; b[0] = 0x24; b[1] = 1;
            var x = (t.AddMilliseconds(ms) - new DateTime(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            var s = (uint)Math.Floor(x); var f = (uint)((x - Math.Floor(x)) * 4294967296.0);
            for (var k = 32; k <= 40; k += 8) for (var i = 0; i < 4; i++) { b[k + i] = (byte)(s >> (24 - 8 * i)); b[k + 4 + i] = (byte)(f >> (24 - 8 * i)); }
            return b;
        }
        bool Y(double? a, double b) => a is { } v && Math.Abs(v - b) < 2;
        var red = P(0); red[1] = 0;
        var ok = new[]
        {
            Y(Coz(P(8050), t, TimeSpan.FromMilliseconds(100)), 8000), Y(Coz(P(-2450), t, TimeSpan.FromMilliseconds(100)), -2500),
            Coz(red, t, TimeSpan.Zero) == null, Coz(P(0), t, TimeSpan.FromSeconds(2)) == null, Coz(new byte[10], t, TimeSpan.Zero) == null,
            Y(Uzlasma(new[] { 100.0, 9000, 140 }), 120), Uzlasma(new[] { 100.0, 9000 }) == null, Uzlasma(new[] { 100.0 }) == null, Uzlasma(Array.Empty<double>()) == null,
            Hedef(null, -8000, 0) == 0, Hedef(null, -10000, 0) == 0, Hedef(null, 90000, 0) == 90000, Hedef(null, -3000, 90000) == 0,
            Hedef(100, null, 0) == 0, Hedef(700, null, 0) == 700, Hedef(0, null, -8000) == 0, Hedef(null, null, 1200) == 1200,
        };
        Sync().Wait(40000);
        return $"--- Saat testi: {(ok.All(x => x) ? "tamam" : "HATALI " + string.Join(",", ok.Select((x, i) => x ? "" : i.ToString()).Where(x => x != "")))}\nPTB: {(Olc(Sunucu).Result is { } a ? $"{a:0} ms" : "yok")} · yedek: {(Olc(Yedek).Result is { } b2 ? $"{b2:0} ms" : "yok")}\n{Report()}\nHata: {_hata}";
    }
}
