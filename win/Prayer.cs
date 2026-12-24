using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Vakit;

/// Diyanet-Jahrestabelle für Vilsbiburg (im Programm eingebaut, kein Internet nötig).
static class Diyanet
{
    sealed class Gun { public string Hicri; public string[] T; }
    static readonly Dictionary<string, Gun> G = new();
    public static string Last;

    public static void Load()
    {
        try
        {
            using var s = typeof(Diyanet).Assembly.GetManifestResourceStream("diyanet.json");
            using var j = JsonDocument.Parse(s);
            foreach (var p in j.RootElement.EnumerateObject())
                G[p.Name] = new Gun
                {
                    Hicri = p.Value.TryGetProperty("hicri", out var h) ? h.GetString() : null,
                    T = p.Value.GetProperty("t").EnumerateArray().Select(x => x.GetString()).ToArray(),
                };
            Last = G.Count == 0 ? null : G.Keys.Max(StringComparer.Ordinal);
        }
        catch { G.Clear(); }
    }

    static string K(int y, int m, int d) => $"{y}-{m:00}-{d:00}";
    public static bool Has(int y, int m, int d) => G.ContainsKey(K(y, m, d));
    public static string Hicri(int y, int m, int d) => G.TryGetValue(K(y, m, d), out var g) ? g.Hicri : null;

    public static int DaysLeft(DateTime today) =>
        Last == null ? 0 : (int)(DateTime.ParseExact(Last, "yyyy-MM-dd", CultureInfo.InvariantCulture) - today.Date).TotalDays;

    static DateTime[] Exact(int y, int m, int d)
    {
        if (!G.TryGetValue(K(y, m, d), out var g)) return null;
        var r = new DateTime[6];
        for (var i = 0; i < 6; i++)
            r[i] = Prayer.ToUtc(new DateTime(y, m, d, int.Parse(g.T[i][..2]), int.Parse(g.T[i][3..]), 0));
        return r;
    }

    /// Zeiten (UTC): genau aus der Tabelle, sonst gleicher Tag eines früheren Jahres. null = keine Daten.
    public static DateTime[] Times(int y, int m, int d)
    {
        var ex = Exact(y, m, d);
        if (ex != null) return ex;
        for (var back = 1; back <= 3; back++)
        {
            var old = Exact(y - back, m, m == 2 && d == 29 ? 28 : d);
            if (old == null) continue;
            return old.Select(v => new DateTime(y, m, d, v.Hour, v.Minute, 0, DateTimeKind.Utc)).ToArray();
        }
        return null;
    }
}

/// Gebetszeiten für Vilsbiburg: zuerst Diyanet-Tabelle, dann Vorjahr, dann Berechnung.
static class Prayer
{
    const double Lat = 48.4497, Lng = 12.3556, FajrA = 18.0, IshaA = 17.0;
    public static readonly string[] Keys = { "imsak", "gunes", "ogle", "ikindi", "aksam", "yatsi" };
    static readonly int[] Temkin = { 0, -7, 5, 4, 7, 0 };

