using System.Drawing;
using DarkUI.Config;
using DarkUI.Controls;

namespace SaveEditor;

public record Entry(string Text, object Tag);

// The app's icon (all sizes), for every window's title bar and taskbar button.
public static class AppIcon
{
    static Icon icon;
    public static Icon Value
    {
        get
        {
            if (icon != null) return icon;
            try { using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico"); if (s != null) icon = new Icon(s); } catch (Exception) { }
            return icon;
        }
    }
    public static void Apply(Form f) { if (Value != null) f.Icon = Value; }
}

// Every pick-list puts what the character already has first: "(none)" stays on top, then the owned entries (each with a note such as
// "(owned)" or "(learned)"), a line, then the rest of the list.
// The Filter button beside an "add an item" search: a tick menu of the kinds to list (all to start; the last one can't be unticked), in the
// Store all / Give all style. Remembered per window under "<key>.<kind>". Changed fires when the ticks change.
public sealed class KindFilter : DarkButton
{
    static readonly (uint Cat, string Key, string Text, string Short)[] Kinds =
    {
        (0x00000000, "weapons", "Weapons, shields, arrows and bolts", "Weapons"), (0x10000000, "armor", "Armor", "Armor"),
        (0x20000000, "rings", "Rings", "Rings"), (0x40000000, "items", "Items", "Items"),
    };
    readonly string key;
    readonly ContextMenuStrip menu = new() { Renderer = new DarkMenuRenderer(), BackColor = Colors.LightBackground };
    readonly ToolStripMenuItem[] ticks = new ToolStripMenuItem[Kinds.Length];
    public event Action Changed;

    public KindFilter(string settingsKey)
    {
        key = settingsKey;
        menu.Items.Add(new ToolStripLabel("Show these kinds:") { ForeColor = Colors.DisabledText });
        for (int i = 0; i < Kinds.Length; i++)
        {
            var k = Kinds[i];
            var it = ticks[i] = new ToolStripMenuItem(k.Text) { CheckOnClick = true, ForeColor = Colors.LightText,
                Checked = EditorSettings.Get(key + "." + k.Key) is not string v || v == "1" };
            it.CheckedChanged += (s, e) =>
            {
                if (!ticks.Any(t => t.Checked)) { it.Checked = true; return; }   // something always shows
                EditorSettings.Set(key + "." + k.Key, it.Checked ? "1" : "0");
                UpdateText(); Changed?.Invoke();
            };
            menu.Items.Add(it);
        }
        menu.Items.Add(new ToolStripSeparator());
        var all = new ToolStripMenuItem("Show everything") { ForeColor = Colors.LightText };
        all.Click += (s, e) => { foreach (var t in ticks) t.Checked = true; };
        menu.Items.Add(all);
        // Ticking leaves the menu open, like Store all's
        menu.Closing += (s, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && menu.GetItemAt(menu.PointToClient(Cursor.Position)) is ToolStripMenuItem m && m.CheckOnClick) e.Cancel = true; };
        DarkMenus.Attach(this, menu, () => { menu.Font = FindForm()?.Font ?? Font; return new Point(0, Height); });   // a second click closes it
        UpdateText();
    }

    // The kinds ticked, in list order.
    public uint[] Cats => Kinds.Where((k, i) => ticks[i].Checked).Select(k => k.Cat).ToArray();

    void UpdateText()
    {
        var on = Kinds.Where((k, i) => ticks[i].Checked).ToList();
        Text = (on.Count == Kinds.Length ? "Filter: All" : on.Count == 1 ? "Filter: " + on[0].Short : $"Filter: {on.Count} kinds") + "  ▾";
    }
}

// The item burden message with a way out: Yes is relabelled "Store all, then <verb>", and an "Options" button beside it opens the Store all
// options (the same ticks as Store all's menu in Thomas's window) without closing the message.
public sealed class StoreAllPrompt : DarkUI.Forms.DarkMessageBox
{
    public StoreAllPrompt(string message, string caption, string yesText) : base(message, caption, DarkUI.Forms.DarkMessageBoxIcon.Warning, DarkUI.Forms.DarkDialogButton.YesNoCancel)
    {
        Relabel(DialogResult.Yes, yesText, 170);
        Relabel(DialogResult.No, "Options  ▾", 100);
        btnNo.DialogResult = DialogResult.None;   // opens the options, doesn't answer
        var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), BackColor = Colors.LightBackground };
        StockpileDialog.AddStoreAllOptions(menu);
        DarkMenus.Attach(btnNo, menu, () => { menu.Font = Font; return new Point(0, btnNo.Height); });
        AppIcon.Apply(this);
    }
}

