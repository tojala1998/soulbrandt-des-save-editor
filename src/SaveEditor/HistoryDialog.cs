using System.Drawing;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

// One backup of a character file, as the editor made it when saving.
public record BackupVersion(string File, DateTime When, DesSave Save);

// "Version history": the dated backups of this character, newest first. Pick one to see what reverting would change.
// Laid out at 96 dpi and scaled by Windows to the display (AutoScaleMode.Dpi), not by the main window's zoom: so it tells its controls (scroll bars)
// that its zoom is the display scaling, and its list rows grow with that too.
public sealed class HistoryDialog : DarkForm, IZoomHost
{
    double IZoomHost.ZoomFactor => DeviceDpi / 96.0;
    const int RowHeight = 28;   // at 96 dpi
    readonly List<BackupVersion> versions;
    readonly Func<BackupVersion, List<string>> whatChanges;
    readonly DarkListView list = new();
    readonly DarkLabel lblDetail = new() { AutoSize = false };
    readonly DarkButton btnRevert = new() { Text = "Revert to this version", Enabled = false };
    readonly DarkButton btnClose = new() { Text = "Close" };
    public BackupVersion Chosen { get; private set; }

    public HistoryDialog(string character, List<BackupVersion> versions, Func<BackupVersion, List<string>> whatChanges)
    {
        this.versions = versions; this.whatChanges = whatChanges; AppIcon.Apply(this);
        Text = "Version history  -  " + character;
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ClientSize = new Size(760, 520);

        Controls.Add(new DarkLabel { Text = "Saved versions of " + character + " (every save keeps a dated copy of the file it replaced):", AutoSize = true, Location = new Point(14, 12) });
        list.Location = new Point(14, 40); list.Size = new Size(732, 250); list.ItemHeight = RowHeight; list.Font = new Font("Segoe UI", 10f);
        foreach (var v in versions)
            list.Items.Add(new DarkListItem($"{v.When:yyyy-MM-dd   HH:mm:ss}      Level {v.Save.Level}      {v.Save.Name} ({v.Save.ClassName})      {v.Save.Souls:N0} souls"));
        Controls.Add(list);
        lblDetail.Location = new Point(14, 300); lblDetail.Size = new Size(732, 170);
        lblDetail.Text = versions.Count == 0 ? "No saved versions yet." : "Pick a version to see what reverting would change.";
        Controls.Add(lblDetail);
        btnRevert.SetBounds(14, 478, 200, 30); btnClose.SetBounds(646, 478, 100, 30);
        Controls.Add(btnRevert); Controls.Add(btnClose);
        list.SelectedIndicesChanged += (s, e) => OnPick();
        btnRevert.Click += (s, e) => { Chosen = Selected(); if (Chosen != null) DialogResult = DialogResult.OK; };
        btnClose.Click += (s, e) => DialogResult = DialogResult.Cancel;
        CancelButton = btnClose;
    }

    // Row height at this display's scaling (once it is on a screen, and again if it is moved to one with other scaling).
    void ScaleRows() { int h = Math.Max(RowHeight, (int)Math.Round(RowHeight * DeviceDpi / 96.0)); if (list.ItemHeight != h) list.ItemHeight = h; }
    protected override void OnLoad(EventArgs e) { base.OnLoad(e); ScaleRows(); }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); ScaleRows(); }

    BackupVersion Selected() => list.SelectedIndices.Count > 0 && list.SelectedIndices[0] < versions.Count ? versions[list.SelectedIndices[0]] : null;

    void OnPick()
    {
        var v = Selected(); btnRevert.Enabled = v != null;
        if (v == null) return;
        List<string> ch;
        try { ch = whatChanges(v); }   // reads the backup file again: it may be locked, deleted or damaged since the list was made
        catch (Exception)
        {
            lblDetail.Text = "Can't read this version: its file is missing, in use by another program, or damaged.";
            btnRevert.Enabled = false;   // (pick it again to retry)
            return;
        }
        if (ch == null) { lblDetail.Text = "Can't read this version."; return; }
        lblDetail.Text = ch.Count == 0
            ? "This version is identical to the file as it is now."
            : "Reverting to this version would change:\n" + string.Join("\n", ch.Take(9)) + (ch.Count > 9 ? $"\n...and {ch.Count - 9} more" : "");
    }
}
