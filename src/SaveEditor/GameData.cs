using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SaveEditor;

// Everything the editor knows about the game's items, spells and classes, read once from the user's own copy of the game (its param tables,
// laid out by paramdef/*.paramdef) into gamedata.json, the same way names.json is made. Nothing from the game is shipped with the editor, and
// nothing here has a built-in stand-in: without a game folder to read, the editor doesn't run.
public static class GameData
{
    // Raise this when Build reads something new: an older gamedata.json is then made again from the game.
    public const int Version = 1;

    static string AppDataFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "gamedata.json");
    static string Beside(string name) => Path.Combine(AppContext.BaseDirectory, name);
    public static string ExistingPath() => new[] { Beside("gamedata.json"), AppDataFile }.FirstOrDefault(File.Exists);
    static string PathToWrite()
    {
        var beside = Beside("gamedata.json");
        try { using (File.Create(beside + ".test", 1, FileOptions.DeleteOnClose)) { } return beside; } catch (Exception) { return AppDataFile; }
    }

    // ---- what the rest of the editor reads
    public static Dictionary<uint, uint> DurWeapon = new(), DurArmor = new();               // most durability per weapon / armor row
    public static Dictionary<string, Dictionary<uint, float>> Weights = new();              // "weapon", "armor", "ring", "item"
    public static HashSet<uint> Weapons = new();      // every weapon version a character can really have (the base rows and the upgrade levels the smiths make)
    public static HashSet<uint> MaleOnly = new(), FemaleOnly = new();                       // armor drawn for one body only
    public static HashSet<uint> QuickItems = new();   // items that go in the quick slots
    public static HashSet<uint> Unique = new();       // items a character only ever has one of
    public static HashSet<uint> KeyItems = new();     // keys and quest items (Give all leaves them out unless asked)
    public static HashSet<uint> Hidden = new();       // items the game never lists in a menu (unused ones)
    public static Dictionary<uint, int> SpellCost = new();
    public static Dictionary<uint, uint> SpellSort = new();   // the menu order the game stores with each learned spell
    public static int[][] ClassStats = Array.Empty<int[]>();  // starting stats per class, in DesSave.StatNames order
    public static int[] Hp = Array.Empty<int>(), Mp = Array.Empty<int>();   // base max HP by Vitality and MP by Intelligence, index 0 = level 1

    // Reads gamedata.json. False when there is none, it is from an older version of the editor, or it can't be read.
    public static bool Load()
    {
        try
        {
            if (ExistingPath() is not string path) return false;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var r = doc.RootElement;
            if (!r.TryGetProperty("version", out var v) || v.GetInt32() != Version) return false;
            static Dictionary<uint, T> Map<T>(JsonElement e, Func<JsonElement, T> get) => e.EnumerateObject().ToDictionary(p => uint.Parse(p.Name), p => get(p.Value));
            static HashSet<uint> Set(JsonElement e) => e.EnumerateArray().Select(x => x.GetUInt32()).ToHashSet();
            static int[] Ints(JsonElement e) => e.EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var dur = r.GetProperty("durability");
            DurWeapon = Map(dur.GetProperty("weapon"), x => x.GetUInt32()); DurArmor = Map(dur.GetProperty("armor"), x => x.GetUInt32());
            Weights = r.GetProperty("weight").EnumerateObject().ToDictionary(p => p.Name, p => Map(p.Value, x => x.GetSingle()));
            Weapons = Set(r.GetProperty("weapons"));
            MaleOnly = Set(r.GetProperty("maleOnly")); FemaleOnly = Set(r.GetProperty("femaleOnly"));
            QuickItems = Set(r.GetProperty("quickItems")); Unique = Set(r.GetProperty("unique"));
            KeyItems = Set(r.GetProperty("keyItems")); Hidden = Set(r.GetProperty("hidden"));
            SpellCost = Map(r.GetProperty("spellCost"), x => x.GetInt32()); SpellSort = Map(r.GetProperty("spellSort"), x => x.GetUInt32());
            ClassStats = r.GetProperty("classStats").EnumerateArray().Select(Ints).ToArray();
            Hp = Ints(r.GetProperty("hp")); Mp = Ints(r.GetProperty("mp"));
            return Weapons.Count > 0 && ClassStats.Length > 0 && Hp.Length == 99 && Mp.Length == 99;
        }
        catch (Exception) { return false; }
    }

    // The USRDIR folder (the one holding param and paramdef) for a game folder, or for a file somewhere under it.
    public static string FindUsrDir(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        var dir = File.Exists(path) ? Path.GetDirectoryName(path) : path;
        for (int up = 0; dir != null && up < 6; up++, dir = Path.GetDirectoryName(dir))
            foreach (var c in new[] { dir, Path.Combine(dir, "USRDIR"), Path.Combine(dir, "PS3_GAME", "USRDIR") })
                if (Directory.Exists(Path.Combine(c, "param", "gameparam")) && Directory.Exists(Path.Combine(c, "paramdef"))) return c;
        return null;
    }

    // Reads the game's tables from USRDIR into gamedata.json. report (optional): what it is doing, and how far through it is (0..1).
    public static void Build(string usr, Action<string, double> report = null)
    {
        int read = 0;
        Table T(string what, string def, string file = null) { report?.Invoke("Reading " + what, read++ / 10.0); return new Table(usr, def, file); }
        var wep = T("weapons", "equipparamweapon"); var pro = T("armor", "equipparamprotector"); var acc = T("rings", "equipparamaccessory");
        var goods = T("items", "equipparamgoods"); var mtrl = T("upgrade materials", "equipmtrlsetparam"); var magic = T("spells", "magicparam", "magic");
        var chara = T("classes", "charainitparam"); var graph = T("stat growth", "calccorrectgraph");
        report?.Invoke("Working out upgrade levels", 0.8);

        Dictionary<string, uint> Durs(Table t) => t.Ids.Select(id => (id, d: (uint)t.Get(id, "durabilityMax"))).Where(x => x.d > 0).ToDictionary(x => x.id.ToString(), x => x.d);
        Dictionary<string, float> Wts(Table t) => t.Ids.Select(id => (id, w: (float)t.Get(id, "weight"))).Where(x => x.w > 0 && x.w < 1000).ToDictionary(x => x.id.ToString(), x => MathF.Round(x.w, 3));
        List<uint> Where(Table t, Func<uint, bool> f) => t.Ids.Where(f).ToList();

        // Upgrade levels: a weapon row is made from the one before it with the materials of its "materialSetId" recipe. A level counts when that
        // recipe is a smith's upgrade: not the recipe the base row itself is made with, no weapon in it (that's a trade for a different weapon),
        // and not one weapon's own demon-soul trade (Ed turning a boss soul into that weapon, whose higher rows the game never offers).
        var users = new Dictionary<int, HashSet<uint>>();
        foreach (var id in wep.Ids) { int s = (int)wep.Get(id, "materialSetId"); if (!users.TryGetValue(s, out var u)) users[s] = u = new(); u.Add(id / 100); }
        bool IsUpgrade(uint id, int baseSet)
        {
            int s = (int)wep.Get(id, "materialSetId");
            if (s < 0 || s == baseSet || !mtrl.Has((uint)s)) return false;
            var mats = Enumerable.Range(1, 5).Select(i => (int)mtrl.Get((uint)s, $"materialId{i:00}")).Where(x => x != -1).ToList();
            if (mats.Any(x => x >= 1_000_000)) return false;
            if (users[s].Count < 2 && mats.Any(x => goods.Has((uint)x) && goods.Get((uint)x, "goodsType") == 3)) return false;
            return true;
        }
        var weapons = new SortedSet<uint>();
        foreach (var fam in wep.Ids.Select(i => i / 100).Distinct())
        {
            uint b = fam * 100; int baseSet = wep.Has(b) ? (int)wep.Get(b, "materialSetId") : -1;
            if (wep.Has(b)) weapons.Add(b);
            // each block of ten ids is one path: 1..10 the normal one, 11.. the next, and so on (the block order differs for a few families)
            for (int block = 0; block < 10; block++)
                for (int l = 1; l <= 10; l++)
                {
                    uint id = b + (uint)(block * 10 + l);
                    if (!wep.Has(id) || !IsUpgrade(id, baseSet)) break;
                    weapons.Add(id);
                }
        }

        double Curve(uint row, int x)
        {
            double V(string f, int i) => graph.Get(row, f + i);
            for (int i = 1; i < 5; i++)
                if (x <= V("stageMaxVal", i))
                {
                    double t = (x - V("stageMaxVal", i - 1)) / (V("stageMaxVal", i) - V("stageMaxVal", i - 1)), e = V("adjPt_maxGrowVal", i - 1);
                    double g = e > 0 ? Math.Pow(t, e) : 1 - Math.Pow(1 - t, -e);
                    return V("stageMaxGrowVal", i - 1) + (V("stageMaxGrowVal", i) - V("stageMaxGrowVal", i - 1)) * g;
                }
            return V("stageMaxGrowVal", 4);
        }
        int[] CurveTable(uint row) => Enumerable.Range(1, 99).Select(x => (int)Math.Floor(Curve(row, x) + 1e-6)).ToArray();

        string[] statFields = { "baseVit", "baseWil", "baseEnd", "baseStr", "baseDex", "baseMag", "baseFai", "baseLuc" };
        var o = new Dictionary<string, object>
        {
            ["version"] = Version,
            ["durability"] = new Dictionary<string, object> { ["weapon"] = Durs(wep), ["armor"] = Durs(pro) },
            ["weight"] = new Dictionary<string, object> { ["weapon"] = Wts(wep), ["armor"] = Wts(pro), ["ring"] = Wts(acc), ["item"] = Wts(goods) },
            ["weapons"] = weapons.ToList(),
            ["maleOnly"] = Where(pro, id => pro.Get(id, "equipModelGender") == 1),
            ["femaleOnly"] = Where(pro, id => pro.Get(id, "equipModelGender") == 2),
            ["quickItems"] = Where(goods, id => goods.Get(id, "isEquip") == 1),
            // keys (goods type 1), the items usable nowhere (quest items), and the ones used without being used up
            ["unique"] = Where(goods, id => goods.Get(id, "goodsType") == 1 || (goods.Get(id, "goodsType") == 0 && goods.Get(id, "isEquip") == 0)
                                            || (goods.Get(id, "isEquip") == 1 && goods.Get(id, "isConsume") == 0)),
            ["keyItems"] = Where(goods, id => goods.Get(id, "goodsType") == 1 || (goods.Get(id, "goodsType") == 0 && goods.Get(id, "isEquip") == 0)),
            ["hidden"] = Where(goods, id => goods.Get(id, "sortId") < 0),
            ["spellCost"] = magic.Ids.ToDictionary(id => id.ToString(), id => (int)magic.Get(id, "slotLength")),
            ["spellSort"] = magic.Ids.ToDictionary(id => id.ToString(), id => (int)magic.Get(id, "sortId")),
            // the ten classes are rows 1000..1009 of the character table, in the order the save numbers them
            ["classStats"] = Enumerable.Range(0, 10).Select(c => statFields.Select(f => (int)chara.Get((uint)(1000 + c), f)).ToArray()).ToList(),
            ["hp"] = CurveTable(100), ["mp"] = CurveTable(101),
        };
        report?.Invoke("Saving game data", 0.95);
        var path = PathToWrite();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(o), new UTF8Encoding(false));
        // the files older versions made (now part of gamedata.json)
        foreach (var old in new[] { "durability.json", "weights.json" })
            foreach (var p in new[] { Beside(old), Path.Combine(Path.GetDirectoryName(AppDataFile)!, old) })
                try { if (File.Exists(p)) File.Delete(p); } catch (Exception) { }
    }

    // One param table: its rows by id, with fields found by name from the paramdef.
    sealed class Table
    {
        readonly byte[] d;
        readonly Dictionary<uint, int> rows = new();
        readonly Dictionary<string, (int At, string Type)> fields = new();
        public IEnumerable<uint> Ids => rows.Keys.OrderBy(x => x);
        public bool Has(uint id) => rows.ContainsKey(id);

        public Table(string usr, string def, string file = null)
        {
            // paramdef: entries of `size` bytes from 0x30; each has its type (8 bytes) at 0x40, its size in bytes at 0x64 and its name at 0x8C
            var t = File.ReadAllBytes(Path.Combine(usr, "paramdef", def + ".paramdef"));
            int count = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(8)), size = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(10)), off = 0;
            if (size < 0xAC) throw new InvalidDataException("Unexpected paramdef layout in " + def);
            for (int i = 0; i < count; i++)
            {
                int e = 0x30 + i * size;
                string type = Encoding.Latin1.GetString(t, e + 0x40, 8).Split('\0')[0];
                int bytes = BinaryPrimitives.ReadInt32BigEndian(t.AsSpan(e + 0x64));
                string name = Regex.Replace(Encoding.Latin1.GetString(t, e + 0x8C, 32).Split('\0')[0], @"[\[:].*$", "");
                fields.TryAdd(name, (off, type)); off += bytes;
            }
            // param: the row count at 0x0A, then 12-byte entries from 0x30 (id, where the row starts, where its name starts)
            d = File.ReadAllBytes(Path.Combine(usr, "param", "gameparam", (file ?? def) + ".param"));
            int n = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(0x0A));
            for (int i = 0; i < n; i++) rows[BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(0x30 + 12 * i))] = (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(0x34 + 12 * i));
        }

        public double Get(uint id, string field)
        {
            var (at, type) = fields.TryGetValue(field, out var f) ? f : throw new InvalidDataException("No field " + field);
            int o = rows[id] + at;
            return type switch
            {
                "u8" => d[o], "s8" => (sbyte)d[o],
                "u16" => BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(o)), "s16" => BinaryPrimitives.ReadInt16BigEndian(d.AsSpan(o)),
                "u32" => BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(o)), "s32" => BinaryPrimitives.ReadInt32BigEndian(d.AsSpan(o)),
                "f32" => BinaryPrimitives.ReadSingleBigEndian(d.AsSpan(o)),
                _ => throw new InvalidDataException($"Field {field} has type {type}")
            };
        }
    }
}