// Messages that can stop showing. Show: a message that repeats, with a "Don't show this again" box; ticked and answered with the usual
// answer (Yes / OK), it isn't shown again and that answer is used from then on. Once: shown until it's answered with the usual answer,
// then never again (no box). Edit > Show all messages again brings them all back.
public sealed class AskOnce : DarkUI.Forms.DarkMessageBox
{
    // Every message that can be hidden, by settings key (also the one-time "Include equipped items" warning, so the reset shows it again).
    public static readonly string[] Keys = { "ask.unequip.remove", "ask.unequip.store", "once.giveall", "once.storeall", "autostore.equipped.warned" };
    readonly DarkCheckBox dont;

    AskOnce(string message, string caption, DarkUI.Forms.DarkMessageBoxIcon icon, DarkUI.Forms.DarkDialogButton buttons, bool box) : base(message, caption, icon, buttons)
    {
        if (box) { dont = new DarkCheckBox { Text = "Don't show this again", AutoSize = true }; pnlFooter.Controls.Add(dont); }
        AppIcon.Apply(this);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (dont == null) return;
        // the box sits at the left of the footer, the buttons stay on the right; wide enough for both
        int pad = LogicalToDeviceUnits(12);
        int buttons = pnlFooter.Controls.OfType<FlowLayoutPanel>().FirstOrDefault()?.Width ?? 0;
        if (ClientSize.Width < pad + dont.PreferredSize.Width + pad + buttons) ClientSize = new Size(pad + dont.PreferredSize.Width + pad + buttons, ClientSize.Height);
        dont.Location = new Point(pad, (pnlFooter.Height - dont.PreferredSize.Height) / 2);
    }

    public static bool Hidden(string key) => EditorSettings.Get(key) == "1";

    // Shows the message unless it was hidden; then it answers `usual` straight away. Only the usual answer is remembered.
    public static DialogResult Show(IWin32Window owner, string key, string message, string caption, DarkUI.Forms.DarkMessageBoxIcon icon,
        DarkUI.Forms.DarkDialogButton buttons, DialogResult usual, int maxWidth = 480)
    {
        if (Hidden(key)) return usual;
        using var d = new AskOnce(message, caption, icon, buttons, true) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = maxWidth };
        var r = d.ShowDialog(owner);
        if (r == usual && d.dont.Checked) EditorSettings.Set(key, "1");
        return r;
    }

    // A one-time message: after it's been answered with the usual answer it never shows again (that answer is used instead).
    public static DialogResult Once(IWin32Window owner, string key, string message, string caption, DarkUI.Forms.DarkMessageBoxIcon icon,
        DarkUI.Forms.DarkDialogButton buttons, DialogResult usual, int maxWidth = 480)
    {
        if (Hidden(key)) return usual;
        using var d = new AskOnce(message + "\n\nYou'll only see this once.", caption, icon, buttons, false) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = maxWidth };
        var r = d.ShowDialog(owner);
        if (r == usual) EditorSettings.Set(key, "1");
        return r;
    }

    public static int HiddenCount => Keys.Count(Hidden);
    public static void ShowAllAgain() => EditorSettings.SetMany(Keys.Select(k => (k, "0")).ToArray());
}

public static class OwnedFirst
{
    public static readonly object Line = new();
    public static readonly Entry LineEntry = new("────────────────", Line);