    static readonly TimeZoneInfo Tz = FindTz();
    static TimeZoneInfo FindTz()
    {
        foreach (var id in new[] { "Europe/Berlin", "W. Europe Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        return TimeZoneInfo.Local;
    }

    public static DateTime ToUtc(DateTime berlin)
    {
        berlin = DateTime.SpecifyKind(berlin, DateTimeKind.Unspecified);
        if (Tz.IsInvalidTime(berlin)) berlin = berlin.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(berlin, Tz);
    }
    public static DateTime ToBerlin(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Tz);

    static double R(double d) => d * Math.PI / 180;
    static double D(double r) => r * 180 / Math.PI;
    static double Sin(double d) => Math.Sin(R(d));
    static double Cos(double d) => Math.Cos(R(d));
    static double Tan(double d) => Math.Tan(R(d));
    static double Fix(double a, double b) { var r = a - b * Math.Floor(a / b); return r < 0 ? r + b : r; }

    static (double decl, double eqt) Sun(double jd)
    {
        var d = jd - 2451545.0;
        var g = Fix(357.529 + 0.98560028 * d, 360);
        var q = Fix(280.459 + 0.98564736 * d, 360);
        var l = Fix(q + 1.915 * Sin(g) + 0.02 * Sin(2 * g), 360);
        var e = 23.439 - 0.00000036 * d;
        var ra = Fix(D(Math.Atan2(Cos(e) * Sin(l), Cos(l))) / 15, 24);
        return (D(Math.Asin(Sin(e) * Sin(l))), q / 15 - ra);
    }

    static double Julian(int year, int month, int day)
    {
        int y = year, mo = month;
        if (mo <= 2) { y -= 1; mo += 12; }
        var a = Math.Floor(y / 100.0);
        var b = 2 - a + Math.Floor(a / 4);
        return Math.Floor(365.25 * (y + 4716)) + Math.Floor(30.6001 * (mo + 1)) + day + b - 1524.5;
    }

    /// Woher kamen die zuletzt angezeigten Zeiten? 'diyanet', 'diyanet-onceki-yil' oder 'hesap'
    public static string Source = "diyanet";

    public static DateTime[] Compute(int y, int m, int d)
    {
        try
        {
            var t = Diyanet.Times(y, m, d);
            if (t != null) { Source = Diyanet.Has(y, m, d) ? "diyanet" : "diyanet-onceki-yil"; return t; }
        }
        catch { }
        Source = "hesap";
        return Calc(y, m, d);
    }
    public static DateTime[] Compute(DateTime d) => Compute(d.Year, d.Month, d.Day);

    /// Astronomische Berechnung (nur noch Reserve)
    public static DateTime[] Calc(int year, int month, int day)
    {
        var jd = Julian(year, month, day) - Lng / (15 * 24);
        double Noon(double t) => Fix(12 - Sun(jd + t / 24).eqt, 24);
        double At(double angle, double t, bool ccw)
        {
            var s = Sun(jd + t / 24);
            var v = (-Sin(angle) - Sin(s.decl) * Sin(Lat)) / (Cos(s.decl) * Cos(Lat));
            var h = D(Math.Acos(v)) / 15;
            return Noon(t) + (ccw ? -h : h);
        }
        double Asr(double t)
        {
            var s = Sun(jd + t / 24);
            return At(-D(Math.Atan(1 / (1 + Tan(Math.Abs(Lat - s.decl))))), t, false);
        }
        var x = new double[] { 5, 6, 12, 13, 18, 18 };
        for (var i = 0; i < 2; i++)
            x = new[] { At(FajrA, x[0], true), At(0.833, x[1], true), Noon(x[2]), Asr(x[3]), At(0.833, x[4], false), At(IshaA, x[5], false) };
        for (var i = 0; i < 6; i++) x[i] -= Lng / 15;
        var night = 24 - (x[4] - x[1]);
        double fp = FajrA / 60 * night, ip = IshaA / 60 * night;
        if (double.IsNaN(x[0]) || x[1] - x[0] > fp) x[0] = x[1] - fp;
        if (double.IsNaN(x[5]) || x[5] - x[4] > ip) x[5] = x[4] + ip;
        var b = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
        return x.Select((v, i) => b.AddMinutes(Math.Round(v * 60 + Temkin[i], MidpointRounding.AwayFromZero))).ToArray();
    }

    /// Nur für Tests: Uhrzeit verschieben
    public static TimeSpan Offset = TimeSpan.Zero;
    /// Korrektur der PC-Uhr nach GitHub-Zeit
    public static TimeSpan Net = TimeSpan.Zero;
    /// Nur für den Dauertest: Zeitraffer (--hiz=60 → eine Stunde pro Minute)
    public static double Speed = 1;
    static readonly System.Diagnostics.Stopwatch Run = System.Diagnostics.Stopwatch.StartNew();
    public static DateTime NowUtc => DateTime.UtcNow + Offset + Net + (Speed == 1 ? TimeSpan.Zero : Run.Elapsed * (Speed - 1));
    public static DateTime NowBerlin => ToBerlin(NowUtc);

    public static string Hm(DateTime utc) => ToBerlin(utc).ToString("HH:mm", CultureInfo.InvariantCulture);

    public static Status Status() => Status(NowUtc);
    public static Status Status(DateTime now)
    {
        var b = ToBerlin(now);
        var today = Compute(b);
        var next = Array.FindIndex(today, t => t > now);
        var cur = next == -1 ? 5 : next - 1;
        if (next == -1) return new Status(b, today, 0, Compute(b.AddDays(1))[0], cur, true, now);
        return new Status(b, today, next, today[next], cur, false, now);
    }
}

sealed record Status(DateTime Berlin, DateTime[] Today, int Next, DateTime NextT, int Cur, bool Tomorrow, DateTime Now)
{
    public string NextKey => Prayer.Keys[Next];
    public int SecsLeft => Secs(NextT, Now);
    public static int Secs(DateTime t, DateTime now) => (int)Math.Clamp(Math.Truncate((t - now).TotalSeconds), 0, 999999);
    public static string Clk(int s) => $"{s / 3600:00}:{s % 3600 / 60:00}:{s % 60:00}";
}

/// Ramazan / Bayram – wird jedes Jahr automatisch über den Hicri-Kalender erkannt.
static class Ramazan
{
    public static bool TestRamazan, TestBayram;
    static DateTime? _until;

    public static void SetTest(bool ramazan, bool bayram)
    {
        TestRamazan = ramazan;
        TestBayram = bayram;
        _until = ramazan || bayram ? DateTime.Now.AddMinutes(30) : null;
    }

    /// Testmodus läuft nach 30 Minuten von selbst ab.
    public static void Tick() { if (_until != null && DateTime.Now > _until) SetTest(false, false); }

    static readonly string[] Ay = { "Muharrem", "Safer", "Rebiulevvel", "Rebiulahir", "Cemaziyelevvel", "Cemaziyelahir",
        "Recep", "Şaban", "Ramazan", "Şevval", "Zilkade", "Zilhicce" };
    static readonly UmAlQuraCalendar Um = new();

    static (int d, int m)? H(DateTime d)
    {
        try
        {
            var s = Diyanet.Hicri(d.Year, d.Month, d.Day);
            if (s != null)
            {
                var p = s.Split(' ');
                var mi = Array.IndexOf(Ay, p[1]);
                if (mi >= 0) return (int.Parse(p[0]), mi + 1);
            }
            return (Um.GetDayOfMonth(d.Date), Um.GetMonth(d.Date));
        }
        catch { return null; }
    }

    public static bool FastDay(DateTime d) => TestRamazan || H(d)?.m == 9;
    public static int? DayNo(DateTime d) => TestRamazan ? 15 : H(d) is { } h && h.m == 9 ? h.d : null;
    /// Ramazan Bayramı: 1.–3. Şevval
    public static bool Bayram(DateTime d) => TestBayram || H(d) is { } h && h.m == 10 && h.d <= 3;
}

/// Zweiter Countdown bzw. kombinierte Anzeige im Ramazan.
sealed record FastInfo(string Kind, DateTime Target, bool Combined)
{
    public static FastInfo Of(Status s)
    {
        var today = Ramazan.FastDay(s.Berlin);
        var tm = s.Berlin.AddDays(1);
        var tomorrow = Ramazan.FastDay(tm);
        switch (s.NextKey)
        {
            case "imsak": return (s.Tomorrow ? tomorrow : today) ? new("sahur", s.NextT, true) : null;
            case "gunes": case "ogle": case "ikindi": return today ? new("iftar", s.Today[4], false) : null;
            case "aksam": return today ? new("iftar", s.Today[4], true) : null;
            case "yatsi": return tomorrow ? new("sahur", Prayer.Compute(tm)[0], false) : null;
        }
        return null;
    }
}

/// Texte (Program dili sadece Türkçe)
static class L
{
    public static readonly string[] Ar = { "الفجر", "الشروق", "الظهر", "العصر", "المغرب", "العشاء" };
    public static readonly string[] De = { "Morgengebet", "Sonnenaufgang", "Mittagsgebet", "Nachmittagsgebet", "Abendgebet", "Nachtgebet" };
    public static readonly string[] Tr = { "İmsak", "Güneş", "Öğle", "İkindi", "Akşam", "Yatsı" };
    public static readonly string[] Months = { "Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık" };
    static readonly string[] Days = { "Pazar", "Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi" };
    static readonly string[] HijriM = { "Muharrem", "Safer", "Rebiülevvel", "Rebiülahir", "Cemaziyelevvel", "Cemaziyelahir", "Recep", "Şaban", "Ramazan", "Şevval", "Zilkade", "Zilhicce" };

    public static string Miladi(DateTime d) => $"{d.Day} {Months[d.Month - 1]} {d.Year} {Days[(int)d.DayOfWeek]}";
    public static string Hicri(DateTime d)
    {
        var dy = Diyanet.Hicri(d.Year, d.Month, d.Day);
        if (dy != null) return dy.Replace("Rebiulevvel", "Rebiülevvel").Replace("Rebiulahir", "Rebiülahir");
        try
        {
            var u = new UmAlQuraCalendar();
            return $"{u.GetDayOfMonth(d.Date)} {HijriM[u.GetMonth(d.Date) - 1]} {u.GetYear(d.Date)}";
        }
        catch { return ""; }
    }
    public static string Remain(int secs) => (secs >= 3600 ? $"{secs / 3600} sa " : "") + $"{secs % 3600 / 60} dk";
}

/// Günün Ayeti / Hadisi – gleiche Liste und gleiche Tagesauswahl wie die Cami-App.
sealed record DailyItem(string Ar, string Tr, string Src);
static class Daily
{
    static DailyItem[] _ayet = { }, _hadis = { };
    public static void Load()
    {
        try
        {
            using var s = typeof(Daily).Assembly.GetManifestResourceStream("daily.json");
            using var j = JsonDocument.Parse(s);
            DailyItem[] List(string k) => j.RootElement.TryGetProperty(k, out var a)
                ? a.EnumerateArray().Select(x => new DailyItem(Str(x, "ar"), Str(x, "tr"), Str(x, "src_tr"))).ToArray() : Array.Empty<DailyItem>();
            _ayet = List("ayet");
            _hadis = List("hadis");
        }
        catch { }
    }
    static string Str(JsonElement x, string k) => x.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
    static int Day(DateTime b) => (int)(b.Date - new DateTime(1970, 1, 1)).TotalDays;
    public static DailyItem Ayet(DateTime b) => Fit(_ayet, Day(b));
    public static DailyItem Hadis(DateTime b) => Fit(_hadis, Day(b) + 17);

    /// Ab dem Tagesindex den ersten Text nehmen, der aus der Entfernung gut lesbar ist.
    static DailyItem Fit(DailyItem[] l, int start)
    {
        if (l.Length == 0) return null;
        for (var k = 0; k < l.Length; k++)
        {
            var it = l[(start + k) % l.Length];
            if (it.Tr.Length <= 430 && it.Ar.Length <= 380) return it;
        }
        return l[start % l.Length];
    }
}

/// Die Anzeige richtet sich nach der GitHub-Uhrzeit, nicht nach der PC-Uhr.
static class Clock
{
    static readonly List<long> Samples = new(); // Abweichungen in ms (GitHub − PC)
    static DateTime? _lastSync;
    static string _lastError;
    static System.Threading.Timer _t;

    public static void Start() => _t = new System.Threading.Timer(_ => _ = Sync(), null, 3000, 600000);

    static async Task Sync()
    {
        try
        {
            using var cts = new CancellationTokenSource(15000);
            using var req = new HttpRequestMessage(HttpMethod.Head, "https://github.com/");
            var t0 = DateTime.UtcNow;
            using var r = await Net.Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token);
            var t1 = DateTime.UtcNow;
            if (r.Headers.Date is not { } h) return;
            if (t1 - t0 > TimeSpan.FromSeconds(5)) return; // zu langsame Antwort, ungenau
            var server = h.UtcDateTime.AddMilliseconds(500); // Datum hat nur Sekunden
            lock (Samples)
            {
                Samples.Add((long)(server - (t0 + (t1 - t0) / 2)).TotalMilliseconds);
                if (Samples.Count > 3) Samples.RemoveAt(0);
                var median = Samples.OrderBy(x => x).ElementAt(Samples.Count / 2);
                // Unter 2 s gilt die PC-Uhr als genau; kleine Schwankungen (< 1,5 s) nicht übernehmen
                var target = Math.Abs(median) < 2000 ? 0 : median;
                if (Math.Abs(target - Prayer.Net.TotalMilliseconds) >= 1500) Prayer.Net = TimeSpan.FromMilliseconds(target);
                _lastSync = DateTime.Now;
                _lastError = null;
            }
        }
        catch (Exception e) { _lastError = e.Message; }
    }

    public static string Report()
    {
        lock (Samples)
        {
            if (_lastSync == null) return $"GitHub saati alınamadı{(_lastError == null ? "" : $" ({_lastError})")} – PC saati kullanılıyor";
            var s = (int)Math.Round((Samples.Count == 0 ? 0 : Samples[^1]) / 1000.0, MidpointRounding.AwayFromZero);
            var a = Math.Abs(s);
            if (a < 30) return $"doğru (fark {s} sn{(Prayer.Net == TimeSpan.Zero ? "" : ", ekranda düzeltildi")})";
            return $"⚠️ PC saati {(a >= 120 ? $"{Math.Round(a / 60.0)} dk" : $"{a} sn")} {(s > 0 ? "geri" : "ileri")} – ekran GitHub saatini kullanıyor";
        }
    }
}

static class Net
{
    public static readonly HttpClient Http = Create();
    static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("NamazVakitleri");
        return c;
    }
}

