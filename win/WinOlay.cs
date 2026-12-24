using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Vakit;

/// Ein Windows-Ereignis in verständlichem Türkisch. Onemli = sofort melden.
sealed record WinKayit(DateTime Zaman, string Metin, bool Onemli);

/// Liest die Windows-Ereignisprotokolle (nur lesen): Abstürze, Abschalten, Updates, Hardwarefehler.
/// Keine Benutzernamen, keine Fenstertitel.
static class WinOlay
{
    static readonly object Lock = new();
    static System.Threading.Timer _t;
    static int _busy;

    public static void Start() => _t = new System.Threading.Timer(_ => Poll(), null, 50000, 300000);

    static readonly string[] Sys = { "Microsoft-Windows-Kernel-Power", "User32", "EventLog", "Microsoft-Windows-WER-SystemErrorReporting", "BugCheck",
        "Microsoft-Windows-WindowsUpdateClient", "Display", "disk", "Ntfs", "Microsoft-Windows-Ntfs", "storahci", "stornvme", "volmgr",
        "Microsoft-Windows-WHEA-Logger", "Microsoft-Windows-Kernel-Processor-Power" };
    static readonly string[] App = { "Application Error", "Application Hang", ".NET Runtime" };

    /// Alle verständlichen Ereignisse seit „since“ (Ortszeit), älteste zuerst
    public static List<WinKayit> Read(DateTime since)
    {
        var l = new List<WinKayit>();
        foreach (var (log, prov) in new[] { ("System", Sys), ("Application", App) })
            try
            {
                var ms = (long)Math.Max(1000, (DateTime.Now - since).TotalMilliseconds);
                var x = $"*[System[Provider[{string.Join(" or ", prov.Select(p => $"@Name='{p}'"))}] and TimeCreated[timediff(@SystemTime) <= {ms}]]]";
                using var r = new EventLogReader(new EventLogQuery(log, PathType.LogName, x));
                for (EventRecord e; (e = r.ReadEvent()) != null;)
                    using (e)
                        try
                        {
                            var k = Aciklama(e.ProviderName, e.Id, e.Level ?? 4, e.TimeCreated ?? DateTime.Now, Data(e.ToXml()));
                            if (k != null) l.Add(k);
                        }
                        catch { }
            }
            catch (Exception ex) { l.Add(new(DateTime.Now, $"Windows kaydı okunamadı ({log}): {ex.Message}", false)); }
        return l.OrderBy(k => k.Zaman).ToList();
    }

    /// Datenfelder: mit Namen und zusätzlich unter „0“, „1“ …
    static Dictionary<string, string> Data(string xml)
    {
        var d = new Dictionary<string, string>();
        var i = 0;
        foreach (var x in XElement.Parse(xml).Descendants().Where(x => x.Name.LocalName == "Data"))
        {
            d[(i++).ToString()] = x.Value.Trim();
            if (x.Attribute("Name")?.Value is { } n) d[n] = x.Value.Trim();
        }
        return d;
    }

    static ulong Num(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        return s.StartsWith("0x") ? ulong.TryParse(s[2..], NumberStyles.HexNumber, null, out var h) ? h : 0 : ulong.TryParse(s, out var v) ? v : 0;
    }

