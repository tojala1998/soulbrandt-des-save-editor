using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SaveEditor;

// Makes names.json from the user's own copy of the game: reads the item text archive (msg/<language>/item.msgbnd,
// or its .dcx form) from a game folder and writes the names it holds. Nothing from the game is shipped with the editor.
public static class NamesBuilder
{
    public record Found(string File, string Language);

    // Soulbrandt logs the game folder it runs from ("[boot] VFS root: ..."), so the editor can find it without being told.
    public static List<string> SoulbrandtGameFolders()
    {
        var list = new List<string>();
        var dirs = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt", "logs") };
        foreach (var dir in dirs.Where(Directory.Exists))
            foreach (var f in new[] { "des.log", "des.prev.log", "des.prev2.log", "des.prev3.log", "des.prev4.log" })
            {
                var p = Path.Combine(dir, f);
                if (!File.Exists(p)) continue;
                try
                {
                    using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var sr = new StreamReader(fs);
                    for (int i = 0; i < 400 && sr.ReadLine() is string line; i++)
                    {
                        var m = Regex.Match(line, @"VFS root:\s*(.+?)\s*$");
                        if (m.Success && Directory.Exists(m.Groups[1].Value) && !list.Contains(m.Groups[1].Value)) { list.Add(m.Groups[1].Value); break; }
                    }
                }
                catch (IOException) { }
            }
        return list;
    }

    // Soulbrandt's own data folder ("setup-data"): the default one, plus wherever its log says the setup built to (a portable
    // install or a custom build folder).
    public static List<string> SoulbrandtDataFolders()
    {
        var list = new List<string>();
        var def = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt");
        void Add(string s) { if (Directory.Exists(s) && !list.Any(x => string.Equals(x, s, StringComparison.OrdinalIgnoreCase))) list.Add(s); }
        Add(Path.Combine(def, "setup-data"));
        var log = Path.Combine(def, "logs", "des.log");
        if (File.Exists(log))
            try
            {
                using var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var sr = new StreamReader(fs);
                for (int i = 0; i < 400 && sr.ReadLine() is string line; i++)
                {
                    var m = Regex.Match(line, @"setup built,\s*(.+?)[\\/]inputs[\\/]PS3_GAME");
                    if (m.Success) Add(m.Groups[1].Value);
                }
            }
            catch (IOException) { }
        return list;
    }

    // The game keeps copies of the files it uses under hdd1/cache (hashed names). One of them is the item text archive.
    // Soulbrandt clears and refills this cache each time the game starts, so it is a fallback for when the game folder is gone.
    public static Found FindInCache(string dataFolder)
    {
        foreach (var cache in new[] { Path.Combine(dataFolder, "hdd1", "cache"), Path.Combine(dataFolder, "setup-data", "hdd1", "cache"), Path.Combine(dataFolder, "cache") })
        {
            if (!Directory.Exists(cache)) continue;
            var opt = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
            foreach (var f in Directory.EnumerateFiles(cache, "*", opt))
            {
                try
                {
                    var len = new FileInfo(f).Length; if (len < 20_000 || len > 8_000_000) continue;
                    var head = new byte[4]; using (var s = File.OpenRead(f)) if (s.Read(head, 0, 4) < 4) continue;
                    bool bnd = head[0] == 'B' && head[1] == 'N' && head[2] == 'D', dcx = head[0] == 'D' && head[1] == 'C' && head[2] == 'X';
                    if (!bnd && !dcx) continue;
                    Read(f);   // throws unless it holds the item text
                    return new Found(f, "Soulbrandt's cache");
                }
                catch (Exception) { }
            }
        }
        return null;
    }

    // A folder the user picked: a game folder (PS3_GAME inside), or Soulbrandt's own data folder.
    public static Found FindAnywhere(string folder) => FindItemText(folder) ?? FindInCache(folder);

    // Finds the item text archive under a game folder (the folder with PS3_GAME in it, PS3_GAME, USRDIR or msg itself).
    public static Found FindItemText(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return null;
        var roots = new[] { Path.Combine(folder, "PS3_GAME", "USRDIR", "msg"), Path.Combine(folder, "USRDIR", "msg"), Path.Combine(folder, "msg"), folder };
        foreach (var root in roots.Where(Directory.Exists))
        {
            var opt = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = root == folder ? 6 : 2, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            var hits = new List<string>();
            try { foreach (var f in Directory.EnumerateFiles(root, "item.msgbnd*", opt)) { if (f.EndsWith("item.msgbnd", StringComparison.OrdinalIgnoreCase) || f.EndsWith("item.msgbnd.dcx", StringComparison.OrdinalIgnoreCase)) hits.Add(f); if (hits.Count > 40) break; } }
            catch (Exception) { }
            if (hits.Count == 0) continue;
            int Score(string f)
            {
                var low = f.ToLowerInvariant();
                int s = low.Contains("na_english") ? 0 : low.Contains("english") ? 10 : 20;
                return s + (low.EndsWith(".dcx") ? 1 : 0);
            }
            var best = hits.OrderBy(Score).ThenBy(f => f.Length).First();
            return new Found(best, new DirectoryInfo(Path.GetDirectoryName(best)!).Name);
        }
        return null;
    }

