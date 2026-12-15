using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;

namespace SaveEditor;

// Help > Check for updates: asks GitHub for the project's newest release, and can install it in place.
// Installing downloads the release zip, unpacks it in the temp folder, copies the editor as it is now into the editor's own folder
// (%LOCALAPPDATA%\Soulbrandt Save Editor\App backups\<version>) and starts a small script. The script waits for the editor to close, copies the
// new files over the old ones (names.json and the other files made from your game are not in a release, so they stay) and starts the editor again.
static class Updater
{
    public const string Repo = "tojala1998/soulbrandt-des-save-editor";
    public const string RepoUrl = "https://github.com/" + Repo;
    const string ExeName = "DeS-Soulbrandt-SaveEditor.exe";

    public sealed record Release(Version Version, string Tag, string ZipUrl, string ZipName, long ZipSize, string Page, string Notes);

    // The running version (the project's <Version>), as major.minor.patch.
    public static Version Current
    {
        get
        {
            var v = typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }
    public static string CurrentText => "v" + Current.ToString(3);

    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("DeS-Soulbrandt-SaveEditor/" + Current.ToString(3));
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    static Version ParseTag(string tag)
    {
        var s = (tag ?? "").Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(new[] { '-', '+', ' ' }); if (cut >= 0) s = s[..cut];
        return Version.TryParse(s, out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : null;
    }

    // The newest release on GitHub (drafts and pre-releases are not offered).
    public static async Task<Release> LatestAsync()
    {
        using var c = Client();
        using var doc = JsonDocument.Parse(await c.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest"));
        var r = doc.RootElement;
        string tag = r.GetProperty("tag_name").GetString();
        var v = ParseTag(tag) ?? throw new InvalidDataException("The newest release has a tag that isn't a version number: " + tag);
        string url = null, name = null; long size = 0;
        foreach (var a in r.GetProperty("assets").EnumerateArray())
        {
            string n = a.GetProperty("name").GetString();
            if (n != null && n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { url = a.GetProperty("browser_download_url").GetString(); name = n; size = a.GetProperty("size").GetInt64(); break; }
        }
        return new Release(v, tag, url, name, size, r.TryGetProperty("html_url", out var h) ? h.GetString() : RepoUrl + "/releases",
            r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "");
    }

    // Downloads and unpacks the release, backs up the editor as it is now, and starts the script that swaps the files once the editor has closed.
    // Returns null when all is ready (the caller then closes the editor), or why it couldn't.
    public static async Task<string> PrepareInstallAsync(Release r)
    {
        if (r.ZipUrl == null) return "That release has no zip to install. Download it from the release page instead.";
        string appDir = AppContext.BaseDirectory.TrimEnd('\\');
        if (!File.Exists(Path.Combine(appDir, ExeName))) return "The editor isn't running from its own folder, so it can't update itself here.";
        try
        {
            // The editor's folder has to be writable (it is when the editor was unzipped somewhere of your own).
            string probe = Path.Combine(appDir, ".update-write-test"); File.WriteAllText(probe, ""); File.Delete(probe);
        }
        catch (Exception) { return "The editor can't write to its own folder (" + appDir + "). Unzip the new release yourself instead."; }

        string work = Path.Combine(Path.GetTempPath(), "DeS-SaveEditor-update", r.Tag + "_" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(work);
        string zip = Path.Combine(work, r.ZipName ?? "update.zip"), files = Path.Combine(work, "files");
        using (var c = Client())
        using (var s = await c.GetStreamAsync(r.ZipUrl))
        using (var f = File.Create(zip)) await s.CopyToAsync(f);
        ZipFile.ExtractToDirectory(zip, files);
        var exe = Directory.GetFiles(files, ExeName, SearchOption.AllDirectories).FirstOrDefault();
        if (exe == null) return "The downloaded release doesn't contain " + ExeName + ", so nothing was changed.";
        string src = Path.GetDirectoryName(exe);

        // The editor as it is now, so the update can be undone by copying these back.
        string backup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "App backups",
            CurrentText + "_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
        Directory.CreateDirectory(backup);
        foreach (var file in Directory.GetFiles(appDir)) File.Copy(file, Path.Combine(backup, Path.GetFileName(file)), true);

        string log = Path.Combine(work, "update.log"), script = Path.Combine(work, "update.cmd");
        int pid = Environment.ProcessId;
        File.WriteAllText(script, string.Join("\r\n", new[]
        {
            "@echo off",
            "rem Soulbrandt Save Editor update: wait for the editor to close, copy the new files over it, start it again.",
            ":wait",
            $"tasklist /FI \"PID eq {pid}\" 2>nul | find \"{pid}\" >nul && (timeout /t 1 /nobreak >nul & goto wait)",
            $"robocopy \"{src}\" \"{appDir}\" /E /R:5 /W:1 /NP > \"{log}\"",
            $"if errorlevel 8 (echo Copy failed. The old version is backed up in \"{backup}\". >> \"{log}\")",
            $"start \"\" \"{Path.Combine(appDir, ExeName)}\"",
        }) + "\r\n");
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"\"{script}\"\"") { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        return null;
    }

    public static void OpenPage(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
    }
}
