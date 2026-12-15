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
        // Families whose game text swaps two blocks: offsets 1..5 are their Crushing +1..+5 and 21..30 their own +1..+10 (Mace, Morning Star,
        // Iron Knuckles). The editor shows them like every other weapon: Normal +0..+10, and Crushing as one more path.
        shifted.Clear();
        var w = n.Table("weapons");
        foreach (var b in w.Keys.Where(k => k % 100 == 0))
            if (w.TryGetValue(b + 1, out var c1) && c1.StartsWith("Crushing ") && w.TryGetValue(b + 21, out var n1) && n1 == w[b] + "+1") shifted.Add(b / 100);
        return n;
    }

    public static string KeyFor(uint cat) => DesSave.Cats.Where(c => c.Code == cat).Select(c => c.Key).DefaultIfEmpty("unknown").First();
    public Dictionary<uint, string> Table(string key) => tables.TryGetValue(key, out var t) ? t : new();
    // The game text lists weapon levels that can't be reached; the game's own tables (GameData.Weapons) say which really exist.
    static bool WithinMax(uint id) => GameData.Weapons.Contains(id);
    static bool Ascii(string s) => s.All(c => c < 128);
    // Entries with Japanese (debug/unused) text are not real in-game items, so they count as not existing. Nor does ring 0
    // ("Test Skill 0"): a developer name only, the game's ring data has no ring 0 (its rings start at 100). Nor do the goods the game's item
    // table doesn't have (6, "Execution Grounds Key") or the developers' test materials ("Shard of Bronze_test1" and the like).
    static bool Real(string key, uint id, string s) => Ascii(s) && !(key == "accessories" && id == 0) && !(key == "goods" && id == 6)
        && !s.Contains("_test", StringComparison.OrdinalIgnoreCase);
    public bool Has(uint cat, uint id) => Table(KeyFor(cat)).TryGetValue(id, out var s) && Real(KeyFor(cat), id, s) && (cat != 0 || WithinMax(id));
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
        // (not Club, Mace, Morning Star and the like: they have other paths from offset 11, so their "Crushing" really is the Crushing path)
        return w.ContainsKey(b) && w.TryGetValue(b + 1, out var n1) && n1.StartsWith("Crushing") && !w.ContainsKey(b + 6) && !w.ContainsKey(b + 11) && !w[b].StartsWith("Crushing");
    }
    static readonly HashSet<uint> shifted = new();
    public static int PathOf(uint fam, int off)
    {
        if (shifted.Contains(fam)) { if (off >= 1 && off <= 10) return 2; if (off >= 21 && off <= 30) return 0; }
        return off <= 10 ? 0 : off / 10;
    }
    public static int LevelOf(uint fam, int off) => shifted.Contains(fam) && off >= 21 && off <= 30 ? off - 20 : off <= 10 ? off : off % 10;
    public static uint IdFor(uint family, int path, int level)
    {
        int off = path == 0 ? level : path * 10 + level;
        if (shifted.Contains(family)) { if (path == 0 && level > 0) off = 20 + level; else if (path == 2) off = level == 0 ? 20 : level; }
        return family * 100 + (uint)off;
    }

    public List<int> PathsOf(uint family)
    {
        var w = Table("weapons"); var paths = new SortedSet<int>();
        for (int off = 0; off < 100; off++) if (Has(0, family * 100 + (uint)off)) paths.Add(PathOf(family, off));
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
        if (key != "weapons") return t.Where(k => Real(key, k.Key, k.Value)).OrderBy(k => k.Value, StringComparer.OrdinalIgnoreCase);
        return t.Where(k => !System.Text.RegularExpressions.Regex.IsMatch(k.Value, @"\+\d+$") && k.Key > 2 && Ascii(k.Value))
                .OrderBy(k => k.Key).GroupBy(k => k.Key / 100).Select(g => g.First())
                .OrderBy(k => k.Value, StringComparer.OrdinalIgnoreCase);
    }
}
