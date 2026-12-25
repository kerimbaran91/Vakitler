using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Vakit;

static class Program
{
    static Mutex _mutex;
    static string[] _args;
    static int _closing;

    [STAThread]
    static int Main(string[] args)
    {
        _args = args;
        if (args.FirstOrDefault(a => a.StartsWith("--dump=")) is { } dp) { Diyanet.Load(); Daily.Load(); Dump.Write(dp[7..]); return 0; }

        var show = new EventWaitHandle(false, EventResetMode.AutoReset, "NamazVakitleri_Goster");
        var first = false;
        // Nach einem Neustart kurz warten, bis das alte Programm ganz beendet ist
        for (var i = 0; i < (args.Contains("--yeniden") ? 100 : 1); i++)
        {
            _mutex = new Mutex(true, "NamazVakitleri_SingleInstance", out first);
            if (first) break;
            _mutex.Dispose();
            Thread.Sleep(200);
        }
        if (!first)
        {
            // Bekçi görevi: Programm läuft schon -> nichts tun; sonst das vorhandene Fenster zeigen
            if (!args.Contains("--watchdog")) show.Set();
            return 0;
        }

        // Alles mit dem Prozessor zeichnen: unabhängig von Grafikkarten- und Treiberfehlern
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        Prefs.Init();
        Rep.Init(args);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Rep.Error(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { e.SetObserved(); Rep.Log($"Arka plan hatası: {e.Exception.InnerException?.Message}"); };
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { e.Handled = true; Rep.Error(e.Exception); };

        Ramazan.SetTest(args.Contains("--test-ramazan"), args.Contains("--test-bayram"));
        TestTime(args);
        if (args.FirstOrDefault(a => a.StartsWith("--hiz=")) is { } hz) Prayer.Speed = double.Parse(hz[6..]);
        if (args.FirstOrDefault(a => a.StartsWith("--windows=")) is { } wf) { System.IO.File.WriteAllText(wf[10..], WinTest.Run()); return 0; }
        Diyanet.Load();
        Daily.Load();
        if (args.FirstOrDefault(a => a.StartsWith("--rapor=")) is { } rf) { System.IO.File.WriteAllText(rf[8..], Rep.DailyBody("2026-12-24", Prayer.NowBerlin)); return 0; }
        if (args.FirstOrDefault(a => a.StartsWith("--render=")) is { } rp) { Ekran.RenderFile(rp[9..]); return 0; }
        // Bildschirm und PC wach halten, solange das Programm läuft
        Native.SetThreadExecutionState(0x80000000 | 1 | 2);
        Autostart.Init();
        var win = new Ekran(args);
        win.Show();
        Safe(Tray.Init);
        Olay.Start();
        Kayit.Start(args);
        Bekci.Start(args);
        Clock.Start();
        Bellek.Start(args.Contains("--bellek"));
        Updater.Start();
        Yuk.Start();
        WinOlay.Start();
        Aygit.Start();
        new Thread(() => { while (true) { show.WaitOne(); app.Dispatcher.BeginInvoke(() => win.SetFull(true)); } }) { IsBackground = true }.Start();
        if (!args.Contains("--ci")) _ = Task.Run(async () => { await Task.Delay(45000); Autostart.EnsureWatchdog(); });
        app.Run();
        return 0;
    }

    static void Safe(Action a) { try { a(); } catch (Exception e) { Rep.Error(e); } }

    /// Test: --test-tarih=2027-02-08 und/oder --test-saat=13:00
    static void TestTime(string[] args)
    {
        var td = args.FirstOrDefault(a => a.StartsWith("--test-tarih="))?[13..];
        var ts = args.FirstOrDefault(a => a.StartsWith("--test-saat="))?[12..];
        if (td == null && ts == null) return;
        var b = Prayer.NowBerlin;
        var d = td == null ? b.Date : DateTime.ParseExact(td, "yyyy-MM-dd", null);
        var t = ts == null ? new TimeSpan(b.Hour, b.Minute, 0) : TimeSpan.Parse(ts);
        Prayer.Offset = Prayer.ToUtc(d + t) - Prayer.NowUtc;
    }

    /// Sauber beenden. Klappt auch, wenn die Anzeige hängt.
    public static void Quit(string why)
    {
        if (Interlocked.Exchange(ref _closing, 1) == 1) return;
        Rep.CleanExit(why);
        // Falls das Beenden hängt: nach 4 s hart beenden
        new Thread(() => { Thread.Sleep(4000); Process.GetCurrentProcess().Kill(); }) { IsBackground = true }.Start();
        try
        {
            if (Application.Current?.Dispatcher is { } d) { if (d.CheckAccess()) Tray.Remove(); else d.InvokeAsync(Tray.Remove).Task.Wait(1500); }
        }
        catch { }
        Environment.Exit(0);
    }

    /// Programm neu öffnen (Donma-Bekçisi oder Anfrage). Das neue wartet, bis dieses beendet ist.
    public static void Restart(string why)
    {
        try
        {
            var i = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false };
            foreach (var a in _args.Where(a => a is "--ci" or "--nofull" or "--bekci-hizli" or "--istek-test" || a.StartsWith("--test-saat="))) i.ArgumentList.Add(a);
            i.ArgumentList.Add("--yeniden");
            var p = Process.Start(i);
            Native.AllowSetForegroundWindow(p.Id); // das neue Programm darf sich nach vorne holen
        }
        catch (Exception e) { Rep.Log($"Yeniden açılamadı: {e.Message}"); return; }
        Quit($"Yeniden açılıyor: {why}");
    }
}

