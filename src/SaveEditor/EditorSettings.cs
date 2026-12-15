using System.Globalization;
using System.Text;

namespace SaveEditor;

// The editor's own few settings, kept in %LOCALAPPDATA%\Soulbrandt Save Editor\settings.txt as "name=value" lines:
// the folder the chooser lists, and each window's last position and size factor.
// Two editors can be open at once, so every change reads the file, changes it and writes it back while holding a named system mutex, and the new
// text goes to a temporary file that then replaces settings.txt (a reader never sees a half-written or emptied file). Reads are cached until the
// file's write time or length changes.
public static class EditorSettings
{
    const string MutexName = @"Local\SoulbrandtSaveEditorSettings";
    static readonly TimeSpan MutexWait = TimeSpan.FromSeconds(3);
    static readonly UTF8Encoding Utf8 = new(false);
    static readonly object gate = new();   // the threads of this process
    static Dictionary<string, string> cache;
    static DateTime cacheStamp; static long cacheLength = -1;

    static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "settings.txt");

    // The file's write time and length (MinValue and -1 when it isn't there): the cache key.
    static (DateTime Stamp, long Length) FileKey(string path)
    {
        var fi = new FileInfo(path);
        return fi.Exists ? (fi.LastWriteTimeUtc, fi.Length) : (DateTime.MinValue, -1);
    }

    // Reads and parses the file. An empty set when there is no file; null when it is there but can't be read (so a write never replaces it with less).
    static Dictionary<string, string> Load(string path, out DateTime stamp, out long length)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                (stamp, length) = FileKey(path);
                var d = new Dictionary<string, string>(StringComparer.Ordinal);
                if (length < 0) return d;
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Utf8, true);
                while (sr.ReadLine() is string line)
                {
                    int i = line.IndexOf('=');
                    if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
                return d;
            }
            catch (FileNotFoundException) { stamp = DateTime.MinValue; length = -1; return new Dictionary<string, string>(StringComparer.Ordinal); }
            catch (DirectoryNotFoundException) { stamp = DateTime.MinValue; length = -1; return new Dictionary<string, string>(StringComparer.Ordinal); }
            catch (IOException) when (attempt < 5) { Thread.Sleep(20); }   // being replaced by the other editor right now
            catch (Exception) { stamp = DateTime.MinValue; length = -1; return null; }
        }
    }

    // The settings as they are now: the cached copy while the file is unchanged. Callers must not change the returned dictionary.
    static Dictionary<string, string> Current()
    {
        lock (gate)
        {
            var path = FilePath;
            (DateTime, long) key;
            try { key = FileKey(path); } catch (Exception) { key = (DateTime.MaxValue, -2); }
            if (cache != null && key == (cacheStamp, cacheLength)) return cache;
            var d = Load(path, out var stamp, out var length);
            if (d == null) return cache ?? new Dictionary<string, string>(StringComparer.Ordinal);   // unreadable right now: the last good copy
            cache = d; cacheStamp = stamp; cacheLength = length;
            return d;
        }
    }

    // A copy of every setting.
    static Dictionary<string, string> Read() => new(Current(), StringComparer.Ordinal);

    // Replaces every setting with d (in one locked write).
    static void Write(Dictionary<string, string> d) => Update(cur =>
    {
        bool same = cur.Count == d.Count && d.All(x => cur.TryGetValue(x.Key, out var v) && v == x.Value);
        cur.Clear(); foreach (var x in d) cur[x.Key] = x.Value;
        return !same;
    });

    // One read-modify-write of the file under the named mutex. change returns whether it changed anything (nothing is written if not).
    static void Update(Func<Dictionary<string, string>, bool> change)
    {
        lock (gate)
        {
            Mutex mutex = null; bool owned = false;
            try
            {
                try { mutex = new Mutex(false, MutexName); owned = mutex.WaitOne(MutexWait); }
                catch (AbandonedMutexException) { owned = true; }   // the other editor quit while holding it: it is ours now
                catch (Exception) { }                               // no mutex (or timed out): go on without it; the file is still replaced whole
                var path = FilePath;
                var d = Load(path, out _, out _);
                if (d == null) return;   // there but unreadable: leave it alone rather than write a file with settings missing
                if (!change(d)) return;
                WriteFile(path, d);
            }
            catch (Exception) { }
            finally
            {
                if (owned) try { mutex.ReleaseMutex(); } catch (Exception) { }
                mutex?.Dispose();
            }
        }
    }

    // Writes d to a temporary file beside settings.txt, then moves it over settings.txt.
    static void WriteFile(string path, Dictionary<string, string> d)
    {
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var tmp = Path.Combine(dir, "settings." + Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(tmp, string.Concat(d.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value + "\n")), Utf8);
            for (int attempt = 0; ; attempt++)
            {
                try { File.Move(tmp, path, true); break; }
                catch (IOException) when (attempt < 5) { Thread.Sleep(20); }                  // a reader has it open without sharing delete
                catch (UnauthorizedAccessException) when (attempt < 5) { Thread.Sleep(20); }
            }
            var (stamp, length) = FileKey(path);
            cache = new Dictionary<string, string>(d, StringComparer.Ordinal); cacheStamp = stamp; cacheLength = length;
        }
        finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch (Exception) { } }
    }

    public static string Get(string key) => key != null && Current().TryGetValue(key, out var v) && v.Length > 0 ? v : null;

    public static void Set(string key, string value) => SetMany((key, value));

    // Several settings in one read-modify-write. A null or empty value removes its key.
    public static void SetMany(params (string Key, string Value)[] pairs)
    {
        if (pairs == null || pairs.Length == 0) return;
        Update(d =>
        {
            bool changed = false;
            foreach (var (key, value) in pairs)
            {
                if (string.IsNullOrEmpty(key)) continue;
                if (string.IsNullOrEmpty(value)) changed |= d.Remove(key);
                else if (!d.TryGetValue(key, out var old) || old != value) { d[key] = value; changed = true; }
            }
            return changed;
        });
    }

    public static int? GetInt(string key) => int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;
    public static void SetInt(string key, int value) => Set(key, value.ToString(CultureInfo.InvariantCulture));
    public static double? GetDouble(string key) => double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0.2 && v < 6 ? v : null;
    public static void SetDouble(string key, double value) => Set(key, value.ToString("0.###", CultureInfo.InvariantCulture));

    // The folder of character files the selector lists instead of Soulbrandt's own folders; null = Soulbrandt's.
    public static string SaveFolder
    {
        get => Get("saveFolder");
        set => Set("saveFolder", value);
    }
}
