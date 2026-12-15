using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SaveEditor;

// Makes durability.json from the user's own copy of the game, the same way names.json is made: the game's parameter tables
// (param/gameparam/equipparamweapon.param and equipparamprotector.param, laid out by paramdef/*.paramdef) hold the most durability each
// weapon and armor piece can have. Nothing from the game is shipped with the editor; the file is made on this machine.
public static class DurabilityBuilder
{
    static string AppDataFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "durability.json");
    public static string ExistingPath() => new[] { Path.Combine(AppContext.BaseDirectory, "durability.json"), AppDataFile }.FirstOrDefault(File.Exists);

    static string PathToWrite()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "durability.json");
        try { using (File.Create(beside + ".test", 1, FileOptions.DeleteOnClose)) { } return beside; } catch (Exception) { return AppDataFile; }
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

    // Makes the table if there is none yet. hint: a folder or file under the game (the item text the names were read from).
    // Without a game to read, nothing is made and added gear keeps whatever durability it has.
    public static bool EnsureTable(string hint = null)
    {
        if (ExistingPath() != null) return true;
        var candidates = new List<string> { hint };
        candidates.AddRange(NamesBuilder.SoulbrandtGameFolders());
        foreach (var c in candidates)
        {
            var usr = FindUsrDir(c);
            if (usr == null) continue;
            try
            {
                var t = Read(usr);
                var o = new Dictionary<string, Dictionary<string, uint>>
                {
                    ["weapon"] = t.Weapon.OrderBy(x => x.Key).ToDictionary(x => x.Key.ToString(), x => x.Value),
                    ["armor"] = t.Armor.OrderBy(x => x.Key).ToDictionary(x => x.Key.ToString(), x => x.Value)
                };
                var path = PathToWrite();
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(o), new UTF8Encoding(false));
                DesSave.ResetDurability();
                return true;
            }
            catch (Exception) { }
        }
        return false;
    }

    public record Tables(Dictionary<uint, uint> Weapon, Dictionary<uint, uint> Armor);

    public static Tables Read(string usrDir) => new(Table(usrDir, "equipparamweapon"), Table(usrDir, "equipparamprotector"));

    static readonly Dictionary<string, int> Sizes = new() { ["u8"] = 1, ["s8"] = 1, ["u16"] = 2, ["s16"] = 2, ["u32"] = 4, ["s32"] = 4, ["f32"] = 4, ["dummy8"] = 1 };

    // Where each field sits in a row, from the paramdef: entries of 0xAC bytes from 0x30, the type text 64 bytes into each and the field's own
    // name as the last word of it. Consecutive bit fields of one type share a unit.
    static Dictionary<string, int> FieldOffsets(string paramdefFile)
    {
        var t = File.ReadAllBytes(paramdefFile);
        int count = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(8)), size = BinaryPrimitives.ReadUInt16BigEndian(t.AsSpan(10));
        var res = new Dictionary<string, int>(); int off = 0; string unitType = null; int unitBits = 0, unitAt = 0;
        for (int i = 0; i < count; i++)
        {
            int e = 0x30 + i * size;
            string ts = Encoding.Latin1.GetString(t, e + 64, 8).Split('\0')[0].Trim();
            var m = Regex.Match(ts, @"^(u8|s8|u16|s16|u32|s32|f32|dummy8)(\[(\d+)\])?(:(\d+))?$");
            if (!m.Success) throw new InvalidDataException("Unexpected field type " + ts);
            string ty = m.Groups[1].Value;
            var words = Regex.Matches(Encoding.Latin1.GetString(t, e + 100, size - 100), @"[A-Za-z_][A-Za-z0-9_]{2,}");
            string name = words[^1].Value;
            int n = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 1;
            if (m.Groups[5].Success)
            {
                int b = int.Parse(m.Groups[5].Value);
                if (unitType == null || unitType != ty || unitBits + b > Sizes[ty] * 8) { if (unitType != null) off += Sizes[unitType]; unitType = ty; unitBits = 0; unitAt = off; }
                res[name] = unitAt; unitBits += b;
            }
            else
            {
                if (unitType != null) { off += Sizes[unitType]; unitType = null; }
                res[name] = off; off += Sizes[ty] * n;
            }
        }
        return res;
    }

    static Dictionary<uint, uint> Table(string usrDir, string name)
    {
        var offs = FieldOffsets(Path.Combine(usrDir, "paramdef", name + ".paramdef"));
        var d = File.ReadAllBytes(Path.Combine(usrDir, "param", "gameparam", name + ".param"));
        int n = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(0x0A)), at = offs["durabilityMax"];
        var res = new Dictionary<uint, uint>();
        for (int i = 0; i < n; i++)
        {
            uint id = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(0x30 + 12 * i)), row = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(0x34 + 12 * i));
            uint max = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan((int)row + at));
            if (max > 0) res[id] = max;
        }
        return res;
    }

    // ---- weights: the "weight" field of every weapon, armor, ring and item row (in the game's own units, as the item burden counts them)
    static string WeightsAppData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "weights.json");
    public static string WeightsPath() => new[] { Path.Combine(AppContext.BaseDirectory, "weights.json"), WeightsAppData }.FirstOrDefault(File.Exists);

    public static bool EnsureWeights(string hint = null)
    {
        if (WeightsPath() != null) return true;
        var candidates = new List<string> { hint };
        candidates.AddRange(NamesBuilder.SoulbrandtGameFolders());
        foreach (var c in candidates)
        {
            var usr = FindUsrDir(c);
            if (usr == null) continue;
            try
            {
                var o = new Dictionary<string, Dictionary<string, float>>();
                foreach (var (key, file) in new[] { ("weapon", "equipparamweapon"), ("armor", "equipparamprotector"), ("ring", "equipparamaccessory"), ("item", "equipparamgoods") })
                    o[key] = WeightTable(usr, file).OrderBy(x => x.Key).ToDictionary(x => x.Key.ToString(), x => x.Value);
                var beside = Path.Combine(AppContext.BaseDirectory, "weights.json"); string path;
                try { using (File.Create(beside + ".test", 1, FileOptions.DeleteOnClose)) { } path = beside; } catch (Exception) { path = WeightsAppData; }
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, JsonSerializer.Serialize(o), new UTF8Encoding(false));
                DesSave.ResetWeights();
                return true;
            }
            catch (Exception) { }
        }
        return false;
    }

    static Dictionary<uint, float> WeightTable(string usrDir, string name)
    {
        var offs = FieldOffsets(Path.Combine(usrDir, "paramdef", name + ".paramdef"));
        var d = File.ReadAllBytes(Path.Combine(usrDir, "param", "gameparam", name + ".param"));
        int n = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(0x0A)), at = offs["weight"];
        var res = new Dictionary<uint, float>();
        for (int i = 0; i < n; i++)
        {
            uint id = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(0x30 + 12 * i)), row = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(0x34 + 12 * i));
            float w = BinaryPrimitives.ReadSingleBigEndian(d.AsSpan((int)row + at));
            if (w > 0 && w < 1000) res[id] = MathF.Round(w, 3);
        }
        return res;
    }
}
