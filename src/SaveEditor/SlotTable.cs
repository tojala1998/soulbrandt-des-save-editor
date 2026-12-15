using System.Security.Cryptography;

namespace SaveEditor;

// The game's slot list: the file the title screen's character select is drawn from. It sits beside the characters under the name of a fifth
// slot (04USER.DAT, with 104USER.DAT and 204USER.DAT as its other generations) and is not a character itself.
//   0x20C  one byte per slot (4 slots): 1 = the slot is in use (listed on the select screen), 0 = empty.
//   0x210  one 0x140-byte record per slot: what the select screen shows, copied from the character file when the game saves:
//          +0x00  0 for slot 0, FFFFFFFF for the others          +0x04  unknown (kept as it is)
//          +0x0C  name (UTF-16, from 0xD4)                      +0x30  soul level
//          +0x34  play time in seconds (the file's 0x08 is ms)   +0x38  4 bytes from 0xC8      +0x3C  4 bytes from 0x04 (save stage)
//          +0x4C  01871020                                      +0x54  4 bytes from 0x14364   +0x58  4 bytes from 0x14360
//          +0x5C  appearance, 0x80 bytes from 0x14368           +0xEC  0185A8B8                +0xF0  equipment, 0x50 bytes from 0x280
// A record built this way matches the game's own byte for byte (checked against eight game-made records, PS3 and Soulbrandt). The game keeps
// no checksum of the list. A character file copied into a folder without its record is never shown in game: that is what this class fixes.
public sealed class SlotTable
{
    public const int SlotCount = 4, OffFlags = 0x20C, OffRecords = 0x210, RecordSize = 0x140;
    public readonly string Folder;
    public readonly List<string> Files;   // the list's generations in this folder (written together), newest last
    readonly byte[] data;                 // the newest one

    SlotTable(string folder, List<string> files, byte[] data) { Folder = folder; Files = files; this.data = data; }

    // A slot's file names: slot 0 is USER.DAT / 1USER.DAT / 2USER.DAT, slot N is 0NUSER.DAT / 10NUSER.DAT / 20NUSER.DAT; the list is slot 4.
    public static string FileName(int slot, int gen) => slot == 0 ? (gen == 0 ? "USER.DAT" : $"{gen}USER.DAT") : (gen == 0 ? $"0{slot}USER.DAT" : $"{gen}0{slot}USER.DAT");
    public static List<string> SlotFiles(string folder, int slot) => Enumerable.Range(0, 3).Select(g => Path.Combine(folder, FileName(slot, g))).Where(File.Exists).ToList();
    // A file's generation digit (the one in front of the slot): 2USER.DAT 2, 102USER.DAT 1, 02USER.DAT 0.
    static int GenOf(string file)
    {
        var s = Path.GetFileName(file); s = s.Substring(0, s.Length - "USER.DAT".Length);
        return s.Length == 1 || s.Length == 3 ? s[0] - '0' : 0;
    }

