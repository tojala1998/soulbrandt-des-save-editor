using System.Text.RegularExpressions;

namespace SaveEditor;

// One character: the save file(s) that hold it. The game keeps two generations of each character (for example USER.DAT and 2USER.DAT);
// both are listed here, oldest first, so an edit can be written to both.
public sealed class CharacterSave
{
    public List<string> Files = new();          // oldest first; the last one is the newest (the one the editor reads)
    public bool IsCoop, InLibrary, IsPs3;              // InLibrary: found in Soulbrandt's save folders (not picked by hand)
    public string Folder => Path.GetDirectoryName(Newest);
    public string Newest => Files[^1];
    public string Name = "?", ClassName = "";
    public int Level, Body, Cls, Slot;          // Slot: the game's slot number (USER.DAT and 2USER.DAT 0, 02USER.DAT and 102USER.DAT 2)
    public DateTime Saved;                      // when the newest file was last written
    // The two generations differ but were written within 2 seconds of each other, so which one is newer is a guess (the later write time is used).
    public bool AmbiguousNewest;
    // Whether the game's slot list shows this character on the select screen (null: not one of the game's folders, or it has no list).
    public bool? Listed;
}

// Finds the user's characters by reading Soulbrandt's own records of where its saves are, instead of asking for a file.
public static class SaveLibrary
{
    const string SaveDirPattern = "*DEMONSS005*";

