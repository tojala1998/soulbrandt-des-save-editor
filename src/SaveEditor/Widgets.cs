using System.Drawing;
using DarkUI.Config;
using DarkUI.Controls;

namespace SaveEditor;

public record Entry(string Text, object Tag);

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
            if (e.KeyCode == Keys.Escape) { Close(); tb.Text = display; e.Handled = true; }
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

    public void SetEntries(IEnumerable<Entry> entries) { all = entries.ToList(); }
    public void SetDisplay(string text) { display = text ?? ""; suppress = true; tb.Text = display; suppress = false; }
    public new bool Enabled { get => tb.Enabled; set => tb.Enabled = value; }

    void Pick(Entry e)
    {
        Close(); SetDisplay(e.Text);
        Picked?.Invoke(e);
        tb.SelectAll();
    }

    void Refill(string q)
    {
        q = q.Trim();
        shown = (q.Length == 0 || q == display ? all : all.Where(x => x.Text.Contains(q, StringComparison.OrdinalIgnoreCase))).Take(300).ToList();
        suppress = true;
        popup.List.Items.Clear();
        foreach (var x in shown) popup.List.Items.Add(new DarkUI.Controls.DarkListItem(x.Text));
        suppress = false;
        if (shown.Count == 0) { Close(); return; }
        // Row height follows the display scaling; the list opens below the box, or above it when there isn't room on screen.
        int rowH = Consts.Px(22); popup.List.ItemHeight = rowH; popup.List.Font = Font;
        var wa = Screen.FromControl(this).WorkingArea;
        var below = tb.PointToScreen(new Point(0, tb.Height)); var above = tb.PointToScreen(Point.Empty);
        int want = Math.Min(shown.Count, 12) * rowH + 4;
        int roomBelow = wa.Bottom - below.Y - 4, roomAbove = above.Y - wa.Top - 4;
        bool flip = want > roomBelow && roomAbove > roomBelow;
        int h = Math.Max(rowH + 4, Math.Min(want, flip ? roomAbove : roomBelow));
        h = Math.Max(rowH + 4, (h - 4) / rowH * rowH + 4);   // whole rows only, so the last one is never cut in half
        int w = Math.Max(Width, Consts.Px(260));
        popup.Size = new Size(w, h);
        popup.Location = new Point(Math.Min(below.X, wa.Right - w), flip ? above.Y - h : below.Y);
        if (!popup.Visible)
        {
            var form = FindForm();
            if (form != hooked)
            {   // the list belongs to the editor window: it goes away when you switch to another program or move the window
                hooked = form; form.Deactivate += (s, e) => Close(); form.LocationChanged += (s, e) => Close(); form.SizeChanged += (s, e) => Close();
            }
            popup.Show(form); if (!tb.Focused) tb.Focus();
        }
    }

    void Close() { if (popup.Visible) popup.Hide(); }
    protected override void Dispose(bool disposing) { if (disposing) popup.Dispose(); base.Dispose(disposing); }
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

    bool Ok(uint fam, int path, int level)
    {
        if (path > 0 && level < 1) return false;
        uint id = Names.IdFor(fam, path, level);
        int off = (int)(id % 100);
        return Names.PathOf(off) == path && Names.LevelOf(off) == level && names.Has(0, id);
    }

    void LayoutAll()
    {
        pathBox.SetBounds(0, 0, Width, pathBox.Height);
        int top = pathBox.Bottom + Consts.Px(4), perRow = 6, gap = Math.Max(1, Consts.Px(2)), bw = Math.Max(Consts.Px(20), (Width - gap * (perRow - 1)) / perRow), rowH = Consts.Px(26);
        for (int i = 0; i < 11; i++) btns[i].SetBounds((i % perRow) * (bw + gap), top + (i / perRow) * rowH, bw, rowH - Consts.Px(2));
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
            int off = (int)(it.Id % 100), cp = Names.PathOf(off), lv = Names.LevelOf(off);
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
        uint fam = item.Id / 100; int cp = Names.PathOf((int)(item.Id % 100));
        if (!Ok(fam, cp, lv)) return;
        uint id = Names.IdFor(fam, cp, lv);
        item.Id = id; RefillIfNew(); Bind(item, names); Changed?.Invoke();
    }

    void SetPath(int p)
    {
        if (item == null) return;
        uint fam = item.Id / 100; int curLv = Names.LevelOf((int)(item.Id % 100));
        uint id = 0;
        foreach (var lv in new[] { curLv, 1, 0 }) { if (Ok(fam, p, lv)) { id = Names.IdFor(fam, p, lv); break; } }
        if (id == 0) return;
        item.Id = id; RefillIfNew(); Bind(item, names); Changed?.Invoke();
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
        using var f = new Font("Segoe UI", ItemHeight * 0.42f, FontStyle.Bold, GraphicsUnit.Pixel);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        for (int i = 0; i < Items.Count; i++)
        {
            using var br = new SolidBrush(i == hot ? Color.FromArgb(230, 90, 80) : Color.FromArgb(130, 130, 130));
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
