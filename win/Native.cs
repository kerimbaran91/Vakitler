using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Vakit;

/// Ein fremdes Fenster, das vor den Gebetszeiten liegt.
sealed record Cover(IntPtr Hwnd, string Exe, string Cls, string Rect)
{
    public override string ToString() => $"{Exe} [{Cls}] {Rect}";
}

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint Size, Time; }
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtrW(IntPtr h, int i);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
    [DllImport("user32.dll")] public static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr rgn, uint f);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT l);
    [DllImport("user32.dll")] public static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, uint f);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, uint a, out uint v, uint n);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint f, StringBuilder s, ref uint n);
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint f);

    static readonly uint Me = (uint)Environment.ProcessId;
    /// Hauptfenster (gesetzt von Ekran)
    public static IntPtr Hwnd;

    public static bool IsTopmost() => Hwnd == IntPtr.Zero || (GetWindowLongPtrW(Hwnd, -20).ToInt64() & 8) != 0;
    /// In einem Schritt ganz nach vorne – ohne „vorne“ vorher auszuschalten, ohne Fokus, Größe oder Position zu ändern.
    public static void Raise() { if (Hwnd != IntPtr.Zero) SetWindowPos(Hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); }

    static uint PidOf(IntPtr h) { GetWindowThreadProcessId(h, out var p); return p; }

    /// Nur der Programmname (z. B. chrome.exe), nie der Fenstertitel.
    static string ExeOf(IntPtr w)
    {
        var h = OpenProcess(0x1000, false, PidOf(w));
        if (h == IntPtr.Zero) return "?";
        try
        {
            var s = new StringBuilder(1024);
            uint n = 1024;
            return QueryFullProcessImageNameW(h, 0, s, ref n) ? System.IO.Path.GetFileName(s.ToString()) : "?";
        }
        finally { CloseHandle(h); }
    }
    static string ClassOf(IntPtr w) { var s = new StringBuilder(256); GetClassNameW(w, s, 256); return s.ToString(); }

    /// Erstes sichtbares fremdes Fenster, das vor unserem liegt und es überdeckt.
    public static Cover FindCover()
    {
        if (Hwnd == IntPtr.Zero || !GetWindowRect(Hwnd, out var m)) return null;
        var w = Hwnd;
        for (var i = 0; i < 300; i++)
        {
            w = GetWindow(w, 3); // GW_HWNDPREV: eins weiter vorne
            if (w == IntPtr.Zero) return null;
            if (!IsWindowVisible(w) || IsIconic(w)) continue;
            if ((GetWindowLongPtrW(w, -20).ToInt64() & 0x20) != 0) continue; // durchklickbare Overlays
            if (!GetWindowRect(w, out var r)) continue;
            var ow = Math.Min(r.R, m.R) - Math.Max(r.L, m.L);
            var oh = Math.Min(r.B, m.B) - Math.Max(r.T, m.T);
            if (ow < 40 || oh < 30) continue;
            if (DwmGetWindowAttribute(w, 14, out var cl, 4) == 0 && cl != 0) continue;
            if (PidOf(w) == Me) continue;
            return new Cover(w, ExeOf(w), ClassOf(w), $"{r.R - r.L}x{r.B - r.T}");
        }
        return null;
    }

    public static string Screen() => $"{GetSystemMetrics(0)}x{GetSystemMetrics(1)}, {GetSystemMetrics(80)} ekran";
    public static string Foreground()
    {
        var w = GetForegroundWindow();
        if (w == IntPtr.Zero) return "yok";
        return PidOf(w) == Me ? "NamazVakitleri" : $"{ExeOf(w)} [{ClassOf(w)}]";
    }
    public static int IdleSeconds()
    {
        var l = new LASTINPUT { Size = 8 };
        return GetLastInputInfo(ref l) ? (int)((uint)Environment.TickCount - l.Time) / 1000 : 0;
    }
}

/// Ekran-Olayları: schreibt mit Uhrzeit auf, was Flackern oder Einfrieren erklären kann.
static class Olay
{
    static string _screen, _fg;
    static int _next = -1;
    static System.Threading.Timer _t, _v;
    public static string Monitor = "?"; // laut Windows: açık / kapalı / karartıldı
    static readonly Stopwatch Sw = Stopwatch.StartNew();
    static long _last = -1, _logged = -60000;
    static int _slow, _frames, _worst;
    public static int Peak; // längste Pause zwischen zwei Bildern seit Aufnahmebeginn

    public static void Start()
    {
        _t = new System.Threading.Timer(_ => Poll(), null, 4000, 5000);
        _v = new System.Threading.Timer(_ =>
        {
            try
            {
                var n = Prayer.Status().Next;
                if (_next >= 0 && _next != n) Rep.Log($"Vakit değişti, sıradaki: {Prayer.Keys[n]}");
                _next = n;
            }
            catch { }
        }, null, 1000, 1000);
    }

