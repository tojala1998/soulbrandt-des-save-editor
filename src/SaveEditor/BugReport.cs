using System.Diagnostics;
using System.Drawing;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

// What the open character adds to a bug report (none when no character is open).
public sealed record ReportCharacter(string Name, string Summary, IReadOnlyList<string> Files, byte[] Unsaved, IReadOnlyList<string> Changes, string Backup, DateTime BackupWhen);

// The editor's error log, and the pieces a bug report is made of. Every text that goes into a report has the user's Windows name, PC name
// and user folders taken out (Scrub). The game's own text and data (names.json, gamedata.json) never go in.
public static class BugReport
{
    static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string AppDir => Path.Combine(LocalAppData, "Soulbrandt Save Editor");
    public static string ErrorLog => Path.Combine(AppDir, "errors.log");
    public static string ReportsDir => Path.Combine(AppDir, "Reports");
    public static string SettingsFile => Path.Combine(AppDir, "settings.txt");
    public static string SoulbrandtLog => Path.Combine(LocalAppData, "Soulbrandt", "logs", "des.log");
    // The report service (a Cloudflare Worker, report-worker/ in the repo) that files reports privately. Empty: reports go through a public GitHub issue.
    public const string Endpoint = "https://des-save-editor-reports.tylerjojala1998.workers.dev";
    static readonly Mutex logLock = new(false, "SoulbrandtSaveEditor.errors.log");   // shared by every copy of the editor that is open

