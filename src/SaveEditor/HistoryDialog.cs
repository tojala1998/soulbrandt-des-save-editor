using System.Drawing;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

// One backup of a character file, as the editor made it when saving.
public record BackupVersion(string File, DateTime When, DesSave Save);

// "Version history": the dated backups of this character, newest first. Pick one to see what reverting would change.
public sealed class HistoryDialog : DarkForm
{
    readonly List<BackupVersion> versions;
    readonly Func<BackupVersion, List<string>> whatChanges;
    readonly DarkListView list = new();
    readonly DarkLabel lblDetail = new() { AutoSize = false };
    readonly DarkButton btnRevert = new() { Text = "Revert to this version", Enabled = false };
    readonly DarkButton btnClose = new() { Text = "Close" };
    public BackupVersion Chosen { get; private set; }

    public HistoryDialog(string character, List<BackupVersion> versions, Func<BackupVersion, List<string>> whatChanges)
    {
        this.versions = versions; this.whatChanges = whatChanges;
        Text = "Version history  -  " + character;
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ClientSize = new Size(760, 520);

        Controls.Add(new DarkLabel { Text = "Saved versions of " + character + " (every save keeps a dated copy of the file it replaced):", AutoSize = true, Location = new Point(14, 12) });
        list.Location = new Point(14, 40); list.Size = new Size(732, 250); list.ItemHeight = 28; list.Font = new Font("Segoe UI", 10f);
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

    BackupVersion Selected() => list.SelectedIndices.Count > 0 && list.SelectedIndices[0] < versions.Count ? versions[list.SelectedIndices[0]] : null;

    void OnPick()
    {
        var v = Selected(); btnRevert.Enabled = v != null;
        if (v == null) return;
        var ch = whatChanges(v);
        lblDetail.Text = ch.Count == 0
            ? "This version is identical to the file as it is now."
            : "Reverting to this version would change:\n" + string.Join("\n", ch.Take(9)) + (ch.Count > 9 ? $"\n...and {ch.Count - 9} more" : "");
    }
}