    static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(o));
    static int I32(byte[] b, int o) => BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(o));

    // DCX with EDGE blocks (the PS3 release): the header lists blocks of up to 0x10000 bytes, each deflate-compressed or stored.
    static byte[] Decompress(byte[] d)
    {
        if (d.Length < 0x50 || Encoding.ASCII.GetString(d, 0, 3) != "DCX") throw new InvalidDataException("Not a DCX file.");
        int dcsOff = I32(d, 8), dcpOff = I32(d, 0xC);
        if (Encoding.ASCII.GetString(d, dcsOff, 3) != "DCS" || Encoding.ASCII.GetString(d, dcpOff, 3) != "DCP") throw new InvalidDataException("Unexpected DCX layout.");
        uint total = U32(d, dcsOff + 4);
        string kind = Encoding.ASCII.GetString(d, dcpOff + 4, 4);
        if (kind != "EDGE") throw new InvalidDataException("This DCX uses " + kind + " compression, which isn't supported. Use the folder with the uncompressed files.");
        int dca = dcpOff + 0x10 + 0x10;               // DCP chunk is 0x20 long here, then DCA
        while (dca + 4 < d.Length && Encoding.ASCII.GetString(d, dca, 3) != "DCA") dca++;
        int dcaSize = I32(d, dca + 4);
        int egd = dca + 8;
        if (Encoding.ASCII.GetString(d, egd, 4) != "EgdT") throw new InvalidDataException("Unexpected DCX block table.");
        int blockSize = I32(d, egd + 0x10), blockCount = I32(d, egd + 0x1C);
        int table = egd + 0x24, dataStart = dca + dcaSize;
        var outb = new byte[total];
        int pos = 0;
        for (int i = 0; i < blockCount; i++)
        {
            int eo = table + i * 0x10, off = I32(d, eo + 4), size = I32(d, eo + 8), comp = I32(d, eo + 0xC);
            int want = (int)Math.Min(blockSize, total - pos);
            int src = dataStart + off;
            if (comp == 0) { Array.Copy(d, src, outb, pos, Math.Min(size, want)); }
            else
            {
                using var ms = new MemoryStream(d, src, size);                    // raw deflate, no zlib header
                using var z = new DeflateStream(ms, CompressionMode.Decompress);
                int got = 0; while (got < want) { int n = z.Read(outb, pos + got, want - got); if (n <= 0) break; got += n; }
                if (got != want) throw new InvalidDataException("A block did not decompress to the expected size.");
            }
            pos += want;
        }
        return outb;
    }

    static Dictionary<uint, string> ParseFmg(byte[] f)
    {
        if (U32(f, 0) != 0x00010000) throw new InvalidDataException("Unexpected text table.");
        uint groups = U32(f, 12), strings = U32(f, 16), table = U32(f, 20);
        var offs = new uint[strings];
        for (int i = 0; i < strings; i++) offs[i] = U32(f, (int)table + 4 * i);
        var res = new Dictionary<uint, string>();
        for (uint g = 0; g < groups; g++)
        {
            int go = 0x1C + (int)g * 12;
            uint first = U32(f, go), firstId = U32(f, go + 4), lastId = U32(f, go + 8);
            for (uint k = 0; k <= lastId - firstId; k++)
            {
                uint so = offs[first + k]; if (so == 0) continue;
                int e = (int)so; while (e + 1 < f.Length && !(f[e] == 0 && f[e + 1] == 0 && (e - so) % 2 == 0)) e++;
                var name = Encoding.BigEndianUnicode.GetString(f, (int)so, e - (int)so).Trim();
                if (name.Length > 0) res[firstId + k] = name;
            }
        }
        return res;
    }

    // goods 10, weapons 11, armor 12, accessories 13, spells 14: the file ids in the archive
    public static Dictionary<string, Dictionary<uint, string>> Read(string file)
    {
        var d = File.ReadAllBytes(file);
        if (d.Length > 3 && d[0] == 'D' && d[1] == 'C' && d[2] == 'X') d = Decompress(d);
        if (d.Length < 0x20 || Encoding.ASCII.GetString(d, 0, 4) != "BND3") throw new InvalidDataException("Not a text archive (expected BND3).");
        int count = I32(d, 0x10);
        var files = new Dictionary<int, byte[]>();
        for (int i = 0; i < count; i++)
        {
            int o = 0x20 + i * 0x18, size = I32(d, o + 4), off = I32(d, o + 8), id = I32(d, o + 12);
            files[id] = d[off..(off + size)];
        }
        var keys = new[] { (10, "goods"), (11, "weapons"), (12, "armor"), (13, "accessories"), (14, "spells") };
        var res = new Dictionary<string, Dictionary<uint, string>>();
        foreach (var (id, key) in keys)
        {
            if (!files.TryGetValue(id, out var f)) throw new InvalidDataException("The archive has no " + key + " text.");
            res[key] = ParseFmg(f);
        }
        return res;
    }

    public static void Write(Dictionary<string, Dictionary<uint, string>> tables, string path)
    {
        var o = tables.ToDictionary(k => k.Key, k => k.Value.OrderBy(x => x.Key).ToDictionary(x => x.Key.ToString(), x => x.Value));
        var opt = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(o, opt), new UTF8Encoding(false));
    }
}