    static uint U32(byte[] b, int o) => (uint)(b[o] << 24 | b[o + 1] << 16 | b[o + 2] << 8 | b[o + 3]);
    static void W32(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
    static byte[] ReadShared(string f) { using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var ms = new MemoryStream(); fs.CopyTo(ms); return ms.ToArray(); }

    // The folder's slot list, or null when it has none (a folder that isn't one of the game's, or one the game hasn't saved into yet).
    public static SlotTable Load(string folder)
    {
        var files = new List<(string F, byte[] B)>();
        foreach (var f in SlotFiles(folder, 4))
        {
            try { var b = ReadShared(f); if (b.Length == 0x40000 && U32(b, 0) != 0x19) files.Add((f, b)); } catch (Exception) { }
        }
        if (files.Count == 0) return null;
        files = files.OrderBy(x => File.GetLastWriteTimeUtc(x.F)).ToList();
        return new SlotTable(folder, files.Select(x => x.F).ToList(), files[^1].B);
    }

    public bool Listed(int slot) => data[OffFlags + slot] != 0;
    public string RecordName(int slot)
    {
        var sb = new System.Text.StringBuilder(); int o = OffRecords + slot * RecordSize + 0x0C;
        for (int i = 0; i < 16; i++) { int c = data[o + i * 2] << 8 | data[o + i * 2 + 1]; if (c == 0) break; sb.Append((char)c); }
        return sb.ToString();
    }
    byte[] Record(int slot) => data.AsSpan(OffRecords + slot * RecordSize, RecordSize).ToArray();

    // The select-screen record for a character file, as the game writes it. keep04: the old record's unknown word at +0x04.
    public static byte[] BuildRecord(int slot, byte[] ch, int level, byte[] keep04 = null)
    {
        var r = new byte[RecordSize];
        if (slot != 0) W32(r, 0, 0xFFFFFFFF);
        if (keep04 != null) Array.Copy(keep04, 4, r, 4, 4);
        Array.Copy(ch, 0xD4, r, 0x0C, 0x24);
        W32(r, 0x30, (uint)Math.Max(1, level));
        W32(r, 0x34, U32(ch, 0x08) / 1000);
        Array.Copy(ch, 0xC8, r, 0x38, 4);
        Array.Copy(ch, 0x04, r, 0x3C, 4);
        W32(r, 0x4C, 0x01871020);
        Array.Copy(ch, 0x14364, r, 0x54, 4);
        Array.Copy(ch, 0x14360, r, 0x58, 4);
        Array.Copy(ch, 0x14368, r, 0x5C, 0x80);
        W32(r, 0xEC, 0x0185A8B8);
        Array.Copy(ch, 0x280, r, 0xF0, 0x50);
        return r;
    }

    // The entry of a slot the game has never used (the same in every list the game made, apart from the unknown word at +0x04, which is kept).
    public static byte[] EmptyRecord(byte[] keep04 = null)
    {
        var r = new byte[RecordSize];
        W32(r, 0x00, 0xFFFFFFFF);
        if (keep04 != null) Array.Copy(keep04, 4, r, 4, 4);
        W32(r, 0x3C, 0xFFFFFFFF); W32(r, 0x4C, 0x01871020); W32(r, 0x54, 0xFFFFFFFF);
        W32(r, 0x5C, 0x3F000000); W32(r, 0x60, 0x3F000000); W32(r, 0x64, 0x3F000000); W32(r, 0x68, 0x3F800000);
        for (int i = 0x6C; i < 0xD0; i++) r[i] = 0x80;
        W32(r, 0xEC, 0x0185A8B8); W32(r, 0xF0, 1);
        for (int i = 0xFC; i < RecordSize; i++) r[i] = 0xFF;
        return r;
    }
    // Frees a slot in the list: flag off and the never-used entry, as the game's own empty slots are.
    void ClearSlot(int slot)
    {
        var rec = EmptyRecord(Record(slot));
        WriteList(b => { b[OffFlags + slot] = 0; Array.Copy(rec, 0, b, OffRecords + slot * RecordSize, RecordSize); });
    }

    // ---- changes. Each one backs up every *USER.DAT of the folder first (one dated folder in the editor's Backups), then writes.
    static string BackupRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "Backups");