    // note: the label for an owned entry, or null when it isn't owned. rank: lower comes first among the owned (then by name).
    // after: more entries to show below the owned ones and above the line (the slot lists' "(in storage)" entries).
    public static List<Entry> Build(IEnumerable<Entry> all, Func<Entry, string> note, Func<Entry, int> rank = null, IEnumerable<Entry> after = null)
    {
        var extra = after?.ToList() ?? new List<Entry>();
        var list = all.ToList();
        var top = list.Where(e => e.Tag == null).ToList();
        var owned = list.Where(e => e.Tag != null).Select(e => (E: e, N: note(e))).Where(x => x.N != null)
            .OrderBy(x => rank?.Invoke(x.E) ?? 0).ThenBy(x => x.E.Text, StringComparer.OrdinalIgnoreCase).ToList();
        if (owned.Count == 0 && extra.Count == 0) return list;
        var mine = owned.Select(x => x.E).ToHashSet();
        return top.Concat(owned.Select(x => new Entry(x.E.Text + "   " + x.N, x.E.Tag))).Concat(extra).Append(LineEntry)
            .Concat(list.Where(e => e.Tag != null && !mine.Contains(e))).ToList();
    }
}

// A text box that opens a filtered pick-list while you type (substring search). Pick with the mouse, Up/Down + Enter.
public class SearchBox : Control
{
    readonly DarkTextBox tb = new();
    readonly Popup popup;
    List<Entry> all = new();
    List<Entry> shown = new();
    bool suppress;
    Form hooked;
    string display = "";
    public event Action<Entry> Picked;

