using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Vakit;

/// Donma-Bekçisi: prüft jede Minute, ob sich das Bild auf dem Bildschirm wirklich bewegt (der Countdown
/// ändert sich jede Sekunde). Steht es still: zuerst neu zeichnen, dann das Programm neu öffnen.
/// Läuft in einem eigenen Thread, damit er auch dann arbeitet, wenn die Anzeige selbst hängt.
static class Bekci
{
    static bool _said, _failed, _still, _unread;
    static bool _fast;

    public static void Start(string[] args)
    {
        _fast = args.Contains("--bekci-hizli");
        new Thread(Loop) { IsBackground = true, Name = "Bekci" }.Start();
    }

    static void Loop()
    {
        Thread.Sleep(_fast ? 8000 : 30000);
        while (true)
        {
            try { Check(); } catch (Exception e) { Rep.Log($"Bekçi hatası: {e.Message}"); }
            Thread.Sleep(_fast ? 8000 : 60000);
        }
    }

    /// true = bewegt sich, false = steht, null = nicht beurteilbar
    static bool? Moving()
    {
        if (!Ekran.Full || Native.FindCover() != null || Native.Foreground() is "yok" or "LockApp.exe") return null;
        using var k = new Kamera();
        var a = k.Bild();
        if (a == null) return null;
        for (var i = 0; i < 4; i++)
        {
            Thread.Sleep(1100);
            var b = k.Bild();
            if (b == null) return null;
            var n = 0;
            for (var j = 0; j < a.Length && n < 12; j++) if (Math.Abs(a[j] - b[j]) > 8) n++;
            if (n >= 12) return true;
        }
        return Kayit.Active ? null : false;
    }

    static void Check()
    {
        if (Kayit.Active) return; // während einer Aufnahme warten
        var m = Moving();
        if (m == null && Kayit.Active) return;
        if (m == null)
        {
            if (!_unread) Rep.Log("Görüntü kontrolü: şu an bakılamıyor (tam ekran değil, önünde pencere var veya kilitli)");
            _unread = true;
            return;
        }
        _unread = false;
        if (m == true)
        {
            if (!_said) Rep.Log("Görüntü kontrolü: hareketli ✓");
            if (_still) Rep.Log("Görüntü yeniden hareket ediyor ✓");
            _said = true;
            _still = _failed = false;
            After(true);
            return;
        }
        _said = true;
        // Zweite Messung, um sicher zu sein
        if (Moving() != false) return;
        if (!_still)
        {
            _still = true;
            Prefs.Count("st_donma");
            Rep.Log($"⚠️ GÖRÜNTÜ DURDU (monitör: {Olay.Monitor}, etkin pencere: {Native.Foreground()}, çizim: {Olay.Report()})");
        }
        if (After(false)) return;
        if (_failed) return; // Neustart hat nicht geholfen: Bildschirmseite, nicht das Programm
        Rep.Log("Ekran yeniden çizdiriliyor");
        Ekran.Refresh();
        Thread.Sleep(2500);
        if (Moving() == true)
        {
            Rep.Log("Yeniden çizdirme düzeltti ✓");
            _still = false;
            _ = Rep.Freeze("Ekran durdu, düzeldi", "Ekrandaki görüntü durmuştu. Yeniden çizdirme düzeltti.");
            return;
        }
        // Höchstens alle 30 Minuten neu öffnen
        if (Prefs.Date("bk_last") is { } l && DateTime.Now - l < TimeSpan.FromMinutes(30) && DateTime.Now > l) return;
        Prefs.Set("bk_last", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss"));
        Prefs.Set("bk_wait", true);
        Program.Restart("Görüntü durdu");
    }

    /// Nach einem Neustart: Ergebnis melden. true = Neustart hat das Standbild nicht behoben.
    static bool After(bool ok)
    {
        var req = Prefs.Int("res_wait");
        if (req > 0)
        {
            Prefs.Remove("res_wait");
            _ = Rep.Answer(req, ok ? "Program yeniden açıldı, ekran hareket ediyor ✓" : "Program yeniden açıldı ama ekrandaki görüntü duruyor.");
        }
        if (!Prefs.Bool("bk_wait", false)) return false;
        Prefs.Remove("bk_wait");
        Rep.Log(ok ? "Yeniden açma düzeltti ✓" : "Yeniden açma düzeltmedi: sorun ekran tarafında (TV kapalı veya bağlantı)");
        _ = ok ? Rep.Freeze("Ekran durdu, düzeldi", "Ekrandaki görüntü durmuştu. Program kendini yeniden açtı, şimdi hareket ediyor.")
               : Rep.Freeze("Ekran duruyor", "Ekrandaki görüntü durdu. Program kendini yeniden açtı ama görüntü hâlâ duruyor. TV kapalı olabilir.");
        _failed = !ok;
        return !ok;
    }
}