    // Copies every save file of the folder into Backups\slots_<date>_<what>, checked. Returns the backup folder.
    public string Backup(string what)
    {
        string dir; var at = DateTime.Now;
        do { dir = Path.Combine(BackupRoot, $"slots_{at.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture)}_{what}"); at = at.AddSeconds(1); } while (Directory.Exists(dir));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "FOLDER.txt"), Folder + Environment.NewLine);
        foreach (var f in Directory.GetFiles(Folder, "*USER.DAT"))
        {
            var to = Path.Combine(dir, Path.GetFileName(f));
            File.Copy(f, to);
            if (!SHA256.HashData(ReadShared(to)).SequenceEqual(SHA256.HashData(ReadShared(f)))) throw new IOException("The backup of " + Path.GetFileName(f) + " doesn't match the original, so nothing was changed.");
        }
        return dir;
    }

    // Writes the changed flags and records into every generation of the list (only those bytes; the rest of each file is left as it is).
    void WriteList(Action<byte[]> change)
    {
        foreach (var f in Files)
        {
            var b = ReadShared(f);
            change(b);
            var tmp = f + ".editor-tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { fs.Write(b); fs.Flush(true); }
            File.Move(tmp, f, overwrite: true);
            if (!ReadShared(f).SequenceEqual(b)) throw new IOException("The slot list " + Path.GetFileName(f) + " doesn't match what was written. Its backup is in the editor's Backups folder.");
        }
    }

    // Puts a character on the select screen: the character in this slot's own files (newest generation).
    public void List(int slot, byte[] newest, int level)
    {
        var old = Record(slot);
        var rec = BuildRecord(slot, newest, level, old);
        WriteList(b => { b[OffFlags + slot] = 1; Array.Copy(rec, 0, b, OffRecords + slot * RecordSize, RecordSize); });
    }

    // Takes a slot off the select screen. Its files stay (and still show in the editor, as not listed).
    public void Unlist(int slot) => WriteList(b => b[OffFlags + slot] = 0);

    // Copies a character from somewhere else (another folder, a PS3 save) into an empty slot here and lists it. Each of its files keeps its
    // generation digit (102USER.DAT and 202USER.DAT into slot 3 become 103USER.DAT and 203USER.DAT).
    public void Import(IReadOnlyList<string> sourceFiles, int slot, byte[] newest, int level)
    {
        if (Listed(slot) || SlotFiles(Folder, slot).Count > 0) throw new InvalidOperationException("That slot isn't empty.");
        var used = new HashSet<int>(); var written = new List<string>();
        try
        {
            foreach (var src in sourceFiles)
            {
                int g = GenOf(src); if (used.Contains(g)) g = Enumerable.Range(0, 3).First(x => !used.Contains(x)); used.Add(g);
                var to = Path.Combine(Folder, FileName(slot, g));
                File.Copy(src, to); written.Add(to);
                if (!SHA256.HashData(ReadShared(to)).SequenceEqual(SHA256.HashData(ReadShared(src)))) throw new IOException("The copy of " + Path.GetFileName(src) + " doesn't match the original.");
            }
            List(slot, newest, level);
        }
        catch (Exception) { foreach (var w in written) { try { File.Delete(w); } catch (Exception) { } } throw; }
    }

    // ---- the editor's storage: characters taken out of a slot are kept here, one folder each, until they are imported again.
    public static string StoreRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "Stored characters");

    // Moves a slot's character into the storage (copied and checked first, then removed from the slot) and frees the slot. Returns its folder there.
    public string Store(int slot, string name, string className, int level)
    {
        var files = SlotFiles(Folder, slot);
        if (files.Count == 0) throw new InvalidOperationException("That slot has no character files.");
        string safe = string.Concat((name ?? "character").Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
        string dir; var at = DateTime.Now;
        do { dir = Path.Combine(StoreRoot, $"{safe} {at.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture)}"); at = at.AddSeconds(1); } while (Directory.Exists(dir));
        Directory.CreateDirectory(dir);
        try
        {
            foreach (var f in files)
            {
                var to = Path.Combine(dir, Path.GetFileName(f));
                File.Copy(f, to);
                if (!SHA256.HashData(ReadShared(to)).SequenceEqual(SHA256.HashData(ReadShared(f)))) throw new IOException("The stored copy of " + Path.GetFileName(f) + " doesn't match the original.");
            }
            File.WriteAllText(Path.Combine(dir, "STORED.txt"), $"{name}  ({className}, Soul Level {level})\r\nTaken from slot {slot + 1} of {Folder}\r\non {DateTime.Now:g}\r\n");
        }
        catch (Exception) { try { Directory.Delete(dir, true); } catch (Exception) { } throw; }
        ClearSlot(slot);
        foreach (var f in files) File.Delete(f);
        return dir;
    }

    // Deletes a slot's character: its files go and the slot is taken off the list. (The caller backs the folder up first, so it can be put back.)
    public void Delete(int slot)
    {
        var files = SlotFiles(Folder, slot);
        ClearSlot(slot);
        foreach (var f in files) File.Delete(f);
    }

    // Swaps two slots: their files (every generation, renamed) and their select-screen entries. Either slot may be empty.
    public void Swap(int a, int b)
    {
        if (a == b) return;
        var fa = SlotFiles(Folder, a); var fb = SlotFiles(Folder, b);
        var moves = new List<(string From, string To)>();
        void Move(string from, string to) { File.Move(from, to); moves.Add((from, to)); }
        try
        {
            var tmp = new List<(string Tmp, int Gen)>();
            foreach (var f in fa) { var t = f + ".slot-move"; Move(f, t); tmp.Add((t, GenOf(f))); }
            foreach (var f in fb) Move(f, Path.Combine(Folder, FileName(a, GenOf(f))));
            foreach (var (t, g) in tmp) Move(t, Path.Combine(Folder, FileName(b, g)));
        }
        catch (Exception)
        {
            for (int i = moves.Count - 1; i >= 0; i--) { try { File.Move(moves[i].To, moves[i].From); } catch (Exception) { } }
            throw;
        }
        var ra = Record(a); var rb = Record(b);
        byte la = data[OffFlags + a], lb = data[OffFlags + b];
        W32(rb, 0, a == 0 ? 0u : 0xFFFFFFFF); W32(ra, 0, b == 0 ? 0u : 0xFFFFFFFF);
        WriteList(d =>
        {
            Array.Copy(rb, 0, d, OffRecords + a * RecordSize, RecordSize); Array.Copy(ra, 0, d, OffRecords + b * RecordSize, RecordSize);
            d[OffFlags + a] = lb; d[OffFlags + b] = la;
        });
    }
}
