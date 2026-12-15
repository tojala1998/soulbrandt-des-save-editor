using System.Drawing;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

// Asked when Add is clicked with a weapon that has more than one upgrade path or level: which path, which level and how many copies.
// The same path dropdown and level buttons as under the hand slots. Laid out at 96 dpi times the zoom of the window it opens from.
public sealed class WeaponAddDialog : DarkForm, IZoomHost
{
    readonly Item item;
    readonly LevelStrip strip = new();
    readonly DarkNumericUpDown count = new() { Minimum = 1, Maximum = 99, Value = 1, TextAlign = HorizontalAlignment.Right };
    readonly double z;
    double IZoomHost.ZoomFactor => z;

    public uint Id => item.Id;
    public uint Count => (uint)count.Value;

    // Whether a weapon asks first: it has more than one upgrade path, or more than one level on its path.
    public static bool Upgradeable(Names names, uint id)
    {
        if (!names.Table("weapons").ContainsKey(id)) return false;
        uint fam = id / 100; int cp = Names.PathOf(fam, (int)(id % 100));
        return names.PathsOf(fam).Count > 1 || Enumerable.Range(0, 11).Count(l => LevelStrip.Fits(names, fam, cp, l)) > 1;
    }

    // maxCount: how many copies there is room for (the item burden, or the stockpile's free entries).
    public WeaponAddDialog(Names names, uint id, double zoom, int maxCount)
    {
        z = zoom > 0 ? zoom : 1;
        int P(int v) => (int)Math.Round(v * z);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent; AppIcon.Apply(this);
        Font = new Font("Segoe UI", (float)(10 * z * 96.0 / DeviceDpi));
        item = DesSave.NewItem(0, id, 1); item.IsNew = true;
        Text = "Add " + names.Name(0, id);

        var lbl = new DarkLabel { Text = "Pick its upgrade path and level, and how many to add.", AutoSize = false, Location = new Point(P(14), P(12)), Size = new Size(P(312), P(22)) };
        Controls.Add(lbl);
        strip.Location = new Point(P(14), P(42)); strip.Width = P(312);
        Controls.Add(strip);
        strip.Bind(item, names);
        strip.Changed += () => Text = "Add " + names.Name(0, item.Id);

        int y = strip.Bottom + P(14);
        var lblCount = new DarkLabel { Text = "How many", AutoSize = true, Location = new Point(P(14), y + P(4)) };
        Controls.Add(lblCount);
        count.Maximum = Math.Max(1, Math.Min(99, maxCount));
        count.Enabled = count.Maximum > 1;
        count.SetBounds(P(96), y, P(70), count.Height);
        Controls.Add(count);

        var ok = new DarkButton { Text = "Add", Size = new Size(P(96), P(30)), DialogResult = DialogResult.OK };
        var cancel = new DarkButton { Text = "Cancel", Size = new Size(P(96), P(30)), DialogResult = DialogResult.Cancel };
        y = Math.Max(count.Bottom, lblCount.Bottom) + P(18);
        cancel.Location = new Point(P(326) - cancel.Width, y);
        ok.Location = new Point(cancel.Left - P(8) - ok.Width, y);
        Controls.Add(ok); Controls.Add(cancel);
        AcceptButton = ok; CancelButton = cancel;
        ClientSize = new Size(P(340), ok.Bottom + P(14));
        Shown += (s, e) => ok.Focus();
    }
}
