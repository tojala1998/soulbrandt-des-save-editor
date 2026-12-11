using System.Text.Json;

namespace SaveEditor;

// Item names, read from names.json next to the exe (extracted from the user's own disc; never shipped).
public class Names
{
    readonly Dictionary<string, Dictionary<uint, string>> tables = new();

    public static Names Load(string path)
    {
        var n = new Names();
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var cat in doc.RootElement.EnumerateObject())
        {
            var d = new Dictionary<uint, string>();
            foreach (var kv in cat.Value.EnumerateObject()) d[uint.Parse(kv.Name)] = kv.Value.GetString();
            n.tables[cat.Name] = d;
        }
        return n;
    }

    public static string KeyFor(uint cat) => DesSave.Cats.Where(c => c.Code == cat).Select(c => c.Key).DefaultIfEmpty("unknown").First();
    public Dictionary<uint, string> Table(string key) => tables.TryGetValue(key, out var t) ? t : new();
    // Optional researched data: real max upgrade level per weapon family (the game text lists levels that can't be reached).
    readonly Dictionary<uint, (int? Normal, Dictionary<int, int> Paths)> maxLv = new();
    readonly HashSet<uint> oddLayout = new(); // Mace, Morning Star, Iron Knuckles: their game-text layout differs, so the researched limits are not applied
    public bool HasMaxData => maxLv.Count > 0;
    public void LoadMaxLevels(string path)
    {
        if (!File.Exists(path)) return;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var f in doc.RootElement.EnumerateObject())
        {
            int? nm = f.Value.TryGetProperty("normalMax", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : null;
            var paths = new Dictionary<int, int>();
            if (f.Value.TryGetProperty("paths", out var ps) && ps.ValueKind == JsonValueKind.Object)
                foreach (var p in ps.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.Number) paths[int.Parse(p.Name)] = p.Value.GetInt32();
            maxLv[uint.Parse(f.Name) / 100] = (nm, paths);
            if (f.Value.TryGetProperty("normalIdOffset", out _)) oddLayout.Add(uint.Parse(f.Name) / 100);
        }
    }
    bool WithinMax(uint id)
    {
        uint fam = id / 100; int off = (int)(id % 100);
        if (!maxLv.TryGetValue(fam, out var d) || oddLayout.Contains(fam)) return true;
        int p = PathOf(off), l = LevelOf(off);
        if (p == 0) return d.Normal == null || l <= d.Normal;
        return d.Paths.TryGetValue(p, out var m) && l <= m;
    }
    static bool Ascii(string s) => s.All(c => c < 128);
    // Entries with Japanese (debug/unused) text are not real in-game items, so they count as not existing.
    public bool Has(uint cat, uint id) => Table(KeyFor(cat)).TryGetValue(id, out var s) && Ascii(s) && (cat != 0 || WithinMax(id));
    public string Name(uint cat, uint id)
    {
        if (!Table(KeyFor(cat)).TryGetValue(id, out var s)) return "#" + id;
        if (cat == 0 && s.StartsWith("Crushing ") && Aliased(id / 100)) s = s["Crushing ".Length..]; // catalysts: the game text mislabels their +N as "Crushing"
        return s;
    }
    public string Name(Item it) => Name(it.Cat, it.Id);

    // ---- weapon upgrade structure (ids are base + offset inside a block of 100; offsets 0..10 are the normal path,
    //      then 11..15 = path 1 +1..+5, 21..25 = path 2, and so on)
    // Some families (catalysts) only have offsets 1..5 and the game text calls them "Crushing"; they are really that weapon's own +1..+5.
    public bool Aliased(uint family)
    {
        var w = Table("weapons"); uint b = family * 100;
        return w.ContainsKey(b) && w.TryGetValue(b + 1, out var n1) && n1.StartsWith("Crushing") && !w.ContainsKey(b + 6) && !w[b].StartsWith("Crushing");
    }
    public static int PathOf(int off) => off <= 10 ? 0 : off / 10;
    public static int LevelOf(int off) => off <= 10 ? off : off % 10;
    public static uint IdFor(uint family, int path, int level) => family * 100 + (uint)(path == 0 ? level : path * 10 + level);

    public List<int> PathsOf(uint family)
    {
        var w = Table("weapons"); var paths = new SortedSet<int>();
        for (int off = 0; off < 100; off++) if (Has(0, family * 100 + (uint)off)) paths.Add(PathOf(off));
        return paths.ToList();
    }

    public string PathLabel(uint family, int path)
    {
        if (path == 0) return "Normal";
        var w = Table("weapons");
        string baseName = w.TryGetValue(family * 100, out var b) ? b : null;
        for (int l = 1; l <= 5; l++)
            if (w.TryGetValue(IdFor(family, path, l), out var full) && baseName != null)
            {
                int i = full.IndexOf(baseName, StringComparison.Ordinal);
                if (i > 0) return full[..i].Trim();
            }
        return "Path " + path;
    }

    // Weapons that can be picked from a list: the first entry of each family on the normal path (no "+N" suffix).
    public IEnumerable<KeyValuePair<uint, string>> BaseItems(string key)
    {
        var t = Table(key);
        if (key != "weapons") return t.Where(k => Ascii(k.Value)).OrderBy(k => k.Value, StringComparer.OrdinalIgnoreCase);
        return t.Where(k => !System.Text.RegularExpressions.Regex.IsMatch(k.Value, @"\+\d+$") && k.Key > 2 && Ascii(k.Value))
                .OrderBy(k => k.Key).GroupBy(k => k.Key / 100).Select(g => g.First())
                .OrderBy(k => k.Value, StringComparer.OrdinalIgnoreCase);
    }
}
