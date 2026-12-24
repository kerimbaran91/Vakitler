using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace Vakit;

/// Windows-Autostart
static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "NamazVakitleri";
    static string Cmd => $"\"{Environment.ProcessPath}\" --autostart";

    public static void Init()
    {
        // Beim ersten Start automatisch einschalten; danach nur den Pfad aktuell halten
        try
        {
            if (!Prefs.Bool("autostartInit", false)) { Prefs.Set("autostartInit", true); Set(true); }
            else if (Enabled) Set(true);
        }
        catch { }
    }
    public static bool Enabled
    {
        get { try { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) != null; } catch { return false; } }
    }
    public static void Set(bool v)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            if (v) k.SetValue(Name, Cmd); else k.DeleteValue(Name, false);
        }
        catch { }
    }

    /// Windows-Aufgabe: prüft alle 5 Minuten, ob das Programm läuft, und startet es sonst.
    public static void EnsureWatchdog()
    {
        if (Prefs.Str("watchdogVer") == Surum.AppVersion) return;
        try
        {
            var i = new ProcessStartInfo("schtasks") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var a in new[] { "/Create", "/F", "/SC", "MINUTE", "/MO", "5", "/TN", "NamazVakitleri Bekci", "/TR", $"\"{Environment.ProcessPath}\" --watchdog" }) i.ArgumentList.Add(a);
            using var p = Process.Start(i);
            var o = p.StandardOutput.ReadToEndAsync();
            var err = p.StandardError.ReadToEnd();
            p.WaitForExit(30000);
            Rep.Log($"Bekçi görevi: {(p.ExitCode == 0 ? "kuruldu" : $"hata {p.ExitCode} {err}")}");
            if (p.ExitCode == 0) Prefs.Set("watchdogVer", Surum.AppVersion);
        }
        catch (Exception e) { Rep.Log($"Bekçi görevi kurulamadı: {e.Message}"); }
    }
}

/// Symbol neben der Uhr
static class Tray
{
    static WF.NotifyIcon _i;
    static System.Windows.Threading.DispatcherTimer _t;

    public static void Init()
    {
        using var s = typeof(Tray).Assembly.GetManifestResourceStream("tray.ico");
        _i = new WF.NotifyIcon { Icon = new System.Drawing.Icon(s), Visible = true };
        _i.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) Ekran.Win.SetFull(true); };
        var m = new WF.ContextMenuStrip();
        m.Opening += (_, e) => { Fill(m); e.Cancel = false; };
        Fill(m);
        _i.ContextMenuStrip = m;
        _t = new() { Interval = TimeSpan.FromSeconds(20) };
        _t.Tick += (_, _) => Tip();
        _t.Start();
        Tip();
    }

    static void Tip()
    {
        try
        {
            var s = Prayer.Status();
            var t = $"Namaz Vakitleri · {L.Tr[s.Next]} {Prayer.Hm(s.NextT)}{(s.Tomorrow ? " (yarın)" : "")}\n{L.Remain(s.SecsLeft)} kaldı";
            _i.Text = t.Length > 127 ? t[..127] : t;
        }
        catch { }
    }

    static void Fill(WF.ContextMenuStrip m)
    {
        m.Items.Clear();
        void Add(string t, Action a) => m.Items.Add(t, null, (_, _) => { try { a(); } catch (Exception e) { Rep.Error(e); } });
        void Sep() => m.Items.Add(new WF.ToolStripSeparator());
        static string C(bool v) => v ? "  ✓" : "";
        Add("Tam ekran", () => Ekran.Win.SetFull(true));
        Sep();
        Add("Protokol gönder", () => _ = Rep.Manual());
        Sep();
        Add("Ramazan modunu dene" + C(Ramazan.TestRamazan), () => Ramazan.SetTest(!Ramazan.TestRamazan, false));
        Add("Bayram ekranını dene" + C(Ramazan.TestBayram), () => Ramazan.SetTest(false, !Ramazan.TestBayram));
        Sep();
        Add("Windows ile başlat" + C(Autostart.Enabled), () => Autostart.Set(!Autostart.Enabled));
        Add("Hep önde" + C(Prefs.Front), () => { Prefs.Front = !Prefs.Front; Ekran.Win.ApplyFront(); });
        Add("Otomatik güncelle" + C(Prefs.AutoUpdate), () => { Prefs.AutoUpdate = !Prefs.AutoUpdate; if (Prefs.AutoUpdate) _ = Updater.Check(); });
        m.Items.Add(new WF.ToolStripMenuItem($"Sürüm {Surum.AppVersion}") { Enabled = false });
        Sep();
        Add("Çıkış", () => Program.Quit("Çıkış"));
    }

    public static void Remove() { try { if (_i != null) { _i.Visible = false; _i.Dispose(); } } catch { } }
}