    public static WinKayit Aciklama(string prov, int id, int level, DateTime t, Dictionary<string, string> d)
    {
        string G(string k) => d.GetValueOrDefault(k, "");
        WinKayit K(string m, bool o = false) => new(t, m.Length > 260 ? m[..260] + "…" : m, o);
        switch (prov)
        {
            case "Microsoft-Windows-Kernel-Power":
                if (id == 41) return K($"BEKLENMEDİK KAPANMA: {Sebep(d)}", true);
                if (id == 42) return K("Bilgisayar uyku moduna geçti", true);
                if (id == 107) return K("Bilgisayar uykudan uyandı");
                return null;
            case "EventLog":
                return id switch
                {
                    6005 => K("Windows açıldı"),
                    6006 => K("Windows normal şekilde kapandı"),
                    6008 => K("Windows: önceki kapanma beklenmedikti"),
                    _ => null,
                };
            case "User32":
            {
                if (id != 1074) return null;
                var exe = Path.GetFileName(G("0").Split(" (")[0].Trim());
                var up = exe.Contains("TrustedInstaller", StringComparison.OrdinalIgnoreCase) || exe.StartsWith("MoUso", StringComparison.OrdinalIgnoreCase) || exe.StartsWith("Uso", StringComparison.OrdinalIgnoreCase) || exe.StartsWith("svchost", StringComparison.OrdinalIgnoreCase) && Num(G("3")) == 0x80020010;
                var who = up ? "Windows güncellemesi" : exe.ToLowerInvariant() switch
                {
                    "startmenuexperiencehost.exe" or "explorer.exe" or "shutdown.exe" => "biri menüden",
                    "winlogon.exe" => "biri oturum ekranından veya güç düğmesinden",
                    _ => exe,
                };
                return K($"Bilgisayar {(G("4").Length > 0 ? $"„{G("4")}“" : "kapatma")} komutu aldı. Yapan: {who} ({exe})", true);
            }
            case "Microsoft-Windows-WER-SystemErrorReporting":
            case "BugCheck":
                return id == 1001 ? K($"WINDOWS ÇÖKTÜ (mavi ekran): {G("0")}", true) : null;
            case "Microsoft-Windows-WindowsUpdateClient":
                return id switch
                {
                    19 => K($"Windows güncellemesi kuruldu: {G("updateTitle") + (d.ContainsKey("updateTitle") ? "" : G("0"))}", !Kucuk(G("updateTitle"))),
                    20 => K($"Windows güncellemesi BAŞARISIZ: {G("updateTitle")} ({G("errorCode")})", !Kucuk(G("updateTitle"))),
                    43 => K($"Windows güncellemesi kuruluyor: {G("updateTitle")}"),
                    _ => null,
                };
            case "Display": return K($"Ekran kartı sürücüsü {(id == 4101 ? "durdu ve kendini toparladı" : $"uyarısı {id}")}: {G("0")}", true);
            case "disk": case "Ntfs": case "Microsoft-Windows-Ntfs": case "storahci": case "stornvme": case "volmgr":
                if (prov == "volmgr" && id == 46) return null; // nur „kein Speicherabbild möglich“, harmlos
                return level is 1 or 2 or 3 ? K($"Disk {(level <= 2 ? "HATASI" : "uyarısı")}: {prov} {id}", level <= 2) : null;
            case "Microsoft-Windows-WHEA-Logger":
                return level is 1 or 2 or 3 ? K($"Donanım {(level <= 2 ? "HATASI" : "uyarısı")} (WHEA {id})", level <= 2) : null;
            case "Microsoft-Windows-Kernel-Processor-Power":
                return id == 37 ? K("İşlemci yavaşlatıldı (ısı veya güç sınırı)") : null;
            case "Application Error":
                return id == 1000 ? K($"Program çöktü: {G("0")} (modül {G("3")})", Bizim(G("0"))) : null;
            case "Application Hang":
                return id == 1002 ? K($"Program yanıt vermedi: {G("0")}", Bizim(G("0"))) : null;
            case ".NET Runtime":
                return id == 1026 && G("0").Contains("NamazVakitleri") ? K("Namaz Vakitleri beklenmedik bir hatayla kapandı", true) : null;
        }
        return null;
    }

    static bool Bizim(string s) => s.StartsWith("NamazVakitleri", StringComparison.OrdinalIgnoreCase) || s.StartsWith("dwm", StringComparison.OrdinalIgnoreCase);
    /// Tägliche Virendefinitionen und Store-Apps sind nicht wichtig
    static bool Kucuk(string s) => s.Contains("KB2267602") || s.Contains("Defender") || s.StartsWith("9") || s.Contains("Security Intelligence");

    /// Warum ging der PC unerwartet aus? (Felder des Ereignisses Kernel-Power 41)
    static string Sebep(Dictionary<string, string> d)
    {
        var bug = Num(d.GetValueOrDefault("BugcheckCode"));
        if (bug != 0) return $"Windows çöktü (mavi ekran), hata kodu 0x{bug:X}";
        var btn = Num(d.GetValueOrDefault("PowerButtonTimestamp"));
        if (btn != 0)
        {
            var when = "";
            try { when = $" ({DateTime.FromFileTimeUtc((long)btn).ToLocalTime():dd.MM. HH:mm:ss})"; } catch { }
            return $"güç düğmesine basılarak zorla kapatıldı{when}";
        }
        if (d.GetValueOrDefault("LongPowerButtonPressDetected", "").Equals("true", StringComparison.OrdinalIgnoreCase)) return "güç düğmesine uzun basılarak zorla kapatıldı";
        if (Num(d.GetValueOrDefault("SleepInProgress")) != 0) return "uykuya geçerken güç kesildi";
        return "hata kodu ve düğme izi yok → elektrik aniden kesildi (fiş, priz, sigorta) veya bilgisayar tamamen kilitlendi";
    }

    // ---------------- Laufende Überwachung ----------------