    class Popup : Form
    {
        public readonly DarkListView List = new() { Dock = DockStyle.Fill, ItemHeight = 22, HorizontalScroll = false };
        public Popup()
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            BackColor = Colors.DarkBorder; Padding = new Padding(1);   // owned by the editor window: above it, but not above other programs
            Controls.Add(List);
        }
        protected override bool ShowWithoutActivation => true;
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE -> MA_NOACTIVATE: clicking the list must not steal keyboard focus
            base.WndProc(ref m);
        }
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } }
    }

    public SearchBox()
    {
        Height = 26;
        tb.Dock = DockStyle.Fill; Controls.Add(tb);
        popup = new Popup();
        popup.List.SelectedIndicesChanged += (s, e) =>
        {
            if (suppress || popup.List.SelectedIndices.Count == 0) return;
            Pick(shown[popup.List.SelectedIndices[0]]);
        };
        bool justEntered = false;
        tb.Enter += (s, e) => { justEntered = true; BeginInvoke(() => { tb.SelectAll(); Refill(""); }); };
        tb.Leave += (s, e) => { Close(); tb.Text = display; };
        tb.TextChanged += (s, e) => { if (suppress || !tb.Focused) return; Refill(tb.Text); };
        tb.MouseUp += (s, e) => { if (justEntered) { tb.SelectAll(); justEntered = false; } if (!popup.Visible) Refill(""); };
        tb.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Escape) { Close(); SetDisplay(display); e.Handled = true; }   // (with the list open, ProcessCmdKey below takes Esc first)
            else if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
            {
                if (!popup.Visible) { Refill(""); }
                int n = shown.Count; if (n == 0) return;
                int cur = popup.List.SelectedIndices.Count > 0 ? popup.List.SelectedIndices[0] : -1;
                cur = Math.Clamp(cur + (e.KeyCode == Keys.Down ? 1 : -1), 0, n - 1);
                suppress = true; popup.List.SelectItem(cur); popup.List.EnsureVisible(); suppress = false;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                if (shown.Count > 0)
                {
                    int cur = popup.List.SelectedIndices.Count > 0 ? popup.List.SelectedIndices[0] : 0;
                    Pick(shown[cur]);
                }
                e.Handled = e.SuppressKeyPress = true;
            }
        };
    }

    // Esc while the list is open closes only the list (and puts the text back). Without this the form's CancelButton would take the key first and
    // close the whole window. With the list closed, Esc goes on as usual.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && popup.Visible) { Close(); SetDisplay(display); tb.SelectAll(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public void SetEntries(IEnumerable<Entry> entries) { all = entries.ToList(); }
    public void SetDisplay(string text) { display = text ?? ""; suppress = true; tb.Text = display; suppress = false; }
    public new bool Enabled { get => tb.Enabled; set => tb.Enabled = value; }

    void Pick(Entry e)
    {
        if (e.Tag == OwnedFirst.Line) { Close(); SetDisplay(display); return; }   // the line between the owned entries and the rest
        Close(); SetDisplay(e.Text);
        Picked?.Invoke(e);
        tb.SelectAll();
    }

    void Refill(string q)
    {
        q = q.Trim();
        shown = (q.Length == 0 || q == display ? all : all.Where(x => x.Text.Contains(q, StringComparison.OrdinalIgnoreCase))).Take(2000).ToList();
        // The list belongs to this box's window before it is filled or sized, so it measures itself (and its scroll bar) at that window's zoom
        // from the first time it opens, not the main window's.
        var form = FindForm();
        if (form != null && popup.Owner != form) popup.Owner = form;
        suppress = true;
        popup.List.Items.Clear();
        // Row height follows the window's zoom; set before the rows go in so each is measured once, in the right font.
        int rowH = Consts.PxOf(this, 22); popup.List.ItemHeight = rowH; popup.List.Font = Font;
        popup.List.WheelContentPixels = rowH * 7 / 2;   // a notch of the wheel moves 3.5 rows, however long the list is
        foreach (var x in shown) popup.List.Items.Add(new DarkUI.Controls.DarkListItem(x.Text));
        suppress = false;
        if (shown.Count == 0) { Close(); return; }
        // The list opens below the box, or above it when there isn't room on screen.
        var wa = Screen.FromControl(this).WorkingArea;
        var below = tb.PointToScreen(new Point(0, tb.Height)); var above = tb.PointToScreen(Point.Empty);
        int want = Math.Min(shown.Count, 12) * rowH + 4;
        int roomBelow = wa.Bottom - below.Y - 4, roomAbove = above.Y - wa.Top - 4;
        bool flip = want > roomBelow && roomAbove > roomBelow;
        int h = Math.Max(rowH + 4, Math.Min(want, flip ? roomAbove : roomBelow));
        h = Math.Max(rowH + 4, (h - 4) / rowH * rowH + 4);   // whole rows only, so the last one is never cut in half
        int w = Math.Max(Width, Consts.PxOf(this, 260));
        popup.Size = new Size(w, h);
        popup.Location = new Point(Math.Min(below.X, wa.Right - w), flip ? above.Y - h : below.Y);
        if (!popup.Visible && form != null)
        {
            if (form != hooked)
            {   // the list belongs to the editor window: it goes away when you switch to another program or move the window
                hooked = form; form.Deactivate += (s, e) => Close(); form.LocationChanged += (s, e) => Close(); form.SizeChanged += (s, e) => Close();
            }
            popup.Show(form); if (!tb.Focused) tb.Focus();
            if (filter == null) { filter = new OutsideClick(this); Application.AddMessageFilter(filter); }
        }
    }

    // While the list is open, a click anywhere else in the program (empty space, a panel, the title bar) closes it; the click still goes through.
    sealed class OutsideClick : IMessageFilter
    {
        readonly SearchBox owner; public OutsideClick(SearchBox o) { owner = o; }
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg is 0x201 or 0x204 or 0x207 or 0xA1 or 0xA4 or 0xA7)   // left/right/middle button down, and the same on a title bar or border
            {
                var p = Cursor.Position;
                if (!owner.popup.Bounds.Contains(p) && !owner.RectangleToScreen(owner.ClientRectangle).Contains(p)) owner.BeginInvoke(new Action(() => { owner.Close(); owner.SetDisplay(owner.display); }));
            }
            return false;
        }
    }
    OutsideClick filter;

    void Close()
    {
        if (filter != null) { Application.RemoveMessageFilter(filter); filter = null; }
        if (popup.Visible) popup.Hide();
    }
    protected override void Dispose(bool disposing) { if (disposing) { Close(); popup.Dispose(); } base.Dispose(disposing); }
}

// Small owner-drawn "+N" button for the upgrade strip: greyed out when that level doesn't exist for the item.
public class LevelBtn : Control
{
    public bool On, Available = true;
    public LevelBtn() { SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true); Cursor = Cursors.Hand; }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var back = !Available ? Colors.DarkBackground : On ? Colors.BlueSelection : Colors.LightBackground;
        using (var b = new SolidBrush(back)) g.FillRectangle(b, ClientRectangle);
        using (var p = new Pen(On && Available ? Color.FromArgb(200, 90, 70) : Colors.LightBorder)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
        var fc = !Available ? Color.FromArgb(75, 75, 75) : Colors.LightText;
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, fc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
    protected override void OnClick(EventArgs e) { if (Available) base.OnClick(e); }
}