/// Automatische Updates über GitHub Releases
static class Updater
{
    const string Repo = "kerimbaran91/Vakitler";
    /// Text auf dem Bildschirm während des Updates
    public static volatile string Status;
    static int _busy;
    static System.Threading.Timer _t;

    public static void Start() => _t = new System.Threading.Timer(_ => _ = Check(), null, 20000, 600000);

    public static bool Newer(string a, string b)
    {
        static int[] N(string s) => new string(s.Where(c => char.IsDigit(c) || c == '.').ToArray()).Split('.').Select(x => int.TryParse(x, out var v) ? v : 0).Concat(new int[4]).Take(4).ToArray();
        int[] x = N(a), y = N(b);
        for (var k = 0; k < 4; k++) if (x[k] != y[k]) return x[k] > y[k];
        return false;
    }

    public static async Task Check()
    {
        if (!Prefs.AutoUpdate) return;
        // Kurz vor einem Gebet nicht aktualisieren (Bildschirm wäre kurz schwarz)
        if (Kayit.Active || Prayer.Status().SecsLeft < 120) return;
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        string tag = null;
        try
        {
            using var cts = new CancellationTokenSource(20000);
            using var q = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repo}/releases/latest");
            q.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            using var r = await Net.Http.SendAsync(q, cts.Token);
            if (!r.IsSuccessStatusCode) return;
            using var j = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            tag = j.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!Newer(tag, Surum.AppVersion)) return;
            var asset = j.RootElement.GetProperty("assets").EnumerateArray().FirstOrDefault(a => a.GetProperty("name").GetString().EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            if (asset.ValueKind != JsonValueKind.Object) return;
            var file = Path.Combine(Path.GetTempPath(), $"NamazVakitleri_update_{tag}.exe");
            using (var d = await Net.Http.GetAsync(asset.GetProperty("browser_download_url").GetString(), HttpCompletionOption.ResponseHeadersRead))
            {
                if (!d.IsSuccessStatusCode) throw new InvalidOperationException($"İndirme hatası: HTTP {(int)d.StatusCode}");
                await using var f = File.Create(file);
                await d.Content.CopyToAsync(f);
            }
            long want = asset.GetProperty("size").GetInt64(), got = new FileInfo(file).Length;
            if (got < 1000000 || got != want) throw new InvalidOperationException($"Dosya eksik indi: {got} / {want} bayt");
            // Kurz vor einem Gebet nicht installieren (Download kann gedauert haben)
            if (Kayit.Active || Prayer.Status().SecsLeft < 120) return;
            Rep.UpdateStarted(Surum.AppVersion, tag);
            Status = "Güncelleniyor, birkaç saniye…";
            try { Process.Start(new ProcessStartInfo(file, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SPLASH=1") { UseShellExecute = false }); }
            catch (Exception e) { Prefs.Remove("upd_pending"); throw new InvalidOperationException($"Kurulum başlatılamadı: {e.Message}"); }
            await Task.Delay(400);
            Program.Quit($"Güncelleme {tag}");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException || e is IOException && tag == null) { Rep.Offline(); Status = null; }
        catch (Exception e) { Status = null; Rep.UpdateFailed(tag ?? "?", e.Message); }
        finally { _busy = 0; }
    }
}