    // Every error the editor shows or runs into, with the time. Kept to about the last 128 KB.
    public static void LogError(string where, string text)
    {
        try
        {
            bool held = false;
            try { held = logLock.WaitOne(2000); } catch (AbandonedMutexException) { held = true; }
            try
            {
                Directory.CreateDirectory(AppDir);
                File.AppendAllText(ErrorLog, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {Updater.CurrentText}  {where}\r\n{(text ?? "").TrimEnd()}\r\n\r\n");
                if (new FileInfo(ErrorLog).Length > 256 * 1024)
                {
                    var t = File.ReadAllText(ErrorLog);
                    t = t[^Math.Min(t.Length, 128 * 1024)..];
                    int start = t.IndexOf("\r\n[", StringComparison.Ordinal);   // start at a whole entry
                    File.WriteAllText(ErrorLog, start >= 0 ? t[(start + 2)..] : t);
                }
            }
            finally { if (held) logLock.ReleaseMutex(); }
        }
        catch (Exception) { }   // the log never gets in the way
    }

    // Takes the user's folders, Windows user name and PC name out of a text.
    public static string Scrub(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        var swaps = new List<(string From, string To)>();
        const RegexOptions O = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        foreach (var v in new[] { "OneDriveCommercial", "OneDriveConsumer", "OneDrive" })
            if (Environment.GetEnvironmentVariable(v) is string p) swaps.Add((p.TrimEnd('\\'), "%" + v + "%"));
        swaps.Add((Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\'), "%USERPROFILE%"));
        foreach (var (from, to) in swaps.Where(x => x.From.Length > 3).OrderByDescending(x => x.From.Length).ToList())
        {
            s = Regex.Replace(s, Regex.Escape(from), to, O);
            s = Regex.Replace(s, Regex.Escape(from.Replace('\\', '/')), to, O);
        }
        // A work OneDrive folder is named after the organization ("OneDrive - Contoso"): taken out wherever it shows.
        if (Environment.GetEnvironmentVariable("OneDriveCommercial") is string od && Path.GetFileName(od.TrimEnd('\\')) is { Length: > 9 } odName)
            s = Regex.Replace(s, Regex.Escape(odName), "OneDrive - <org>", O);
        string host = null; try { host = System.Net.Dns.GetHostName(); } catch (Exception) { }
        var words = new List<(string Word, string To)> { (Environment.UserName, "<user>"), (Environment.MachineName, "<pc>"), (host, "<pc>"), (Environment.GetEnvironmentVariable("USERDOMAIN"), "<domain>") };
        foreach (var (word, to) in words.Where(w => !string.IsNullOrEmpty(w.Word)).OrderByDescending(w => w.Word.Length).ToList())
        {
            if (word.Length >= 3) s = Regex.Replace(s, @"(?<![A-Za-z0-9])" + Regex.Escape(word) + @"(?![A-Za-z0-9])", to, O);
            else s = Regex.Replace(s, @"(?<=[\\/])" + Regex.Escape(word) + @"(?=[\\/])", to, O);   // a very short name: only as a folder in a path
        }
        return s;
    }

    static byte[] ReadShared(string f)
    {
        using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream(); fs.CopyTo(ms); return ms.ToArray();
    }
    public static string ReadText(string f) => Encoding.UTF8.GetString(ReadShared(f));

    // Soulbrandt's first log line names its version: "[des] DemonsSoulsRecomp 0.2.2, ps3recomp ..., game dump ...".
    public static string SoulbrandtVersion(bool full = false)
    {
        try
        {
            using var sr = new StringReader(ReadText(SoulbrandtLog));
            for (int i = 0; i < 400 && sr.ReadLine() is string line; i++)
            {
                var m = Regex.Match(line, @"^\[des\]\s+(?:DemonsSoulsRecomp|Soulbrandt)\s+v?(\d[\w.\-]*),?\s*(.*)$");
                if (m.Success) return full && m.Groups[2].Value.Trim().Length > 0 ? m.Groups[1].Value + " (" + m.Groups[2].Value.Trim() + ")" : m.Groups[1].Value;
            }
        }
        catch (Exception) { }
        return null;
    }

    public static string Versions(ReportCharacter ch, int dpi)
    {
        var full = typeof(BugReport).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
        var sb = new StringBuilder();
        sb.AppendLine($"Editor: {Updater.CurrentText}{(full != null ? " (" + full + ")" : "")}");
        sb.AppendLine($"Soulbrandt: {SoulbrandtVersion(true) ?? "no version in its log"}");
        sb.AppendLine($"Windows: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($".NET: {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"Display: {dpi} dpi ({dpi * 100 / 96}%), editor zoom {Math.Round(UiScale.Value * 100)}%");
        sb.AppendLine($"Game data: version {GameData.Version}, {GameData.Weapons.Count} weapon versions");
        sb.AppendLine($"Editor folder: {Scrub(AppContext.BaseDirectory.TrimEnd('\\'))}");
        if (ch != null)
        {
            sb.AppendLine($"Character: {ch.Name}, {ch.Summary}");
            foreach (var f in ch.Files) sb.AppendLine($"  file: {Scrub(f)}");
        }
        return sb.ToString();
    }

    static bool inCrash;
    static readonly HashSet<string> offered = new();   // errors already offered for a report: a repeat is only logged
    // An error nothing else caught: logged, then the user is asked whether to report it.
    public static void OnCrash(Exception ex)
    {
        LogError("Unexpected error", ex.ToString());
        if (inCrash || !offered.Add(ex.GetType().FullName + ": " + ex.Message)) return;
        inCrash = true;
        try
        {
            Form owner = MainForm.Active is { IsDisposed: false, Visible: true } m ? m : Form.ActiveForm;
            using var d = new DarkMessageBox("Something went wrong in the editor:\n\n" + ex.Message + "\n\nWould you like to report it? You'll see everything that goes into the report first, and nothing is sent until you click Send report and agree.\n\nIf the editor acts strangely after this, close it and open it again.",
                "Something went wrong", DarkMessageBoxIcon.Error, DarkDialogButton.YesNo) { StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen, MaximumWidth = 480 };
            if (d.ShowDialog(owner) != DialogResult.Yes) return;
            ReportCharacter ch = null;
            try { ch = MainForm.Active?.ReportInfo(); } catch (Exception) { }
            BugReportDialog.Show(owner, ch, ex);
        }
        catch (Exception e2) { LogError("While reporting an error", e2.ToString()); }
        finally { inCrash = false; }
    }
}

// Help > Report a bug (and the offer after an unexpected error). The user describes the problem; "Attach report files" (ticked) adds the files
// that help find it. Send report asks for consent with the list of files, then a progress window gathers them into one zip and uploads it to
// the report service (BugReport.Endpoint), which files it privately for the author. If Endpoint is empty or sending fails, the editor shows the
// zip in File Explorer and opens a new public GitHub issue with the description filled in, for the user to drag the zip into and post.
public sealed class BugReportDialog : DarkForm
{
    sealed record Part(string Label, Action<List<(string Name, byte[] Data)>, StringBuilder> Add);
    readonly DarkTextBox title = new() { MaxLength = 120 };
    readonly DarkTextBox details = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, WordWrap = true };
    readonly DarkCheckBox attach = new() { Text = "Attach report files (Recommended)", Checked = true, AutoSize = true };
    readonly List<Part> parts;
    readonly ReportCharacter ch;
    readonly Exception error;
    readonly int dpi;
    string zipPath;
    string sentId;   // the report service's id for the last report sent

    public static void Show(IWin32Window owner, ReportCharacter ch, Exception error = null)
    {
        var form = owner as Form;
        bool shown = form is { Visible: true, IsDisposed: false };
        using var d = new BugReportDialog(shown ? Consts.ZoomOf(form) : UiScale.Value, ch, error);
        if (!shown) d.StartPosition = FormStartPosition.CenterScreen;
        d.ShowDialog(shown ? form : null);
    }

    BugReportDialog(double zoom, ReportCharacter ch, Exception error)
    {
        this.ch = ch; this.error = error; dpi = DeviceDpi;
        parts = Parts().ToList();
        double z = zoom > 0 ? zoom : 1;
        int P(int v) => (int)Math.Round(v * z);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent; AppIcon.Apply(this);
        Font = new Font("Segoe UI", (float)(10 * z * 96.0 / DeviceDpi));
        var small = new Font("Segoe UI", (float)(9 * z * 96.0 / DeviceDpi));
        Text = "Report a bug";
        int W = P(560), x = P(14), y = P(12);

        DarkLabel Label(string text, Font f = null, Color? color = null)
        {
            var l = new DarkLabel { Text = text, AutoSize = false, Location = new Point(x, y), Width = W - 2 * x };
            Controls.Add(l);   // first, so the label has the window's font when it is measured
            if (f != null) l.Font = f;
            if (color != null) l.ForeColor = color.Value;
            l.Height = TextRenderer.MeasureText(text, l.Font, new Size(l.Width - l.Padding.Horizontal, int.MaxValue), TextFormatFlags.WordBreak).Height + l.Padding.Vertical + P(2);
            y = l.Bottom + P(6); return l;
        }

        Label(BugReport.Endpoint.Length > 0
            ? "Found something wrong? Describe it here and send it. It goes privately to the editor's author, with the files that help find the problem."
            : "Found something wrong? Describe it here, and the editor gets a report ready for you to post on GitHub.");
        y += P(4);
        Label("Short summary");
        title.SetBounds(x, y, W - 2 * x, title.Height); Controls.Add(title); y = title.Bottom + P(10);
        if (error != null) title.Text = Shorten(BugReport.Scrub("Error: " + error.Message.Split('\n')[0].Trim()), 90);
        Label("What happened? What did you do, what did you expect, and what happened instead? Does it show up in the editor, or only in the game?");
        details.SetBounds(x, y, W - 2 * x, P(120)); Controls.Add(details); y = details.Bottom + P(12);

        attach.Location = new Point(x, y); Controls.Add(attach);
        var what = new DarkLabel { Text = "What's in them?", AutoSize = true, ForeColor = MainForm.GoldColor, Cursor = Cursors.Hand, Font = new Font(Font, FontStyle.Underline) };
        Controls.Add(what);
        what.Location = new Point(attach.Right + P(10), y + (attach.Height - what.Height) / 2);
        what.Click += (s, e) => Say(DarkMessageBoxIcon.Information, "The report files are:\n\n" + FileList() + "\n\n" + Privacy);
        y = attach.Bottom + P(2);
        Label("Without them, I can't promise the bug gets fixed: they show me exactly what the editor saw.", small, Colors.DisabledText);

        var send = new DarkButton { Text = "Send report", Size = new Size(P(130), P(30)) };
        var cancel = new DarkButton { Text = "Cancel", Size = new Size(P(96), P(30)), DialogResult = DialogResult.Cancel };
        y += P(10);
        cancel.Location = new Point(W - x - cancel.Width, y);
        send.Location = new Point(cancel.Left - P(8) - send.Width, y);
        Controls.Add(send); Controls.Add(cancel);
        CancelButton = cancel;
        send.Click += (s, e) => Send();
        ClientSize = new Size(W, send.Bottom + P(14));
        Shown += (s, e) => (title.Text.Length == 0 ? title : details).Focus();
    }

    const string Privacy = "Your Windows user name, PC name and user folders are taken out of every text file. names.json and gamedata.json (the game's own text and data) are never included. A character file holds only that character, its name included.";

    static string Shorten(string s, int max) => s.Length <= max ? s : s[..(max - 3)].TrimEnd() + "...";
    string FileList() => "• report.txt: your description, and the versions of the editor, Soulbrandt, Windows and .NET\n" + string.Join("\n", parts.Select(p => "• " + p.Label));

    // The files the report can hold (besides report.txt, which always has the description and the versions).
    IEnumerable<Part> Parts()
    {
        if (ch != null)
        {
            var files = ch.Files.Where(File.Exists).ToList();
            if (files.Count > 0)
                yield return new Part($"{ch.Name}'s save file{(files.Count > 1 ? "s" : "")} as on disk ({string.Join(", ", files.Select(Path.GetFileName))})", (z, r) =>
                {
                    int i = 0;
                    foreach (var f in files) z.Add(($"save/{(files.Count > 1 ? ++i + "-" : "")}{Path.GetFileName(f)}", ReadShared(f)));
                });
            if (ch.Unsaved != null && ch.Changes.Count > 0)
                yield return new Part($"Your unsaved edits ({ch.Changes.Count} change{(ch.Changes.Count > 1 ? "s" : "")}): the list, and the character as edited", (z, r) =>
                {
                    r.AppendLine("UNSAVED CHANGES").AppendLine(string.Join("\r\n", ch.Changes)).AppendLine();
                    z.Add(("unsaved/" + Path.GetFileName(ch.Files[^1]), ch.Unsaved));
                });
            if (ch.Backup != null && File.Exists(ch.Backup))
                yield return new Part($"The newest backup of {ch.Name} (saved {ch.BackupWhen:yyyy-MM-dd HH:mm})", (z, r) => z.Add(("backup/" + Path.GetFileName(ch.Backup), ReadShared(ch.Backup))));
        }
        if (error != null || File.Exists(BugReport.ErrorLog))
            yield return new Part(error != null ? "The error details, and the editor's error log" : "The editor's error log (the errors it has shown)", (z, r) =>
            {
                if (error != null) r.AppendLine("ERROR").AppendLine(error.ToString()).AppendLine();
                if (File.Exists(BugReport.ErrorLog)) z.Add(TextFile("errors.log", BugReport.ReadText(BugReport.ErrorLog)));
            });
        if (File.Exists(BugReport.SettingsFile))
            yield return new Part("The editor's settings (window sizes, zoom, choices you made)", (z, r) => z.Add(TextFile("settings.txt", BugReport.ReadText(BugReport.SettingsFile))));
        if (File.Exists(BugReport.SoulbrandtLog))
            yield return new Part("Soulbrandt's latest log (des.log)", (z, r) =>
            {
                var t = BugReport.ReadText(BugReport.SoulbrandtLog);
                if (t.Length > 1024 * 1024) t = t[..(64 * 1024)] + "\r\n\r\n[... the middle of the log is left out ...]\r\n\r\n" + t[^(768 * 1024)..];
                z.Add(TextFile("des.log", t));
            });
    }

    static byte[] ReadShared(string f)
    {
        using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream(); fs.CopyTo(ms); return ms.ToArray();
    }
    static (string, byte[]) TextFile(string name, string text) => (name, new UTF8Encoding(false).GetBytes(BugReport.Scrub(text)));

    void Send()
    {
        zipPath = null;
        string sum = BugReport.Scrub(title.Text.Trim()), what = BugReport.Scrub(details.Text.Trim());   // taken out before anything is cut, so no part of a name is left
        if (sum.Length == 0 && what.Length == 0) { Say(DarkMessageBoxIcon.Information, "Please describe the problem first: a short summary, what happened, or both."); return; }
        if (sum.Length == 0) sum = Shorten(what.Split('\n')[0].Trim(), 90);
        bool files = attach.Checked, direct = BugReport.Endpoint.Length > 0;

        // Consent: what will be shared and where it goes, before anything is gathered.
        string where = direct
            ? "The report goes privately to the editor's author. It is used only to fix bugs, and deleted if you ask."
            : "The report goes on a public GitHub issue, which you post yourself (a free GitHub account is needed).";
        string ask = files
            ? "Send this bug report?\n\nThese files go into it:\n" + FileList() + "\n\n" + Privacy + "\n\n" + where + " By clicking Yes, you agree to send these files."
            : "Send this bug report without files?\n\nOnly your summary, your description, the versions of the editor, Soulbrandt, Windows and .NET, and your display scaling are sent. Without the files, the bug may be hard to find.\n\n" + where;
        using (var d = new DarkMessageBox(ask, "Send report", DarkMessageBoxIcon.Information, DarkDialogButton.YesNo) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = 560 })
            if (d.ShowDialog(this) != DialogResult.Yes) return;

        var entries = new List<(string Name, byte[] Data)>();
        var report = new StringBuilder();
        string versions = Cut(BugReport.Scrub(BugReport.Versions(files ? ch : null, dpi)), 2000);   // no character details without files
        var steps = new List<BuildDialog.Step>();
        if (files)
        {
            steps.Add(new BuildDialog.Step("Gathering files", 3, report1 =>
            {
                report.AppendLine("SUMMARY").AppendLine(sum).AppendLine().AppendLine("WHAT HAPPENED").AppendLine(what.Length > 0 ? what : "(not filled in)").AppendLine();
                report.AppendLine("VERSIONS").AppendLine(versions);
                for (int i = 0; i < parts.Count; i++)
                {
                    try { parts[i].Add(entries, report); }
                    catch (Exception ex) { report.AppendLine("COULDN'T ADD: " + parts[i].Label).AppendLine(ex.Message).AppendLine(); }   // one unreadable file doesn't stop the report
                    report1(null, (i + 1.0) / parts.Count);
                }
                report.AppendLine("IN THIS REPORT").AppendLine("report.txt").AppendLine(string.Join("\r\n", entries.Select(e => e.Name)));
                entries.Insert(0, TextFile("report.txt", report.ToString()));
            }));
            steps.Add(new BuildDialog.Step("Packing the report", 2, _ =>
            {
                Directory.CreateDirectory(BugReport.ReportsDir);
                zipPath = Path.Combine(BugReport.ReportsDir, $"bug-report-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.zip");
                using var z = ZipFile.Open(zipPath, ZipArchiveMode.Create);
                foreach (var (name, data) in entries) { using var s = z.CreateEntry(name, CompressionLevel.Optimal).Open(); s.Write(data); }
            }));
        }
        if (direct)
            steps.Add(new BuildDialog.Step("Sending", 3, _ => Upload(sum, what, versions)));
        else
            steps.Add(new BuildDialog.Step("Opening GitHub", 1, _ => OpenGitHub(sum, what)));

        string footer = direct ? "Your report goes privately to the editor's author." : "Nothing leaves your computer until you post the issue on GitHub.";
        if (!BuildDialog.Run(this, steps, out var err, "Sending your bug report", footer))
        {
            if (direct && err is ReportSendException)
            {
                // Couldn't reach the report service: the GitHub route is offered instead (public, so asked again).
                using var d = new DarkMessageBox("The report couldn't be sent: " + err.Message + "\n\nPost it on GitHub instead? A new public issue opens with your description filled in" + (zipPath != null ? ", and File Explorer shows the report's zip for you to drag into it." : ".") + " A free GitHub account is needed.",
                    "Report a bug", DarkMessageBoxIcon.Warning, DarkDialogButton.YesNo) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = 560 };
                if (d.ShowDialog(this) != DialogResult.Yes) return;
                BugReport.LogError("Report a bug", "Sending failed, posted on GitHub instead: " + err.Message);
                OpenGitHub(sum, what);
                direct = false;
            }
            else
            {
                Say(DarkMessageBoxIcon.Error, "Couldn't make the report: " + err?.Message);   // the error box is logged
                return;
            }
        }
        if (direct)
            Say(DarkMessageBoxIcon.Information, "Sent. Thank you for the report!" + (sentId != null ? "\n\nReport id: " + sentId + "\nTo have this report deleted, open an issue on the editor's GitHub page with this id." : ""));
        else
            Say(DarkMessageBoxIcon.Information, zipPath != null
                ? "Almost done. GitHub has opened a new issue with your description filled in, and File Explorer shows the report:\n" + Path.GetFileName(zipPath) + "\n\nDrag that zip into the issue's text box, check the text, then click Create. Thank you!"
                : "Almost done. GitHub has opened a new issue with your description filled in: check it, then click Create. Thank you!");
        DialogResult = DialogResult.OK;
    }

    static string Cut(string s, int max) => s.Length <= max ? s : s[..(char.IsHighSurrogate(s[max - 1]) ? max - 1 : max)];

    void OpenGitHub(string sum, string what)
    {
        if (zipPath != null) try { Process.Start("explorer.exe", "/select,\"" + zipPath + "\""); } catch (Exception) { }
        Updater.OpenPage(IssueUrl(sum, what));
    }

    sealed class ReportSendException : Exception { public ReportSendException(string m) : base(m) { } }

    // Adds a form field with its name (and file name) in quotes. .NET leaves them unquoted (name=summary), which Cloudflare's form
    // reader refuses ("The form could not be read").
    static void Field(System.Net.Http.MultipartFormDataContent form, System.Net.Http.HttpContent content, string name, string fileName = null)
    {
        content.Headers.ContentDisposition = new System.Net.Http.Headers.ContentDispositionHeaderValue("form-data") { Name = '"' + name + '"', FileName = fileName == null ? null : '"' + fileName + '"' };
        form.Add(content);
    }
    const long MaxUpload = 2 * 1024 * 1024;   // the report service's limit (report-worker/src/index.js MAX_ZIP_BYTES)
    static readonly System.Net.Http.HttpClient http = new() { Timeout = TimeSpan.FromSeconds(90) };

    // Sends the report to the report service (BugReport.Endpoint), which files it privately for the author. Runs off the window's thread.
    void Upload(string sum, string what, string versions)
    {
        sentId = null;
        using var form = new System.Net.Http.MultipartFormDataContent();
        Field(form, new System.Net.Http.StringContent(Shorten(sum, 120)), "summary");
        Field(form, new System.Net.Http.StringContent(Cut(what, 20000)), "details");
        Field(form, new System.Net.Http.StringContent(versions), "versions");
        if (zipPath != null)
        {
            if (new FileInfo(zipPath).Length > MaxUpload) throw new ReportSendException("the report is bigger than the 2 MB the report service takes.");
            var zip = new System.Net.Http.ByteArrayContent(File.ReadAllBytes(zipPath));
            zip.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/zip");
            Field(form, zip, "report", Path.GetFileName(zipPath));
        }
        using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Post, BugReport.Endpoint.TrimEnd('/') + "/report") { Content = form };
        req.Headers.UserAgent.ParseAdd("SoulbrandtSaveEditor/" + Updater.Current.ToString(3));
        System.Net.Http.HttpResponseMessage res;
        try { res = http.Send(req); }
        catch (Exception ex) { throw new ReportSendException(ex is TaskCanceledException ? "the report service didn't answer in time." : "couldn't reach the report service (" + ex.Message + ")."); }
        using (res)
        {
            string body = "";
            try { body = new StreamReader(res.Content.ReadAsStream()).ReadToEnd(); } catch (Exception) { }
            string msg = null; bool ok = false;
            try
            {
                using var j = System.Text.Json.JsonDocument.Parse(body);
                ok = j.RootElement.TryGetProperty("ok", out var o) && o.ValueKind == System.Text.Json.JsonValueKind.True;
                if (j.RootElement.TryGetProperty("error", out var e) && e.ValueKind == System.Text.Json.JsonValueKind.String) msg = e.GetString();
                if (ok && j.RootElement.TryGetProperty("id", out var id) && id.ValueKind == System.Text.Json.JsonValueKind.String) sentId = id.GetString();
            }
            catch (Exception) { }
            if (!res.IsSuccessStatusCode || !ok)
                throw new ReportSendException((int)res.StatusCode == 429 ? "too many reports were sent just now; try again in a minute." : (msg ?? "the report service answered " + (int)res.StatusCode + "."));
        }
    }