// Infusion/type dropdown + level buttons (two rows, only the levels the weapon has) for one weapon record.
public class LevelStrip : Panel
{
    readonly DarkComboBox pathBox = new();
    readonly LevelBtn[] btns = new LevelBtn[11];
    List<int> paths = new();
    Item item; Names names; bool binding;
    public event Action Changed;

    public LevelStrip()
    {
        Height = 90; Width = 200;
        Controls.Add(pathBox);
        pathBox.SelectedIndexChanged += (s, e) =>
        {
            if (!binding && pathBox.SelectedIndex >= 0 && pathBox.SelectedIndex < paths.Count) SetPath(paths[pathBox.SelectedIndex]);
        };
        for (int i = 0; i < 11; i++)
        {
            int lv = i;
            btns[i] = new LevelBtn { Text = "+" + i, Size = new Size(33, 24), Available = false, Visible = false, Font = new Font("Segoe UI", 8.5f) };
            btns[i].Click += (s, e) => SetLevel(lv);
            Controls.Add(btns[i]);
        }
        Resize += (s, e) => LayoutAll();
    }

    // The level buttons are a little smaller than the strip's own text.
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (btns[0] == null) return;
        var f = new Font(Font.FontFamily, Font.SizeInPoints * 8.5f / 9.5f);
        foreach (var b in btns) b.Font = f;
    }

    bool Ok(uint fam, int path, int level) => Fits(names, fam, path, level);
    // Whether this weapon family has this path at this level.
    public static bool Fits(Names names, uint fam, int path, int level)
    {
        if (path > 0 && level < 1) return false;
        uint id = Names.IdFor(fam, path, level);
        int off = (int)(id % 100);
        return Names.PathOf(fam, off) == path && Names.LevelOf(fam, off) == level && names.Has(0, id);
    }
    // The level a weapon lands on when it moves to path p: its own level when that path has it, else the highest level that path has below it
    // (a +10 moved to a path that ends at +5 becomes +5), else the lowest the path has (a +0 moved to a path that starts at +1). Null if none.
    public static int? LevelOnPath(Names names, uint fam, int p, int cur)
    {
        for (int lv = Math.Min(cur, 10); lv >= 0; lv--) if (Fits(names, fam, p, lv)) return lv;
        for (int lv = cur + 1; lv <= 10; lv++) if (Fits(names, fam, p, lv)) return lv;
        return null;
    }
    // Change a weapon's level, or its path (see LevelOnPath for the level it gets). False when nothing changed.
    public static bool ApplyLevel(Item item, Names names, int lv)
    {
        uint fam = item.Id / 100; int cp = Names.PathOf(fam, (int)(item.Id % 100));
        if (!Fits(names, fam, cp, lv)) return false;
        uint id = Names.IdFor(fam, cp, lv); if (id == item.Id) return false;
        item.Id = id; Refill(item); return true;
    }
    public static bool ApplyPath(Item item, Names names, int p)
    {
        uint fam = item.Id / 100; int curLv = Names.LevelOf(fam, (int)(item.Id % 100));
        if (LevelOnPath(names, fam, p, curLv) is not int lv) return false;
        uint id = Names.IdFor(fam, p, lv); if (id == item.Id) return false;
        item.Id = id; Refill(item); return true;
    }
    static void Refill(Item item)
    {
        if (item.IsNew && DesSave.MaxDurability(item.Cat, item.Id) is uint mx && mx > 0) { item.Dur[0] = mx; item.Dur[1] = 0; }
    }

    void LayoutAll()
    {
        pathBox.SetBounds(0, 0, Width, pathBox.Height);
        int top = pathBox.Bottom + Consts.PxOf(this, 4), perRow = 6, gap = Math.Max(1, Consts.PxOf(this, 2)), bw = Math.Max(Consts.PxOf(this, 20), (Width - gap * (perRow - 1)) / perRow), rowH = Consts.PxOf(this, 26);
        for (int i = 0; i < 11; i++) btns[i].SetBounds((i % perRow) * (bw + gap), top + (i / perRow) * rowH, bw, rowH - Consts.PxOf(this, 2));
        Height = top + rowH * 2;
    }

    public void Bind(Item it, Names n)
    {
        item = it; names = n; binding = true;
        pathBox.Items.Clear(); paths = new();
        bool ok = it != null && it.Cat == 0 && names.Table("weapons").ContainsKey(it.Id);
        if (ok)
        {
            uint fam = it.Id / 100;
            paths = names.PathsOf(fam);
            int off = (int)(it.Id % 100), cp = Names.PathOf(fam, off), lv = Names.LevelOf(fam, off);
            foreach (var p in paths) pathBox.Items.Add(names.PathLabel(fam, p));
            pathBox.SelectedIndex = Math.Max(0, paths.IndexOf(cp));
            pathBox.Enabled = paths.Count > 1;
            for (int i = 0; i < 11; i++) { btns[i].Available = Ok(fam, cp, i); btns[i].Visible = btns[i].Available; btns[i].On = i == lv; btns[i].Invalidate(); }
        }
        else
        {
            pathBox.Enabled = false;
            for (int i = 0; i < 11; i++) { btns[i].Available = false; btns[i].Visible = false; btns[i].On = false; }
        }
        binding = false;
        LayoutAll();
        pathBox.Invalidate();
    }

    // An item the editor made is unworn: after an upgrade its durability is the new maximum (an upgrade raises it).
    void RefillIfNew()
    {
        if (item.IsNew && DesSave.MaxDurability(item.Cat, item.Id) is uint mx && mx > 0) { item.Dur[0] = mx; item.Dur[1] = 0; }
    }

    void SetLevel(int lv)
    {
        if (item == null) return;
        uint fam = item.Id / 100; int cp = Names.PathOf(fam, (int)(item.Id % 100));
        if (!Ok(fam, cp, lv)) return;
        uint id = Names.IdFor(fam, cp, lv);
        item.Id = id; RefillIfNew(); Bind(item, names); Changed?.Invoke();
    }

    void SetPath(int p)
    {
        if (item == null) return;
        uint fam = item.Id / 100; int curLv = Names.LevelOf(fam, (int)(item.Id % 100));
        if (LevelOnPath(names, fam, p, curLv) is not int lv) return;
        item.Id = Names.IdFor(fam, p, lv); RefillIfNew(); Bind(item, names); Changed?.Invoke();
    }
}