    static string Satir(WinKayit k) => $"{(k.Onemli ? "❗" : "·")} {k.Zaman:dd.MM. HH:mm:ss}  {k.Metin}";

    /// Übersicht der letzten Stunden (gleiche Meldungen zusammengefasst)
    public static string Ozet(int hours, int max = 40)
    {
        var l = Read(DateTime.Now.AddHours(-hours));
        var s = l.GroupBy(k => k.Metin).Select(g => (k: g.Last(), n: g.Count())).OrderBy(x => x.k.Zaman).TakeLast(max)
            .Select(x => Satir(x.k) + (x.n > 1 ? $"  (×{x.n})" : ""));
        return (l.Count == 0 ? "kayda değer bir şey yok" : string.Join("\n", s)) + $"\n{Durum()}";
    }

    /// Wartet Windows auf einen Neustart? Wann darf es selbst neu starten?
    static string Durum()
    {
        string s;
        try
        {
            using var a = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            using var b = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            s = a != null || b != null ? "⚠️ Windows güncellemesi yeniden başlatma BEKLİYOR" : "Bekleyen Windows yeniden başlatması yok";
        }
        catch { s = "Bekleyen yeniden başlatma okunamadı"; }
        try
        {
            using var u = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings");
            if (u?.GetValue("ActiveHoursStart") is int x && u.GetValue("ActiveHoursEnd") is int y) s += $" · Windows {x}:00–{y}:00 arasında kendiliğinden yeniden başlamaz";
        }
        catch { }
        return $"{s}\nBilgisayar açık: {TimeSpan.FromMilliseconds(Environment.TickCount64):d\\ \\g\\ü\\n\\ hh\\:mm} (açılış {DateTime.Now.AddMilliseconds(-Environment.TickCount64):dd.MM. HH:mm})";
    }

    static void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            var first = Prefs.Date("win_last") == null;
            var last = Prefs.Date("win_last") ?? DateTime.Now.AddDays(-3);
            var l = Read(last.AddSeconds(-1)).Where(k => k.Zaman > last).ToList();
            if (l.Count > 0 || first) Prefs.Set("win_last", (l.Count > 0 ? l[^1].Zaman.AddMilliseconds(1) : DateTime.Now).ToString("yyyy-MM-ddTHH:mm:ss.fff"));
            foreach (var k in l.TakeLast(40)) Rep.Log($"🪟 {Satir(k)}");
            var o = l.Where(k => k.Onemli).ToList();
            if (first) _ = Rep.Windows("Son 3 günün özeti", Ozet(72, 80), true);
            else if (o.Count > 0) _ = Rep.Windows(o[^1].Metin, string.Join("\n", l.Select(Satir)), false);
        }
        catch (Exception e) { Rep.Log($"Windows kayıtları okunamadı: {e.Message}"); }
        finally { _busy = 0; }
    }
}

/// Prozessorauslastung: einmal pro Minute gemessen
static class Yuk
{
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    static System.Threading.Timer _t;
    static long _idle, _all;
    static double _own, _ownNow, _sysNow, _ownSum, _ownMax, _sysSum, _sysMax;
    static int _n;
    static DateTime _at;

    public static void Start() { Olc(); _n = 0; _ownSum = _sysSum = _ownMax = _sysMax = 0; _t = new System.Threading.Timer(_ => Olc(), null, 60000, 60000); }

    static void Olc()
    {
        try
        {
            using var p = Process.GetCurrentProcess();
            var own = p.TotalProcessorTime.TotalSeconds;
            GetSystemTimes(out var idle, out var kernel, out var user);
            var all = kernel + user;
            var now = DateTime.UtcNow;
            if (_all != 0 && all > _all)
            {
                _ownNow = (own - _own) / Math.Max(1, (now - _at).TotalSeconds) / Environment.ProcessorCount * 100;
                _sysNow = 100.0 * (1 - (idle - _idle) / (double)(all - _all));
                _n++;
                _ownSum += _ownNow; _sysSum += _sysNow;
                _ownMax = Math.Max(_ownMax, _ownNow); _sysMax = Math.Max(_sysMax, _sysNow);
            }
            (_own, _idle, _all, _at) = (own, idle, all, now);
        }
        catch { }
    }

    public static void Reset() { _n = 0; _ownSum = _sysSum = _ownMax = _sysMax = 0; }
    static string F(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
    public static string Report() => _n == 0 ? "henüz ölçülmedi"
        : $"program %{F(_ownNow)} (ort. %{F(_ownSum / _n)}, en çok %{F(_ownMax)}) · bütün bilgisayar %{F(_sysNow)} (ort. %{F(_sysSum / _n)}, en çok %{F(_sysMax)})";
}