    // Every place Soulbrandt may keep its "gamedata" folder: the standard one, a portable install beside Soulbrandt.exe (the folder the editor
    // sits in, or one above it), the folder its log says it is using, and the data folders found for the item names.
    public static List<string> DataRoots()
    {
        var roots = new List<string>();
        void Add(string p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            try { p = Path.GetFullPath(p.Trim().Trim('"')); } catch (Exception) { return; }
            if (Directory.Exists(p) && !roots.Any(r => string.Equals(r.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) roots.Add(p);
        }
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt");
        var logDirs = new List<string> { Path.Combine(local, "logs") };
        Add(Path.Combine(local, "gamedata"));

        // A portable Soulbrandt keeps its saves in "gamedata" next to Soulbrandt.exe; the editor is usually in a folder inside that one.
        try
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && d.Parent != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Soulbrandt.exe")))
                {
                    Add(Path.Combine(d.FullName, "gamedata")); logDirs.Add(Path.Combine(d.FullName, "logs")); logDirs.Add(Path.Combine(d.FullName, "data", "logs")); break;
                }
        }
        catch (Exception) { }

        // Soulbrandt writes "[setup] launch: the saves are in <folder>\gamedata (the one data folder)" at the top of its log.
        foreach (var ld in logDirs.Where(Directory.Exists))
            foreach (var name in new[] { "des.log", "coop.log", "des.prev.log", "coop.prev.log" })
            {
                var f = Path.Combine(ld, name); if (!File.Exists(f)) continue;
                try
                {
                    using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var sr = new StreamReader(fs);
                    for (int i = 0; i < 40 && sr.ReadLine() is string line; i++)
                    {
                        var m = Regex.Match(line, @"saves are in\s+(.+?)\s+\(");
                        if (m.Success) Add(m.Groups[1].Value);
                    }
                }
                catch (IOException) { }
            }

        // Data folders used for the item names (their parent holds "gamedata" when Soulbrandt was moved).
        try { foreach (var d in NamesBuilder.SoulbrandtDataFolders()) if (Path.GetDirectoryName(d.TrimEnd('\\', '/')) is string parent) Add(Path.Combine(parent, "gamedata")); }
        catch (Exception) { }
        return roots;
    }

    // Every "savedata" and "savedata-coop" folder under those roots (any PS3 user number), as (folder, isCoop).
    public static List<(string Dir, bool Coop)> GameFolders() => SaveFolders(DataRoots());
    static List<(string Dir, bool Coop)> SaveFolders(List<string> roots)
    {
        var found = new List<(string, bool)>();
        foreach (var r in roots)
        {
            var homes = Path.Combine(r, "dev_hdd0", "home"); if (!Directory.Exists(homes)) continue;
            foreach (var user in Directory.GetDirectories(homes))
                foreach (var (sub, coop) in new[] { ("savedata", false), ("savedata-coop", true) })
                {
                    var s = Path.Combine(user, sub); if (!Directory.Exists(s)) continue;
                    foreach (var dir in Directory.GetDirectories(s, SaveDirPattern))
                        if (!found.Any(x => string.Equals(x.Item1, dir, StringComparison.OrdinalIgnoreCase))) found.Add((dir, coop));
                }
        }
        return found;
    }

    static byte[] ReadShared(string f)
    {
        using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var b = new byte[fs.Length]; int n = 0; while (n < b.Length) { int r = fs.Read(b, n, b.Length - n); if (r <= 0) break; n += r; }
        return b;
    }

    // The game slot a file belongs to: the last two digits before "USER.DAT". "USER.DAT" (and its other generation "2USER.DAT") is slot 0;
    // "0NUSER.DAT", "10NUSER.DAT" and "20NUSER.DAT" are slot N. A name that isn't digits sorts last.
    internal static int SlotNumber(string file)
    {
        var name = Path.GetFileName(file);
        var s = name.Length >= "USER.DAT".Length ? name.Substring(0, name.Length - "USER.DAT".Length) : "";
        if (s.Length < 2) return s.Length == 0 || char.IsAsciiDigit(s[0]) ? 0 : 1000;
        return int.TryParse(s.AsSpan(s.Length - 2), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) && s.All(char.IsAsciiDigit) ? n : 1000;
    }

    // The characters in every save folder: normal ones first, then co-op, each in file (save) order. The slot-list files in the same folders
    // aren't characters and are skipped.
    // The game names a character's other generation by putting a digit in front of the file name: USER.DAT / 2USER.DAT, 02USER.DAT / 202USER.DAT.
    // Two files named like that with the same character name, class and body are a pair however far the game has played them apart.
    static bool IsGenerationPair(string a, string b)
    {
        string x = Path.GetFileNameWithoutExtension(a), y = Path.GetFileNameWithoutExtension(b);
        if (y == "1" + x || y == "2" + x || x == "1" + y || x == "2" + y) return true;
        // Two files that both carry a prefix (102USER.DAT and 202USER.DAT, as in a PS3 save with no plain 02USER.DAT) are the same slot too.
        static string Base(string s) => s.Length == 3 || s == "1" || s == "2" ? s.Substring(1) : s;
        string bx = x.Replace("USER", ""), by = y.Replace("USER", "");
        return bx != by && (bx.Length == 3 || bx == "1" || bx == "2") && (by.Length == 3 || by == "1" || by == "2") && Base(bx) == Base(by);
    }

    // One entry per character in one folder: a character's two generation files are merged into one.
    public static List<CharacterSave> Group(List<(string File, DesSave Save, byte[] Bytes)> chars, bool coop)
    {
        var found = new List<CharacterSave>();
        var used = new HashSet<string>();
        // In slot order; within a slot the plain name first (USER.DAT before 2USER.DAT, 02USER.DAT before 102USER.DAT).
        foreach (var c in chars.OrderBy(c => SlotNumber(c.File)).ThenBy(c => Path.GetFileName(c.File).Length).ThenBy(c => c.File, StringComparer.OrdinalIgnoreCase))
        {
            if (used.Contains(c.File)) continue;
            used.Add(c.File);
            // The other generation: same folder, same name, class and body, and the file the game names as this one's other generation.
            // Only ever one partner, so two characters that happen to look alike are never merged.
            var same = chars.Where(o => !used.Contains(o.File) && o.Save.Name == c.Save.Name && o.Save.Cls == c.Save.Cls && o.Save.Body == c.Save.Body).ToList();
            var named = same.Where(o => IsGenerationPair(c.File, o.File)).ToList();
            var twin = named.Count == 1 ? named[0] : default;
            var files = new List<(string File, DesSave Save, byte[] Bytes)> { c };
            if (twin.File != null) { files.Add(twin); used.Add(twin.File); }
            files = files.OrderBy(x => File.GetLastWriteTime(x.File)).ToList();
            var newest = files[^1];
            // Two different files written within 2 seconds: the write times can't be trusted to say which is newer. The file names don't say it
            // either (the order the game rotates the names in is not known), so the later write time is kept and the entry is flagged.
            bool ambiguous = files.Count == 2 && !files[0].Bytes.AsSpan().SequenceEqual(files[1].Bytes)
                && Math.Abs((File.GetLastWriteTimeUtc(files[1].File) - File.GetLastWriteTimeUtc(files[0].File)).TotalSeconds) <= 2;
            found.Add(new CharacterSave
            {
                Files = files.Select(x => x.File).ToList(), IsCoop = coop, InLibrary = true,
                Name = newest.Save.Name, ClassName = newest.Save.ClassName, Cls = newest.Save.Cls, Body = newest.Save.Body, Level = newest.Save.Level,
                Slot = files.Min(x => SlotNumber(x.File)), Saved = File.GetLastWriteTime(newest.File), AmbiguousNewest = ambiguous
            });
        }
        return found;
    }

    // extraFolder: list only this folder's character files (a folder given on the command line, such as a PS3 save).
    public static List<CharacterSave> Discover(out List<string> searched, string extraFolder = null)
    {
        var roots = DataRoots();
        searched = roots;
        var result = new List<CharacterSave>();
        // With a folder given, only that folder is listed.
        var folders = new List<(string Dir, bool Coop)>();
        bool custom = !string.IsNullOrWhiteSpace(extraFolder) && Directory.Exists(extraFolder);
        if (custom)
        {
            var full = Path.GetFullPath(extraFolder);
            folders.Add((full, full.Contains("savedata-coop", StringComparison.OrdinalIgnoreCase)));
        }
        else folders = SaveFolders(roots);
        foreach (var (dir, coop) in folders)
        {
            var grouped = InFolder(dir, coop);
            if (custom)
            {
                bool underSoulbrandt = roots.Any(r => dir.StartsWith(r.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
                foreach (var g in grouped) { g.InLibrary = underSoulbrandt; g.IsPs3 = !underSoulbrandt && File.Exists(Path.Combine(dir, "PARAM.SFO")); }
            }
            foreach (var g in grouped) if (!g.InLibrary) g.Listed = null;
            result.AddRange(grouped);
        }
        return result.OrderBy(c => c.IsCoop).ThenBy(c => c.Slot).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // One folder's characters, each marked with whether the folder's slot list shows it (its slot is in use and holds its name).
    public static List<CharacterSave> InFolder(string dir, bool coop)
    {
        var chars = new List<(string File, DesSave Save, byte[] Bytes)>();
        foreach (var f in Directory.GetFiles(dir, "*USER.DAT"))
            try { var b = ReadShared(f); chars.Add((f, DesSave.Parse(b), b)); }
            catch (Exception) { }   // a slot list, or a file the game has open
        var grouped = Group(chars, coop);
        var table = SlotTable.Load(dir);
        if (table != null)
            foreach (var g in grouped) g.Listed = g.Slot < SlotTable.SlotCount && table.Listed(g.Slot) && table.RecordName(g.Slot) == g.Name;
        return grouped;
    }

    // A file given on the command line or picked by hand: use its character from the library when it's there (so both files get saved),
    // otherwise just that file.
    public static CharacterSave ForPath(string path)
    {
        string full; try { full = Path.GetFullPath(path); } catch (Exception) { full = path; }
        try
        {
            var hit = Discover(out _).FirstOrDefault(c => c.Files.Any(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase)));
            if (hit != null) return hit;
            // Not one of Soulbrandt's: the other files of its own folder may hold its second generation (and say it is a PS3 save).
            hit = Discover(out _, Path.GetDirectoryName(full)).FirstOrDefault(c => c.Files.Any(f => string.Equals(f, full, StringComparison.OrdinalIgnoreCase)));
            if (hit != null) return hit;
        }
        catch (Exception) { }
        var one = new CharacterSave { Files = { full }, IsCoop = full.Contains("savedata-coop", StringComparison.OrdinalIgnoreCase) };
        try { var m = DesSave.Parse(ReadShared(full)); one.Name = m.Name; one.ClassName = m.ClassName; one.Cls = m.Cls; one.Body = m.Body; one.Level = m.Level; one.Saved = File.GetLastWriteTime(full); } catch (Exception) { }
        return one;
    }
}