/// Hält den Speicher im Dauerbetrieb klein (Bilder und Texte aus dem Zeichnen wirklich freigeben)
static class Bellek
{
    static System.Threading.Timer _t;
    public static void Start(bool log) => _t = new System.Threading.Timer(_ =>
    {
        var vorher = GC.GetTotalMemory(false) >> 20;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        if (!log) return;
        using var p = Process.GetCurrentProcess();
        Rep.Log($"Bellek: yönetilen {vorher} → {GC.GetTotalMemory(false) / 1048576.0:0.0} MB, özel {p.PrivateMemorySize64 >> 20} MB, çalışma {p.WorkingSet64 >> 20} MB, handle {p.HandleCount}");
    }, null, 60000, log ? 60000 : 600000);
}

/// Prüfausgabe beim Bauen: nachgestellte Ereignisse und die echten des Testrechners
static class WinTest
{
    static string AygitTest()
    {
        var l = Aygit.Liste();
        var a = new System.Collections.Generic.Dictionary<string, string>(l);
        var k = l.First();
        a.Remove(k.Key);
        a["TEST"] = "Deneme [klavye]";
        return $"--- Aygıtlar: {l.Count}\n{string.Join("\n", Aygit.Fark(a, l))}\n{string.Join("\n", l.Values.OrderBy(x => x).Take(60))}";
    }

    public static string Run()
    {
        static string T(string p, int id, int lv, params (string, string)[] d)
        {
            var x = new System.Collections.Generic.Dictionary<string, string>();
            foreach (var (k, v) in d) x[k] = v;
            var r = WinOlay.Aciklama(p, id, lv, new DateTime(2026, 12, 24, 17, 27, 0), x);
            return r == null ? "-" : $"{(r.Onemli ? "!" : ".")} {r.Metin}";
        }
        const string kp = "Microsoft-Windows-Kernel-Power", wu = "Microsoft-Windows-WindowsUpdateClient";
        return string.Join("\n",
            T(kp, 41, 1, ("BugcheckCode", "278"), ("PowerButtonTimestamp", "0")),
            T(kp, 41, 1, ("BugcheckCode", "0"), ("PowerButtonTimestamp", new DateTime(2026, 12, 24, 16, 26, 50, DateTimeKind.Utc).ToFileTimeUtc().ToString())),
            T(kp, 41, 1, ("BugcheckCode", "0"), ("PowerButtonTimestamp", "0"), ("LongPowerButtonPressDetected", "true")),
            T(kp, 41, 1, ("BugcheckCode", "0"), ("PowerButtonTimestamp", "0"), ("SleepInProgress", "0")),
            T("User32", 1074, 4, ("0", @"C:\Windows\servicing\TrustedInstaller.exe (MUSLIMGEMEINDE)"), ("4", "Neu starten"), ("6", "GEHEIM")),
            T("User32", 1074, 4, ("0", @"C:\Windows\SystemApps\StartMenuExperienceHost.exe (MUSLIMGEMEINDE)"), ("4", "Herunterfahren")),
            T(wu, 19, 4, ("updateTitle", "2026-12 Kumulatives Update (KB5099999)")),
            T(wu, 19, 4, ("updateTitle", "Security Intelligence-Update KB2267602")),
            T(wu, 20, 2, ("updateTitle", "2026-12 Update"), ("errorCode", "0x80073712")),
            "", "--- echte Ereignisse dieses Rechners (72 h)", WinOlay.Ozet(72), "", Olay.Gpu(), "", AygitTest(), "", Clock.Test());
    }
}