/// Prüfausgabe für den Vergleich mit dem alten Programm (nur beim Bauen benutzt)
static class Dump
{
    public static void Write(string path)
    {
        using var w = new StreamWriter(path);
        for (var d = new DateTime(2026, 1, 1); d < new DateTime(2034, 1, 1); d = d.AddDays(1))
        {
            var t = Prayer.Compute(d);
            var src = Prayer.Source;
            var c = Prayer.Calc(d.Year, d.Month, d.Day);
            w.Write($"{d:yyyy-MM-dd} {src} {string.Join(",", t.Select(Prayer.Hm))} {string.Join(",", c.Select(Prayer.Hm))} {L.Hicri(d)} {L.Miladi(d)} {Ramazan.DayNo(d)?.ToString() ?? "-"} {(Ramazan.Bayram(d) ? 1 : 0)} {Daily.Ayet(d)?.Src}|{Daily.Hadis(d)?.Src}\n");
            for (var h = 0; h < 24; h += 3)
            {
                var s = Prayer.Status(new DateTime(d.Year, d.Month, d.Day, h, 17, 5, DateTimeKind.Utc));
                var f = FastInfo.Of(s);
                w.Write($"  {h} {s.NextKey} {s.Cur} {(s.Tomorrow ? 1 : 0)} {Status.Clk(s.SecsLeft)} {(f == null ? "-" : $"{f.Kind} {(f.Combined ? 1 : 0)} {Status.Secs(f.Target, s.Now)}")}\n");
            }
        }
    }
}