    /// Wird bei jedem Bildschritt der Anzeige aufgerufen
    public static void Frame()
    {
        var now = Sw.ElapsedMilliseconds;
        var ms = _last < 0 ? 0 : (int)(now - _last);
        _last = now;
        _frames++;
        if (ms > _worst) _worst = ms;
        if (ms > Peak) Peak = ms;
        if (ms < 300) return;
        _slow++;
        if (now - _logged < 60000) return;
        _logged = now;
        Rep.Log($"Çizim takıldı: {ms} ms");
    }

    static void Poll()
    {
        try
        {
            var s = Native.Screen();
            if (_screen == null) Rep.Log($"Ekran: {s}");
            else if (_screen != s) Rep.Event($"Ekran değişti: {_screen} → {s}");
            _screen = s;
            var f = Native.Foreground();
            if (_fg != f) Rep.Log($"Etkin pencere: {f}");
            _fg = f;
        }
        catch { }
    }

    /// Fenster-Nachrichten, die etwas über den Bildschirm verraten
    public static void Message(int msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case 0x007E: Rep.Event($"Windows Ekran ayari degisti: {l.ToInt64() & 0xFFFF}x{l.ToInt64() >> 16 & 0xFFFF}"); break;
            case 0x031E: Rep.Event("Windows DWM yeniden basladi"); break;
            case 0x0219: if (w.ToInt64() == 7) Rep.Log("Windows Aygit takildi veya cikarildi"); break;
            case 0x02B1: Rep.Log($"Windows Oturum olayi {w}"); break;
            case 0x0218:
                if (w.ToInt64() == 0x8013 && l != IntPtr.Zero)
                {
                    var v = Marshal.ReadInt32(l, 20);
                    var m = v == 0 ? "kapalı" : v == 1 ? "açık" : "karartıldı";
                    if (m != Monitor) Rep.Log($"Monitör (Windows'a göre): {m}");
                    Monitor = m;
                }
                else Rep.Log($"Windows Guc olayi {w}");
                break;
        }
    }

    public static string Report() => $"{_frames} kare, {_slow} takılma, en uzun {_worst} ms";
    public static void Reset() => _slow = _frames = _worst = 0;

    /// Grafikkarte, Bildschirme und Treiberfehler der letzten 24 h
    public static string Gpu()
    {
        const string ps = "[Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
            "Get-CimInstance Win32_VideoController | ForEach-Object { \"$($_.Name) | sürücü $($_.DriverVersion) | $($_.CurrentHorizontalResolution)x$($_.CurrentVerticalResolution) $($_.CurrentRefreshRate) Hz\" }; " +
            "Get-CimInstance -Namespace root/wmi WmiMonitorID -ErrorAction SilentlyContinue | ForEach-Object { \"Monitör: $(-join [char[]]($_.UserFriendlyName | Where-Object { $_ })) | bağlı: $($_.Active)\" }; " +
            "$i=$(try { Get-CimInstance Win32_PerfFormattedData_Counters_ThermalZoneInformation -ErrorAction Stop | Where-Object { $_.Temperature -gt 273 } | ForEach-Object { \"$($_.Temperature - 273) °C\" } } catch {}); \"Sıcaklık (anakart): $(if ($i) { $i -join ', ' } else { 'okunamıyor' })\"; " +
            "\"İşlemci: $((Get-CimInstance Win32_Processor | Select-Object -First 1).Name) · Model: $((Get-CimInstance Win32_ComputerSystem).Model)\"; " +
            "$e = Get-WinEvent -FilterHashtable @{LogName='System'; StartTime=(Get-Date).AddDays(-1)} -ErrorAction SilentlyContinue | Where-Object { $_.ProviderName -match '^(Display|nvlddmkm|amdkmdag|amdwddmg|igfx.*)$' -or ($_.Id -eq 41 -and $_.ProviderName -match 'Kernel-Power') }; " +
            "\"Ekran kartı hatası (24 saat): $(@($e).Count)\"; $e | Select-Object -First 10 | ForEach-Object { \"$($_.TimeCreated.ToString('s')) $($_.ProviderName) $($_.Id)\" }";
        try
        {
            var i = new ProcessStartInfo("powershell") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8 };
            foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(ps)) }) i.ArgumentList.Add(a);
            using var p = Process.Start(i);
            var o = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(60000)) { p.Kill(true); return "okunamadı: zaman aşımı"; }
            return $"{o.Result.Trim()}\nWindows'a göre monitör: {Monitor}";
        }
        catch (Exception e) { return $"okunamadı: {e.Message}"; }
    }
}
