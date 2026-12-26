using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Vakit;

/// Protokoll: lokales Log, Fehlermeldungen, Absturz-Erkennung, Tagesbericht um 02:00 (GitHub, privates Repo).
static class Rep
{
    const string Repo = "kerimbaran91/Vakitler-Protokoll";
    static readonly object Lock = new();
    static readonly List<string> Recent = new();
    static DateTime _started = DateTime.Now;
    static System.Threading.Timer _beat;
    static bool _ready, _ci;
    static int _sending;
    /// Kurzer Hinweis auf dem Bildschirm (von „Protokol gönder“)
    public static volatile string Notice;
    public static bool Enabled => Gizli.Token.Length > 0 && !_ci;
    public static string Device => Environment.MachineName;
    static string LogFile => Path.Combine(Prefs.Dir, "protokol.txt");
    static string Flag => Path.Combine(Prefs.Dir, "calisiyor.txt");
    static string Iso(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss.ffffff");
    static string Day(DateTime d) => d.ToString("yyyy-MM-dd");
    static string V => Surum.AppVersion;

    // ---------------- Lokales Log ----------------

    public static void Log(string msg)
    {
        if (!_ready) return;
        var line = $"{DateTime.Now:yyyy-MM-ddTHH:mm:ss} {msg}";
        lock (Lock)
        {
            Recent.Add(line);
            if (Recent.Count > 80) Recent.RemoveAt(0);
            try
            {
                var f = new FileInfo(LogFile);
                if (f.Exists && f.Length > 300 * 1024) File.Move(LogFile, Path.Combine(Prefs.Dir, "protokol_eski.txt"), true);
                // Sofort auf die Platte schreiben, damit bei Stromausfall die letzten Zeilen erhalten bleiben
                using var fs = new FileStream(LogFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite, 4096, FileOptions.WriteThrough);
                fs.Write(Encoding.UTF8.GetBytes(line + "\n"));
                fs.Flush(true);
            }
            catch { }
        }
    }

    static string Tail(int n)
    {
        lock (Lock)
            try { return string.Join("\n", File.ReadAllLines(LogFile).TakeLast(n).Select(l => l.Replace("\0", ""))); }
            catch { return string.Join("\n", Recent.TakeLast(n)); }
    }

    /// Bildschirm-Ereignis: notieren und gesammelt melden (höchstens alle 2 Std., 4 pro Tag).
    static int _evBusy;
    public static void Event(string msg)
    {
        if (!_ready) return;
        Log($"👁 {msg}");
        Prefs.Count("st_events");
        if (!Enabled || Interlocked.Exchange(ref _evBusy, 1) == 1) return;
        var now = DateTime.Now;
        var n = Prefs.Str("ev_day") == Day(now) ? Prefs.Int("ev_n") : 0;
        if (n >= 4 || Prefs.Date("ev_last") is { } last && (now - last).TotalMinutes < 120) { _evBusy = 0; return; }
        After(90, async () =>
        {
            _evBusy = 0;
            Prefs.Set("ev_day", Day(now));
            Prefs.Set("ev_n", n + 1);
            Prefs.Set("ev_last", Iso(now));
            await Issue($"👁 Ekran olayı: {msg} (v{V})", $"Titremeye yol açabilecek bir olay görüldü.\n\n{StatusTable(80)}");
        });
    }

    static void After(int secs, Func<Task> f) => _ = Task.Run(async () =>
    {
        await Task.Delay(secs * 1000);
        try { await f(); } catch (Exception e) { Log($"Rapor hatası: {e.Message}"); }
    });

    // ---------------- Start ----------------

    public static void Init(string[] args)
    {
        _ready = true;
        _ci = args.Contains("--ci") || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true"; // Testrechner meldet nie etwas
        _started = DateTime.Now;
        Log($"Başladı v{V} {string.Join(' ', args)}");
        Prefs.Count("st_starts");
        if (Prefs.Str("eskiAyarlar") != null) { Log("Eski programın ayarları alındı"); Prefs.Remove("eskiAyarlar"); }

        // Lief das Programm vorher, ohne sauber beendet zu werden?
        if (File.Exists(Flag))
        {
            DateTime? last = null;
            try { last = Prefs.ParseDate(File.ReadAllText(Flag).Trim()); } catch { }
            var boot = DateTime.Now.AddMilliseconds(-Environment.TickCount64);
            if (last < boot)
            {
                Log($"Önceki kapanış: bilgisayar kapandı veya yeniden başladı (son sinyal {last:yyyy-MM-dd HH:mm:ss})");
                Prefs.Count("st_reboots");
            }
            else
            {
                Log($"Önceki çalışma beklenmedik şekilde sona erdi (son sinyal {last:yyyy-MM-dd HH:mm:ss})");
                Prefs.Count("st_crashes");
                var tail = Tail(50);
                var by = args.Contains("--watchdog") ? "bekçi görevi" : args.Contains("--autostart") ? "Windows açılışı" : "elle / kurulum";
                After(30, () => Issue($"💥 Program çöktü ve yeniden başladı (v{V})",
                    $"Önceki çalışma düzgün kapanmadı.\n\n- Son sinyal: `{last:yyyy-MM-dd HH:mm:ss}`\n- Yeniden başlatan: {by}\n{Info(false)}\n\n<details><summary>Son 50 satır protokol</summary>\n\n```\n{tail}\n```\n</details>"));
            }
        }
        CheckUpdateResult();
        if (_ci) return;
        Heartbeat();
        _beat = new System.Threading.Timer(_ => { Heartbeat(); _ = CheckDaily(); }, null, 60000, 60000);
    }

    static void Heartbeat() { try { File.WriteAllText(Flag, Iso(DateTime.Now)); } catch { } }

    /// Beim gewollten Beenden (Çıkış, Update, Neustart): kein Absturz.
    public static void CleanExit(string why)
    {
        if (!_ready) return;
        Log($"Kapanıyor: {why}");
        _beat?.Dispose();
        try { File.Delete(Flag); } catch { }
    }

    // ---------------- Fehler ----------------

    public static void Error(Exception e)
    {
        if (!_ready || e == null) return;
        var first = $"{e.GetType().Name}: {e.Message}".Split('\n')[0].Trim();
        var key = first.Length > 120 ? first[..120] : first;
        Log($"HATA: {key}");
        Prefs.Count("st_errors");
        lock (Lock)
        {
            var list = Prefs.Map("st_errlist");
            list[key] = (int.Parse(list.GetValueOrDefault(key, "0")) + 1).ToString();
            if (list.Count <= 10) Prefs.SetMap("st_errlist", list);
            // Gleiche Meldung höchstens alle 6 Stunden, insgesamt max. 20 pro Tag
            var now = DateTime.Now;
            var sent = Prefs.Map("err_sent");
            if (Prefs.ParseDate(sent.GetValueOrDefault(key)) is { } l && now - l < TimeSpan.FromHours(6)) return;
            var n = Prefs.Str("err_day") == Day(now) ? Prefs.Int("err_day_n") : 0;
            if (n >= 20) return;
            Prefs.Set("err_day", Day(now));
            Prefs.Set("err_day_n", n + 1);
            foreach (var k in sent.Where(p => Prefs.ParseDate(p.Value) is not { } d || now - d > TimeSpan.FromDays(2)).Select(p => p.Key).ToList()) sent.Remove(k);
            sent[key] = Iso(now);
            Prefs.SetMap("err_sent", sent);
        }
        var sh = first.Length > 70 ? first[..70] + "…" : first;
        var stack = string.Join("\n", e.ToString().Split('\n').Take(25));
        _ = Issue($"⚠️ Hata: {sh} (v{V})",
            $"```\n{first}\n```\n\n<details><summary>Stack</summary>\n\n```\n{stack}\n```\n</details>\n{Info(false)}\n\n<details><summary>Son 30 satır protokol</summary>\n\n```\n{Tail(30)}\n```\n</details>");
    }

    public static void Offline() => Prefs.Count("st_offline");

    // ---------------- Tagesbericht 02:00 ----------------

    static async Task CheckDaily()
    {
        if (!Enabled || Interlocked.Exchange(ref _sending, 1) == 1) return;
        try
        {
            var b = Prayer.NowBerlin;
            var today = Day(b);
            if (Prefs.Str("lastDaily") == null)
            {
                // Erster Start: ab jetzt zählen, erster Bericht in der nächsten Nacht
                Prefs.Set("lastDaily", today);
                Prefs.Set("st_since", Iso(DateTime.Now));
                return;
            }
            if (b.Hour < 2 || Prefs.Str("lastDaily") == today) return;
            if (Prefs.Date("dailyTry") is { } l && DateTime.Now - l < TimeSpan.FromMinutes(10)) return;
            Prefs.Set("dailyTry", Iso(DateTime.Now));
            if (!await SendDaily(today, b)) return;
            Prefs.Set("lastDaily", today);
            Prefs.Remove("st_starts", "st_errors", "st_crashes", "st_reboots", "st_offline", "st_events", "st_errlist", "st_updates", "st_donma");
            Olay.Reset();
            Yuk.Reset();
            Prefs.Set("st_since", Iso(DateTime.Now));
            Log("Günlük rapor gönderildi");
        }
        catch (Exception e) { Log($"Günlük rapor hatası: {e.Message}"); }
        finally { _sending = 0; }
    }

    public static string DailyBody(string today, DateTime b)
    {
        static int G(string k) => Prefs.Int(k);
        var errs = Prefs.Map("st_errlist");
        var ups = Prefs.List("st_updates");
        var up = DateTime.Now - _started;
        var left = Diyanet.DaysLeft(b);
        var status = G("st_errors") + G("st_crashes") == 0 ? "✅ Her şey yolunda" : $"⚠️ Dikkat: {G("st_errors")} hata, {G("st_crashes")} çökme";
        if (G("st_donma") > 0) status += $" · ⚠️ ekran {G("st_donma")} kez durdu";
        if (left < 7) status += $" · ⚠️ Diyanet tablosu {left} gün sonra bitiyor";
        using var p = Process.GetCurrentProcess();
        var s = new StringBuilder();
        s.Append($"### {status}\n\n**Rapor:** {today}{(b.Hour > 3 ? " (gecikmeli – bilgisayar 02:00'de kapalıydı)" : "")}\n");
        s.Append($"**Dönem:** {(Prefs.Date("st_since") is { } since ? since.ToString("yyyy-MM-dd HH:mm") : "-")} → şimdi\n\n| | |\n|---|---|\n");
        s.Append($"| Sürüm | v{V} |\n| Aralıksız çalışma | {(int)up.TotalHours} sa {up.Minutes} dk |\n| Başlatma sayısı | {G("st_starts")} |\n");
        s.Append($"| Bilgisayar yeniden başladı / kapandı | {G("st_reboots")} |\n| Çökme (bekçi yeniden başlattı) | {G("st_crashes")} |\n| Hata | {G("st_errors")} |\n");
        s.Append($"| İnternet yoktu | {(G("st_offline") == 0 ? "hiç" : $"yaklaşık {G("st_offline") * 10} dk")} |\n| Güncelleme | {(ups.Count == 0 ? "yok" : string.Join(", ", ups))} |\n");
        s.Append($"| Bellek (program) | {p.WorkingSet64 >> 20} MB (en fazla {p.PeakWorkingSet64 >> 20} MB) |\n| Vakit kaynağı | {Kaynak()} |\n| PC saati | {Clock.Report()} |\n");
        s.Append($"| Ekran olayı | {G("st_events")} |\n| Çizim | {Olay.Report()} |\n| İşlemci | {Yuk.Report()} |\n| Ekran durdu (donma bekçisi) | {G("st_donma")} |\n{Info(true)}\n");
        if (errs.Count > 0) s.Append("\n**Hatalar:**\n" + string.Concat(errs.Select(e => $"- `{e.Key}` ×{e.Value}\n")));
        s.Append($"\n**Windows olayları (son 24 saat):**\n```\n{WinOlay.Ozet(24)}\n```\n");
        s.Append($"\n**Ekran kartı, sıcaklık:**\n```\n{Olay.Gpu()}\n```\n");
        s.Append($"\n<details><summary>Son 200 satır protokol</summary>\n\n```\n{Tail(200)}\n```\n</details>\n");
        return s.ToString();
    }

    static async Task<bool> SendDaily(string today, DateTime b)
    {
        var body = DailyBody(today, b);
        var key = $"issue_{b.Year}-{b.Month}";
        var mon = $"{L.Months[b.Month - 1]} {b.Year}";
        var title = $"📋 Günlük raporlar – {mon}";
        var num = Prefs.Int(key);
        if (num == 0) num = await FindIssue(title);
        if (num == 0) num = await Issue(title, $"Bu kayıtta {mon} ayının günlük raporları yorum olarak toplanır.");
        if (num == 0) return false;
        Prefs.Set(key, num);
        return await Comment(num, body);
    }

    static string Kaynak()
    {
        var b = Prayer.NowBerlin;
        return Diyanet.Has(b.Year, b.Month, b.Day)
            ? $"Diyanet tablosu (son gün {Diyanet.Last}, {Diyanet.DaysLeft(b)} gün kaldı)"
            : "Diyanet tablosu bugünü içermiyor → yedek (geçen yıl / hesaplama)";
    }

    /// Menü: „Protokol gönder“
    public static async Task Manual()
    {
        Notice = "Protokol gönderiliyor…";
        var n = await Task.Run(() => Issue($"📨 Elle gönderilen protokol (v{V})",
            $"Bu protokol programın menüsünden elle gönderildi.\n\n**Ekran kartı:**\n```\n{Olay.Gpu()}\n```\n\n{StatusTable(200)}"));
        Log(n > 0 ? $"Elle protokol gönderildi #{n}" : "Elle protokol gönderilemedi");
        Notice = n > 0 ? "Protokol gönderildi ✓" : "Protokol gönderilemedi (internet?)";
        await Task.Delay(5000);
        Notice = null;
    }

    static string StatusTable(int lines)
    {
        static int G(string k) => Prefs.Int(k);
        var up = DateTime.Now - _started;
        using var p = Process.GetCurrentProcess();
        return $"| | |\n|---|---|\n| Sürüm | v{V} |\n| Aralıksız çalışma | {(int)up.TotalHours} sa {up.Minutes} dk |\n" +
            $"| Bugün başlatma / çökme / hata | {G("st_starts")} / {G("st_crashes")} / {G("st_errors")} |\n| Bellek (program) | {p.WorkingSet64 >> 20} MB |\n" +
            $"| Vakit kaynağı | {Kaynak()} |\n| PC saati | {Clock.Report()} |\n| Ekran olayı | {G("st_events")} |\n| Çizim | {Olay.Report()} |\n| İşlemci | {Yuk.Report()} |\n" +
            $"| Ekran durdu (donma bekçisi) | {G("st_donma")} |\n| Monitör (Windows'a göre) | {Olay.Monitor} |\n{Info(true)}\n\n" +
            $"<details><summary>Son {lines} satır protokol</summary>\n\n```\n{Tail(lines)}\n```\n</details>\n";
    }

    // ---------------- Update-Berichte ----------------

    public static void UpdateStarted(string from, string to)
    {
        Log($"Güncelleme başlıyor: v{from} → {to}");
        Prefs.Set("upd_pending", JsonSerializer.Serialize(new Dictionary<string, string> { ["from"] = from, ["to"] = to, ["at"] = Iso(DateTime.Now) }));
        Prefs.Add("st_updates", $"{from} → {to}");
    }

    public static void UpdateFailed(string to, string reason)
    {
        Log($"Güncelleme hatası ({to}): {reason}");
        var key = $"{to} {Day(DateTime.Now)}";
        if (Prefs.Str("upd_fail_sent") == key) return;
        Prefs.Set("upd_fail_sent", key);
        _ = Issue($"❌ Güncelleme başarısız: v{V} → {to}",
            $"Güncelleme yapılamadı. Program eski sürümle çalışmaya devam ediyor ve 10 dakika sonra tekrar deneyecek.\n\n**Sebep:** `{reason}`\n\n{StatusTable(40)}");
    }

    static void CheckUpdateResult()
    {
        var lastVer = Prefs.Str("lastVersion");
        Prefs.Set("lastVersion", V);
        if (Prefs.Str("upd_pending") == null)
        {
            if (lastVer != null && lastVer != V)
            {
                Log($"Yeni sürüm çalışıyor: v{lastVer} → v{V}");
                After(20, () => Issue($"✅ Güncelleme başarılı: v{lastVer} → v{V}", $"Program yeni sürümle başladı.\n\n{StatusTable(40)}"));
            }
            return;
        }
        var j = Prefs.Map("upd_pending");
        Prefs.Remove("upd_pending");
        var to = j.GetValueOrDefault("to", "").Replace("v", "");
        var from = j.GetValueOrDefault("from", "");
        var secs = Prefs.ParseDate(j.GetValueOrDefault("at")) is { } at ? $" (ekran yaklaşık {(int)(DateTime.Now - at).TotalSeconds} saniye kapalıydı)" : "";
        if (to == V)
        {
            Log($"Güncelleme başarılı: v{from} → v{V}");
            After(20, () => Issue($"✅ Güncelleme başarılı: v{from} → v{V}", $"Güncelleme kuruldu ve program yeni sürümle yeniden başladı{secs}.\n\n{StatusTable(40)}"));
        }
        else
        {
            Log($"Güncelleme tamamlanmadı: hedef v{to}, çalışan v{V}");
            After(20, () => Issue($"❌ Güncelleme tamamlanmadı: v{from} → v{to}",
                $"Kurulum başlatıldı ama program hâlâ eski sürümle (v{V}) açıldı. Kurulum yarıda kalmış olabilir. Program 10 dakika sonra tekrar deneyecek.\n\n{StatusTable(60)}"));
        }
    }

    static string _os;
    static string Os()
    {
        if (_os != null) return _os;
        var n = "Windows";
        try { n = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName", n)?.ToString() ?? n; } catch { }
        var v = Environment.OSVersion.Version;
        if (v.Build >= 22000) n = n.Replace("Windows 10", "Windows 11"); // Windows 11 nennt sich in der Registry weiter „10“
        return _os = $"\"{n}\" {v.Major}.{v.Minor} (Build {v.Build})";
    }
    static string Info(bool table) => table
        ? $"| Bilgisayar | {Device} · {Os()} · {Environment.ProcessorCount} çekirdek |"
        : $"\n- Bilgisayar: `{Device}`\n- Windows: `{Os()}`\n- İşlemci çekirdeği: {Environment.ProcessorCount}\n- Sürüm: v{V}\n- Zaman: {DateTime.Now:yyyy-MM-ddTHH:mm:ss}";

    // ---------------- GitHub ----------------

    static async Task<(int code, string body, DateTime? date)> Api(HttpMethod m, string path, object data = null, int secs = 20)
    {
        using var cts = new CancellationTokenSource(secs * 1000);
        using var q = new HttpRequestMessage(m, $"https://api.github.com/repos/{Repo}/{path}");
        q.Headers.TryAddWithoutValidation("Authorization", $"Bearer {Gizli.Token}");
        q.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        if (data != null) q.Content = new StringContent(JsonSerializer.Serialize(data), Encoding.UTF8, "application/json");
        using var r = await Net.Http.SendAsync(q, cts.Token);
        return ((int)r.StatusCode, await r.Content.ReadAsStringAsync(cts.Token), r.Headers.Date?.UtcDateTime);
    }

    static async Task<int> Issue(string title, string body, bool test = false)
    {
        if (!Enabled && !test) return 0;
        try
        {
            var r = await Api(HttpMethod.Post, "issues", new { title, body });
            if (r.code == 201) return JsonDocument.Parse(r.body).RootElement.GetProperty("number").GetInt32();
            Log($"Protokol gönderilemedi: {r.code}");
        }
        catch (Exception e) { Log($"Protokol gönderilemedi: {e.Message}"); }
        return 0;
    }

    static async Task<bool> Comment(int num, string body)
    {
        try
        {
            var r = await Api(HttpMethod.Post, $"issues/{num}/comments", new { body });
            if (r.code == 201) return true;
            Log($"Rapor gönderilemedi: {r.code}");
        }
        catch (Exception e) { Log($"Rapor gönderilemedi: {e.Message}"); }
        return false;
    }

    static async Task<int> FindIssue(string title)
    {
        try
        {
            var r = await Api(HttpMethod.Get, "issues?state=all&per_page=50");
            if (r.code == 200)
                foreach (var i in JsonDocument.Parse(r.body).RootElement.EnumerateArray())
                    if (i.GetProperty("title").GetString() == title && !i.TryGetProperty("pull_request", out _)) return i.GetProperty("number").GetInt32();
        }
        catch { }
        return 0;
    }

    /// Offene Anfragen „🎬 Kayıt iste: <PC>“, „📷 Resim iste: <PC>“ bzw. „🔄 Yeniden aç: <PC>“ (höchstens 60 Min. alt, jede nur einmal).
    public static async Task<(int rec, int pic, int restart)> Requests(string pc)
    {
        int rec = 0, pic = 0, res = 0;
        try
        {
            var r = await Api(HttpMethod.Get, "issues?state=open&per_page=20");
            if (r.code != 200) return (0, 0, 0);
            var now = r.date ?? DateTime.UtcNow;
            foreach (var i in JsonDocument.Parse(r.body).RootElement.EnumerateArray())
            {
                var t = i.GetProperty("title").GetString();
                var n = i.GetProperty("number").GetInt32();
                if ((now - i.GetProperty("created_at").GetDateTime().ToUniversalTime()).TotalMinutes > 60) continue;
                if (t == $"🎬 Kayıt iste: {pc}" && n > Math.Max(rec, Prefs.Int("rec_req"))) rec = n;
                if (t == $"📷 Resim iste: {pc}" && n > Math.Max(pic, Prefs.Int("pic_req"))) pic = n;
                if (t == $"🔄 Yeniden aç: {pc}" && n > Math.Max(res, Prefs.Int("res_req"))) res = n;
            }
            // Vor der Ausführung merken, damit nie eine Schleife entsteht
            if (res > 0) Prefs.Set("res_req", res);
            else if (pic > 0) Prefs.Set("pic_req", pic);
            else if (rec > 0) Prefs.Set("rec_req", rec);
        }
        catch { } // offline: beim nächsten Mal
        return (res > 0 || pic > 0 ? 0 : rec, res > 0 ? 0 : pic, res);
    }

    public static async Task Answer(int n, string text)
    {
        await Comment(n, $"{text}\n\n**Windows olayları (son 24 saat):**\n```\n{WinOlay.Ozet(24)}\n```\n\n**Ekran kartı, sıcaklık:**\n```\n{Olay.Gpu()}\n```\n\n{StatusTable(80)}");
        try { await Api(HttpMethod.Patch, $"issues/{n}", new { state = "closed" }); } catch { }
    }

    /// Wichtige Windows-Ereignisse (Absturz, Abschalten, Update …), höchstens 6 pro Tag
    public static async Task Windows(string title, string list, bool ozet)
    {
        if (!Enabled) return;
        var d = Day(DateTime.Now);
        var n = Prefs.Str("wn_day") == d ? Prefs.Int("wn_n") : 0;
        if (n >= 6) return;
        Prefs.Set("wn_day", d);
        Prefs.Set("wn_n", n + 1);
        var t = title.Length > 110 ? title[..110] + "…" : title;
        await Issue($"🪟 Windows: {t} (v{V})", $"{(ozet ? "Windows kayıtlarından okunan son 3 gün:" : "Windows önemli bir olay yazdı:")}\n\n```\n{list}\n```\n\n**Ekran kartı, sıcaklık:**\n```\n{Olay.Gpu()}\n```\n\n{StatusTable(60)}");
    }

    /// Bericht der Donma-Bekçisi (höchstens 4 pro Tag)
    public static async Task Freeze(string title, string text)
    {
        var d = Day(DateTime.Now);
        var n = Prefs.Str("fr_day") == d ? Prefs.Int("fr_n") : 0;
        if (n >= 4 || !Enabled) return;
        Prefs.Set("fr_day", d);
        Prefs.Set("fr_n", n + 1);
        await Issue($"🧊 {title} (v{V})", $"{text}\n\n**Ekran kartı:**\n```\n{Olay.Gpu()}\n```\n\n{StatusTable(80)}");
    }

    // ---------------- Aufnahmen ----------------

    /// Alle fünf Gebetszeiten (Güneş nur bei Auffälligkeit). Saubere kommen als Kommentar in den Monats-Eintrag,
    /// auffällige zusätzlich als eigener Eintrag (max. 2 pro Tag). Ohne Internet wird es später erneut versucht.
    public static async Task Recording(string file, string name, string vakit, string text, bool suspicious, bool force)
    {
        try
        {
            if (Gizli.Token.Length == 0 || _ci && !force) return;
            if (vakit == "gunes" && !suspicious && !force) return;
            var data = await File.ReadAllBytesAsync(file);
            string up = null;
            foreach (var wait in new[] { 0, 1, 5, 15, 60 })
            {
                if (wait > 0) await Task.Delay(TimeSpan.FromMinutes(force ? wait / 60.0 : wait));
                up = await Upload(data, $"kayit/{(force ? "test-" : "")}{name}");
                if (up.StartsWith("video: ")) break;
            }
            var b = Prayer.NowBerlin;
            var day = Day(b);
            var tr = L.Tr[Math.Max(0, Array.IndexOf(Prayer.Keys, vakit))];
            if (suspicious && !force)
            {
                var n = Prefs.Str("rec_day") == day ? Prefs.Int("rec_n") : 0;
                if (n < 2)
                {
                    Prefs.Set("rec_day", day);
                    Prefs.Set("rec_n", n + 1);
                    await Issue($"🎥 {(text.StartsWith("RESİM") ? "RESİM DURMUŞ" : "TİTREME")}: {vakit} kaydı {day} (v{V})", $"{text}\n\n{up}\n\n{StatusTable(80)}");
                }
            }
            // Sammel-Eintrag des Monats
            var key = force ? "vid_test" : $"vid_{b:yyyy-MM}";
            var title = $"🎥 Vakit videoları – {(force ? "TEST" : $"{L.Months[b.Month - 1]} {b.Year}")}";
            var num = Prefs.Int(key);
            if (num == 0) num = await FindIssue(title);
            if (num == 0) num = await Issue(title, "Her vakit geçişinin 10 saniyelik ekran kaydı burada yorum olarak toplanır. Videolar yaklaşık 2–3 hafta saklanır.", force);
            if (num == 0) return;
            Prefs.Set(key, num);
            await Comment(num, $"{(suspicious ? "⚠️" : "✅")} **{tr}** · {name[..10]} {name[11..16].Replace('-', ':')} · v{V}\n\n{text}\n\n{up}");
        }
        catch (Exception e) { Log($"Kayıt gönderilemedi: {e.Message}"); }
    }

    public static async Task<string> Upload(string file, string path) => await Upload(await File.ReadAllBytesAsync(file), path);

    // Videos liegen in Wochen-Zweigen (video-JJJJ-AA-GG = Montag), damit alte Wochen vollständig gelöscht werden können.
    const string Kok = "6b89cddc2ff6b1e78fb20bdf7378c21291af8b4c"; // erster, fast leerer Stand des Protokoll-Repos

    public static async Task<string> Upload(byte[] data, string path)
    {
        string up;
        var ne = path.EndsWith(".avi") ? "video" : "resim";
        try
        {
            var t = Prayer.NowBerlin.Date;
            var branch = $"video-{t.AddDays(-(((int)t.DayOfWeek + 6) % 7)):yyyy-MM-dd}";
            var body = new { message = $"Kayıt {path}", content = Convert.ToBase64String(data), branch };
            var r = await Api(HttpMethod.Put, $"contents/{path}", body, 120);
            if (r.code == 404)
            {
                // Neue Woche: Zweig anlegen und alte Wochen aufräumen
                var c = await Api(HttpMethod.Post, "git/refs", new { @ref = $"refs/heads/{branch}", sha = Kok });
                if (c.code != 201) Log($"Video dalı açılamadı: {c.code}");
                r = await Api(HttpMethod.Put, $"contents/{path}", body, 120);
                try { await Temizle(t); } catch (Exception e) { Log($"Eski videolar silinemedi: {e.Message}"); }
            }
            if (r.code is 422 or 409)
            {
                // Datei mit diesem Namen gibt es schon (oder gleichzeitiger Upload): mit Sekunden im Namen erneut
                path = path.Insert(path.LastIndexOf('.'), $"_{DateTime.Now:HHmmss}");
                r = await Api(HttpMethod.Put, $"contents/{path}", new { body.message, body.content, body.branch }, 120);
            }
            up = r.code == 201 ? $"{ne}: `{path}` ({branch})" : $"{ne} gönderilemedi ({r.code})";
        }
        catch (Exception e) { up = $"{ne} gönderilemedi ({e.Message})"; }
        Log($"Kayıt: {up}");
        return up;
    }

    /// Wochen-Zweige löschen, deren Montag mehr als 21 Tage zurückliegt. Rührt nur Zweige „video-JJJJ-AA-GG“ an.
    static async Task Temizle(DateTime today)
    {
        var r = await Api(HttpMethod.Get, "git/matching-refs/heads/video-");
        if (r.code != 200) return;
        foreach (var x in JsonDocument.Parse(r.body).RootElement.EnumerateArray())
        {
            var n = x.GetProperty("ref").GetString();
            var m = System.Text.RegularExpressions.Regex.Match(n, @"^refs/heads/(video-(\d{4}-\d{2}-\d{2}))$");
            if (!m.Success || !DateTime.TryParseExact(m.Groups[2].Value, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var d)) continue;
            if ((today - d).TotalDays <= 21) continue;
            var k = await Api(HttpMethod.Delete, $"git/refs/heads/{m.Groups[1].Value}");
            Log($"Eski videolar silindi: {m.Groups[1].Value} ({k.code})");
        }
    }
}