    void Say(DarkMessageBoxIcon icon, string text)
    {
        using var d = new DarkMessageBox(text, "Report a bug", icon, DarkDialogButton.Ok) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = 560 };
        d.ShowDialog(this);
    }

    // The new-issue page with the title and text filled in. Kept under about 2000 characters (what Windows reliably hands a browser);
    // a longer description is cut there, and the whole of it is in report.txt in the zip.
    string IssueUrl(string sum, string what)
    {
        string versions = $"Editor {Updater.CurrentText} · Soulbrandt {BugReport.SoulbrandtVersion() ?? "?"} · {RuntimeInformation.OSDescription}";
        string attachLine = zipPath != null ? $"\n\n**Report:** drag `{Path.GetFileName(zipPath)}` into this box (File Explorer has it selected)." : "";
        string Body(string text) => BugReport.Scrub(
            (text.Length > 0 ? text + "\n\n" : "") + $"---\n**Versions:** {versions}{attachLine}\n\n*Made with Help > Report a bug in the editor.*");
        string Url(string text) => $"{Updater.RepoUrl}/issues/new?title={Uri.EscapeDataString(BugReport.Scrub(sum))}&body={Uri.EscapeDataString(Body(text))}";
        string cut = what;
        sum = Shorten(sum, 120);
        while (Url(cut).Length > 2000 && cut.Length > 0)
        {
            cut = cut[..Math.Max(0, cut.Length - Math.Max(20, (Url(cut).Length - 2000) / 3))];
            if (cut.Length > 0 && char.IsHighSurrogate(cut[^1])) cut = cut[..^1];   // never half a character
        }
        if (cut.Length < what.Length)
            cut = cut.TrimEnd() + "..." + (zipPath != null ? "\n\n*(The rest of the description is in report.txt in the zip.)*" : "");
        while (Url(cut).Length > 2000 && cut.Length > 0) cut = cut[..Math.Max(0, cut.Length - 20)];
        return Url(cut);
    }
}
