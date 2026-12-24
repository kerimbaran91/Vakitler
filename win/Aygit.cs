using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Vakit;

/// Schreibt mit Namen auf, welches Gerät (USB, Tastatur, Monitor …) ein- oder ausgesteckt wurde.
static class Aygit
{
    [StructLayout(LayoutKind.Sequential)] struct DEV { public int Size; public Guid Class; public uint Inst; public IntPtr Res; }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevsW(IntPtr cls, string en, IntPtr h, uint f);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInfo(IntPtr s, uint i, ref DEV d);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInstanceIdW(IntPtr s, ref DEV d, StringBuilder b, int n, out int need);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr s, ref DEV d, uint p, out uint t, byte[] b, int n, out int need);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr s);

    static readonly object Lock = new();
    static Dictionary<string, string> _alt;
    static System.Threading.Timer _t;

    // Reine Software-Einträge: ändern sich ständig, sagen nichts über Kabel und Stecker
    static readonly HashSet<string> Atla = new(StringComparer.OrdinalIgnoreCase) { "SoftwareDevice", "SoftwareComponent", "Extension", "Volume", "VolumeSnapshot", "LegacyDriver", "PrintQueue", "AudioEndpoint" };

    static string Tur(string c) => c.ToLowerInvariant() switch
    {
        "keyboard" => "klavye", "mouse" => "fare", "monitor" => "monitör", "usb" => "USB", "hidclass" => "giriş aygıtı", "diskdrive" => "disk",
        "net" => "ağ", "media" => "ses", "display" => "ekran kartı", "bluetooth" => "Bluetooth", "wpd" => "telefon/bellek", "printer" => "yazıcı", _ => c,
    };

    static string Prop(IntPtr s, ref DEV d, uint p)
    {
        var b = new byte[1024];
        return SetupDiGetDeviceRegistryPropertyW(s, ref d, p, out _, b, b.Length, out var n) && n >= 2 ? Encoding.Unicode.GetString(b, 0, Math.Min(n, b.Length)).TrimEnd('\0') : "";
    }

    /// Alle gerade vorhandenen Geräte: Kennung → „Name [Art]“
    public static Dictionary<string, string> Liste()
    {
        var o = new Dictionary<string, string>();
        var s = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, 2 | 4); // nur vorhandene, alle Klassen
        if (s == new IntPtr(-1)) return null;
        try
        {
            var d = new DEV { Size = Marshal.SizeOf<DEV>() };
            for (uint i = 0; SetupDiEnumDeviceInfo(s, i, ref d); i++)
            {
                var c = Prop(s, ref d, 7);
                if (Atla.Contains(c)) continue;
                var id = new StringBuilder(512);
                if (!SetupDiGetDeviceInstanceIdW(s, ref d, id, 512, out _)) continue;
                // Handys und Bluetooth-Geräte tragen oft Personennamen: dort nur die Art, nicht den eigenen Namen
                var name = c is "WPD" or "Bluetooth" ? "" : Prop(s, ref d, 12);
                if (name == "") name = Prop(s, ref d, 0);
                o[id.ToString()] = $"{(name == "" ? "adsız aygıt" : name)} [{Tur(c)}]";
            }
        }
        finally { SetupDiDestroyDeviceInfoList(s); }
        return o;
    }

    public static List<string> Fark(Dictionary<string, string> alt, Dictionary<string, string> neu) =>
        neu.Where(k => !alt.ContainsKey(k.Key)).Select(k => $"takıldı: {k.Value}").Concat(alt.Where(k => !neu.ContainsKey(k.Key)).Select(k => $"çıkarıldı: {k.Value}")).Distinct().ToList();

    public static void Start() => _t = new System.Threading.Timer(_ => Bak(), null, 3000, Timeout.Infinite);

    /// Windows meldet eine Änderung: 3 s warten (kommt meist mehrfach), dann vergleichen
    public static void Degisti() => _t?.Change(3000, Timeout.Infinite);

    static void Bak()
    {
        lock (Lock)
            try
            {
                var n = Liste();
                if (n == null) return;
                if (_alt == null) { _alt = n; Rep.Log($"Aygıtlar: {n.Count} tane tanındı"); return; }
                var f = Fark(_alt, n);
                _alt = n;
                if (f.Count == 0) Rep.Log("🔌 Windows aygıt listesini yeniledi (takılan veya çıkarılan yok)");
                foreach (var x in f.Take(12))
                    if (x.EndsWith("[monitör]")) Rep.Event($"🔌 Aygıt {x}"); else Rep.Log($"🔌 Aygıt {x}");
                if (f.Count > 12) Rep.Log($"🔌 … ve {f.Count - 12} aygıt daha");
            }
            catch (Exception e) { Rep.Log($"Aygıtlar okunamadı: {e.Message}"); }
    }
}