// The Learned list: each row ends in a small x that takes the spell out of the learned list.
public class SpellListView : DarkListView
{
    public event Action<int> RemoveClicked;
    int hot = -1;
    public bool LastDownWasX { get; private set; }

    bool InX(int x, int y, out int row)
    {
        row = (y + Viewport.Top) / ItemHeight;
        return row >= 0 && row < Items.Count && x + Viewport.Left >= Viewport.Right - ItemHeight;
    }

    protected override void PaintContent(Graphics g)
    {
        base.PaintContent(g);
        if (ItemHeight <= 0 || Items.Count == 0) return;
        using var f = new Font("Segoe UI", ItemHeight * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var br = new SolidBrush(Color.FromArgb(130, 130, 130));
        // Only the rows in view, one brush for all of them.
        int first = Math.Max(0, Viewport.Top / ItemHeight), last = Math.Min(Items.Count - 1, (Viewport.Bottom - 1) / ItemHeight);
        for (int i = first; i <= last; i++)
        {
            br.Color = i == hot ? Color.FromArgb(230, 90, 80) : Color.FromArgb(130, 130, 130);
            g.DrawString("✕", f, br, new RectangleF(Viewport.Right - ItemHeight, i * ItemHeight, ItemHeight, ItemHeight), sf);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int h = InX(e.X, e.Y, out int row) ? row : -1;
        if (h != hot) { hot = h; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hot != -1) { hot = -1; Invalidate(); } }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        LastDownWasX = e.Button == MouseButtons.Left && InX(e.X, e.Y, out _);
        if (LastDownWasX) { InX(e.X, e.Y, out int row); RemoveClicked?.Invoke(row); return; }
        base.OnMouseDown(e);
    }
}
