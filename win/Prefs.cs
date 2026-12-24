using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vakit;

/// Einstellungen und Zähler in %LOCALAPPDATA%\NamazVakitleri\ayarlar.json (threadsicher, atomar gespeichert)
static class Prefs
{
    static readonly object Lock = new();
    static JsonObject _j = new();
    static string _file;
    public static string Dir { get; private set; }

    public static void Init()
    {
        Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NamazVakitleri");
        try { Directory.CreateDirectory(Dir); } catch { Dir = Path.GetTempPath(); }
        _file = Path.Combine(Dir, "ayarlar.json");
        foreach (var f in new[] { _file, _file + ".yedek" })
            try
            {
                if (!File.Exists(f)) continue;
                _j = JsonNode.Parse(File.ReadAllText(f)) as JsonObject ?? new();
                if (_j.Count > 0) return;
            }
            catch { }
        ImportFlutter();
        Save();
    }

    /// Einstellungen des alten Programms (v1.x) einmalig übernehmen, auch „Update läuft“ für die Erfolgsmeldung.
    static void ImportFlutter()
    {
        try
        {
            var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var old = Directory.GetDirectories(root).SelectMany(d => new[] { Path.Combine(d, "Namaz Vakitleri"), Path.Combine(d, "vakitler") })
                .Select(d => Path.Combine(d, "shared_preferences.json")).Where(File.Exists)
                .Where(f => File.ReadAllText(f).Contains("flutter.lastVersion"))
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (old == null) return;
            foreach (var (k, v) in JsonNode.Parse(File.ReadAllText(old)).AsObject())
                if (k.StartsWith("flutter.")) _j[k[8..]] = v?.DeepClone();
            _j["eskiAyarlar"] = old;
        }
        catch { }
    }

    static void Save()
    {
        try
        {
            var tmp = _file + ".yeni";
            File.WriteAllText(tmp, _j.ToJsonString());
            if (File.Exists(_file)) File.Replace(tmp, _file, _file + ".yedek");
            else File.Move(tmp, _file);
        }
        catch { }
    }

    static T Get<T>(string k, T def)
    {
        lock (Lock)
            try { return _j[k] is JsonValue v && v.TryGetValue<T>(out var r) ? r : def; } catch { return def; }
    }
    public static string Str(string k) => Get<string>(k, null);
    public static bool Bool(string k, bool def) => Get(k, def);
    public static int Int(string k) => Get(k, 0);
    public static DateTime? Date(string k) => ParseDate(Str(k));
    public static DateTime? ParseDate(string s) =>
        DateTime.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
    public static List<string> List(string k) { lock (Lock) return _j[k] is JsonArray a ? a.Select(x => x?.ToString() ?? "").ToList() : new(); }
    public static Dictionary<string, string> Map(string k)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(Str(k) ?? "{}").ToDictionary(p => p.Key, p => p.Value.ToString()); }
        catch { return new(); }
    }
    public static void Set(string k, JsonNode v) { lock (Lock) { _j[k] = v; Save(); } }
    public static void SetMap(string k, Dictionary<string, string> m) => Set(k, JsonSerializer.Serialize(m));
    public static void Add(string k, string v) { lock (Lock) { if (_j[k] is not JsonArray a) _j[k] = a = new JsonArray(); a.Add(v); Save(); } }
    public static void Count(string k) { lock (Lock) { _j[k] = Int(k) + 1; Save(); } }
    public static void Remove(params string[] ks) { lock (Lock) { foreach (var k in ks) _j.Remove(k); Save(); } }

    public static bool AutoUpdate { get => Bool("autoUpdate", true); set => Set("autoUpdate", value); }
    public static bool Front { get => Bool("hepOnde", true); set => Set("hepOnde", value); }
}
