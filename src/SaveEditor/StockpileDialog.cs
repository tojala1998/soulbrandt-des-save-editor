using System.Drawing;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

// Stockpile Thomas: the storage box that sits in the Nexus. The character's items on the left, the box on the right; move things across, add to the box
// directly, or take things out of it. Everything is done to the character in memory: nothing is written until the main window saves.
public sealed class StockpileDialog : ZoomForm
{
    protected override string WindowKey => "stockpile";
    public DesSave Character => save;
    // Raised after the stockpile or the character was changed here, so the main window can show it.
    public event Action DataChanged;
    // From the main window: a submenu of the slots an item can be equipped to (fromStorage: it comes out of the stockpile first).
    public Func<Item, string, bool, ToolStripMenuItem> EquipMenu;
    // Ctrl+Z (true) and Ctrl+R or Ctrl+Y (false) here undo and redo in the main window's history, which covers this window too.
    public event Action<bool> UndoRequested;
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Z)) { UndoRequested?.Invoke(true); return true; }
        // Delete removes what is picked in the focused list: the stockpile's Remove, or the character's Remove.
        // (After Delete or Enter the highlight moves to the row that took the old one's place.)
        if (keyData == Keys.Delete && (boxList.Focused || invList.Focused)) { if (boxList.Focused) InPlace(boxList, Remove); else InPlace(invList, RemoveFromCharacter); return true; }
        // Enter moves what is picked to the other side, like a double-click.
        if (keyData == Keys.Enter && boxList.Focused) { InPlace(boxList, Take); return true; }
        if (keyData == Keys.Enter && invList.Focused)
        {
            InPlace(invList, Store);
            return true;
        }
        if (keyData == (Keys.Control | Keys.A) && ActiveControl is not (TextBoxBase or SearchBox or NumericUpDown or DarkTextBox))
        {   // select everything in the list last used (the character's list to start)
            var lv = lastList ?? invList;
            if (lv.Items.Count > 0) lv.SelectItems(0, lv.Items.Count - 1);
            return true;
        }
        if (keyData == (Keys.Control | Keys.R) || keyData == (Keys.Control | Keys.Y)) { UndoRequested?.Invoke(false); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    static void InPlace(DarkListView lv, Action act)
    {
        int at = lv.SelectedIndices.Count > 0 ? lv.SelectedIndices.Min() : -1;
        act();
        lv.SelectInPlaceOf(at);
        lv.Focus();
    }
    // The main window changed the character (equipment, items, stats): show it. Nothing to do while this window is itself telling the main
    // window about a change (DataChanged): the lists were just rebuilt, so one action here rebuilds them once, not again for each Sync it causes.
    public void Sync() { if (!raising) RefreshLists(); }
    // The main window has a new object for the same character (it makes one on every save): show that one from now on, keeping the window open.
    // Selections are kept by item where the same item is in the new object (by category, id and count otherwise).
    public void Rebind(DesSave save)
    {
        if (save == null || IsDisposed) return;
        bool other = !ReferenceEquals(save, this.save);
        this.save = save;
        Text = "Stockpile Thomas  -  " + save.Name;
        RefreshLists(other);
    }
    DesSave save;
    bool raising;   // DataChanged is being raised (see Sync)
    readonly Names names;
    readonly DarkListView invList = new() { MultiSelect = true, HorizontalScroll = false }, boxList = new() { MultiSelect = true, HorizontalScroll = false };
    readonly DarkTextBox invFilter = new(), boxFilter = new();
    readonly DarkLabel lblInv = new() { AutoSize = true }, lblBox = new() { AutoSize = true }, lblNote = new() { AutoSize = false };
    // Live weight of what is picked on each side (the stockpile side turns red, and Take greys out, when it wouldn't fit the item burden).
    readonly DarkLabel lblInvSel = new() { AutoSize = false }, lblBoxSel = new() { AutoSize = false };
    DarkListView lastList;   // the list Ctrl+A selects all of
    float takeW, takeRoom;   // the stockpile side's picked weight and the character's free burden, as last tallied
    readonly DarkButton btnStore = new() { Text = "Store  →" }, btnTake = new() { Text = "←  Take" }, btnRemove = new() { Text = "Remove" }, btnRemoveInv = new() { Text = "Remove" }, btnAutoStore = new() { Text = "Store all  \u25be" }, btnGiveAll = new() { Text = "Give all  ▾" }, btnRemoveAll = new() { Text = "Remove all" }, btnDone = new() { Text = "Done" }, btnAdd = new() { Text = "Add" };
    readonly DarkNumericUpDown amount = new() { Minimum = 0, Maximum = 999, Width = 70, TextAlign = HorizontalAlignment.Right };
    readonly DarkNumericUpDown addCount = new() { Minimum = 1, Maximum = 99, Value = 1, Width = 70, TextAlign = HorizontalAlignment.Right };
    readonly KindFilter addCat = new("addfilter.box");   // which kinds the add list shows
    readonly SearchBox addSearch = new();
    Entry addPick;
    List<Item> shownInv = new(), shownBox = new();
    public bool Changed { get; private set; }

    static bool IsNoEquipment(Item it) => DesSave.IsNoEquipment(it.Cat, it.Id);
    static int CatOrder(uint cat) => cat switch { 0 => 0, 0x10000000 => 1, 0x20000000 => 2, _ => 3 };
    string CatLabel(uint cat) => DesSave.Cats.Where(c => c.Code == cat).Select(c => c.Label).DefaultIfEmpty("Other").First();
    string Label(Item it, bool box)
    {
        bool stack = DesSave.StackMax(it.Cat, it.Id, box) > 1 || it.Count > 1;   // the game keeps 2 on a couple of keys
        return $"{names.Name(it)}{(stack ? "  x" + it.Count : "")}   [{CatLabel(it.Cat)}]";
    }

    public StockpileDialog(DesSave save, Names names)
    {
        this.save = save; this.names = names;
        Text = "Stockpile Thomas  -  " + save.Name;
        Font = new Font("Segoe UI", 9.5f);
        ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = true;
        FormBorderStyle = FormBorderStyle.Sizable;   // any shape, the contents scale to fit and stay centred (see ZoomForm)
        ClientSize = new Size(1040, 700);

        lblInv.Location = new Point(14, 12); lblBox.Location = new Point(566, 12);
        Controls.Add(lblInv); Controls.Add(lblBox);
        Controls.Add(new DarkLabel { Text = "Filter", AutoSize = true, Location = new Point(14, 40) });
        Controls.Add(new DarkLabel { Text = "Filter", AutoSize = true, Location = new Point(566, 40) });
        invFilter.SetBounds(60, 36, 400, 26); boxFilter.SetBounds(612, 36, 414, 26);
        Controls.Add(invFilter); Controls.Add(boxFilter);
        invList.Location = new Point(14, 70); invList.Size = new Size(446, 420); invList.ItemHeight = 24; invList.Font = new Font("Segoe UI", 10f);
        boxList.Location = new Point(566, 70); boxList.Size = new Size(460, 420); boxList.ItemHeight = 24; boxList.Font = new Font("Segoe UI", 10f);
        Controls.Add(invList); Controls.Add(boxList);

        btnStore.SetBounds(472, 150, 84, 34); btnTake.SetBounds(472, 196, 84, 34);
        Controls.Add(btnStore); Controls.Add(btnTake);
        var lblAmt = new DarkLabel { Text = "Amount\n(0 = all)", AutoSize = true, Location = new Point(474, 248) };
        amount.Location = new Point(474, 290); Controls.Add(lblAmt); Controls.Add(amount);

        btnRemove.SetBounds(566, 498, 120, 32); Controls.Add(btnRemove);
        btnRemoveInv.SetBounds(14, 498, 120, 32); Controls.Add(btnRemoveInv);   // removes from the character
        btnAutoStore.SetBounds(142, 498, 140, 32); Controls.Add(btnAutoStore);
        lblInvSel.SetBounds(290, 505, 172, 22); lblBoxSel.SetBounds(822, 505, 206, 22); Controls.Add(lblInvSel); Controls.Add(lblBoxSel);
        invList.SelectedIndicesChanged += (s, e) => { lastList = invList; UpdateTally(); };
        boxList.SelectedIndicesChanged += (s, e) => { lastList = boxList; UpdateTally(); };
        invList.GotFocus += (s, e) => lastList = invList; boxList.GotFocus += (s, e) => lastList = boxList;
        amount.ValueChanged += (s, e) => UpdateTally();
        invList.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) RightClick(invList, false, e.Location); };
        boxList.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) RightClick(boxList, true, e.Location); };
        BuildAutoStoreMenu();
        btnRemoveAll.SetBounds(694, 498, 120, 32); Controls.Add(btnRemoveAll);
        btnRemoveAll.Click += (s, e) =>
        {
            if (save.Storage.Count == 0) { Say("The stockpile is already empty.", false); return; }
            int n = save.Storage.Count;
            save.Storage.Clear();
            Finish(true);
            Say($"Removed all {n} {(n == 1 ? "thing" : "things")} from the stockpile. Ctrl+Z brings them back.", true);
        };

        Controls.Add(new DarkLabel { Text = "Add something to the stockpile directly", AutoSize = true, Location = new Point(14, 548), Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) });
        addCat.SetBounds(14, 578, 150, 32); Controls.Add(addCat);
        addSearch.SetBounds(172, 578, 494, 32); Controls.Add(addSearch);
        Controls.Add(new DarkLabel { Text = "Count", AutoSize = true, Location = new Point(684, 584) });
        addCount.Location = new Point(736, 578); Controls.Add(addCount);
        btnAdd.SetBounds(820, 576, 96, 32); Controls.Add(btnAdd);
        // Give all: a menu like Store all's (Give now, the kinds to give, whether keys come too), plus Give key items only
        btnGiveAll.SetBounds(924, 576, 102, 32); Controls.Add(btnGiveAll);
        BuildGiveAllMenu();

        lblNote.SetBounds(14, 628, 800, 58); Controls.Add(lblNote);
        btnDone.SetBounds(926, 650, 100, 36); Controls.Add(btnDone);

        invFilter.TextChanged += (s, e) => RefreshLists(); boxFilter.TextChanged += (s, e) => RefreshLists();
        btnStore.Click += (s, e) => Store(); btnTake.Click += (s, e) => Take(); btnRemove.Click += (s, e) => Remove(); btnRemoveInv.Click += (s, e) => RemoveFromCharacter();
        // Double-click a row to move it to the other side (an equipped item asks before it is unequipped and stored).
        invList.DoubleClick += (s, e) =>
        {
            int i = invList.LastDownIndex; if (i < 0 || i >= shownInv.Count || ModifierKeys != Keys.None) return;
            Store();   // an equipped item asks first
        };
        boxList.DoubleClick += (s, e) =>
        {
            int i = boxList.LastDownIndex; if (i < 0 || i >= shownBox.Count || ModifierKeys != Keys.None) return;
            Take();
        };
        btnAdd.Click += (s, e) => AddDirect();
        btnDone.Click += (s, e) => Close();
        // No CancelButton: Esc doesn't close the stockpile (only Done or the window's X do).
        addCat.Changed += FillAddList;
        addSearch.Picked += e => { addPick = e; var (cat, id) = ((uint, uint))e.Tag; uint max = DesSave.StackMax(cat, id, true); addCount.Maximum = Math.Max(1, max); addCount.Enabled = max > 1; if (addCount.Value > addCount.Maximum) addCount.Value = addCount.Maximum; };
        FillAddList();
        RefreshLists();
        Say("The stockpile is Thomas's box in the Nexus. Pick things on one side and move them across; nothing is written until you save in the main window.", false);
    }

    protected override void ZoomChanged() { invList.ItemHeight = Px(24); boxList.ItemHeight = Px(24); }

    void Say(string text, bool good) { lblNote.Text = text; lblNote.ForeColor = good ? Color.FromArgb(143, 184, 122) : Colors.LightText; }

    // What is in the stockpile first, then what the character carries, a line, then everything else.
    void SetAddEntries()
    {
        // Every kind the Filter has ticked, in the kinds' order; with more than one kind, each name says its kind.
        var cats = DesSave.Cats.Where(c => addCat.Cats.Contains(c.Code)).ToList();
        var all = cats.SelectMany(c => names.BaseItems(c.Key)
            .Where(kv => !IsNoEquipment(new Item { Cat = c.Code, Id = kv.Key }) && (c.Code != 0x10000000 || kv.Key / 100000 <= 4))
            .Select(kv => new Entry(cats.Count > 1 ? $"{kv.Value}  [{c.Label}]" : kv.Value, (c.Code, kv.Key)))).ToList();
        var stored = save.Storage.Select(x => (x.Cat, x.Id)).ToHashSet();
        var carried = save.Items.Select(x => (x.Cat, x.Id)).ToHashSet();
        (uint, uint) Key(Entry e) => e.Tag is (uint c, uint i) ? (c, i) : (uint.MaxValue, uint.MaxValue);
        addSearch.SetEntries(OwnedFirst.Build(all, e => stored.Contains(Key(e)) ? "(in storage)" : carried.Contains(Key(e)) ? "(owned)" : null, e => stored.Contains(Key(e)) ? 0 : 1));
    }

    void FillAddList()
    {
        SetAddEntries();
        addSearch.SetDisplay(""); addPick = null;
        addCount.Enabled = addCat.Cats.Contains(0x40000000u); addCount.Maximum = 99;   // picking something settles it
    }

    IEnumerable<Item> Sorted(IEnumerable<Item> items, string filter) =>
        items.Where(i => filter.Length == 0 || names.Name(i).Contains(filter, StringComparison.OrdinalIgnoreCase))
             .OrderBy(i => CatOrder(i.Cat)).ThenBy(i => names.Name(i), StringComparer.OrdinalIgnoreCase);

    // Both lists in one pass each (SetItems keeps the scroll position); what was selected stays selected when it is still shown.
    // byKey: the character object was swapped (Rebind), so an item that isn't the same object is found again by category, id and count.
    void RefreshLists(bool byKey = false)
    {
        SetAddEntries();
        var keepInv = SelectedOf(invList, shownInv); var keepBox = SelectedOf(boxList, shownBox);
        shownInv = Sorted(save.Items.Where(i => !IsNoEquipment(i)), invFilter.Text.Trim()).ToList();
        shownBox = Sorted(save.Storage, boxFilter.Text.Trim()).ToList();
        var equipped = save.Equip.Where(i => i != null).ToHashSet();   // (Item has no Equals of its own: by object, as Contains was)
        invList.SetItems(shownInv.Select(it =>
        {
            bool eq = equipped.Contains(it);
            return new DarkListItem(Label(it, false) + (eq ? "   (equipped)" : "")) { TextColor = eq ? Color.FromArgb(226, 190, 110) : Colors.LightText };
        }).ToList());
        boxList.SetItems(shownBox.Select(it => new DarkListItem(Label(it, true))).ToList());
        Reselect(invList, shownInv, keepInv, byKey);
        Reselect(boxList, shownBox, keepBox, byKey);
        bool w = DesSave.HasWeights; float b = save.Burden(), max = save.MaxBurden;
        lblInv.Text = $"On {save.Name}  ({save.Items.Count(i => !IsNoEquipment(i))} items)" + (w ? $"   Item burden {b:0.0} / {max:0.0}" + (save.BurdenRingBonus > 0 ? $"  ({save.BaseBurden} + {save.BurdenRingBonus:0.#} ring)" : "") : "");
        lblInv.ForeColor = !w ? Colors.LightText : b > max ? Color.FromArgb(220, 100, 100) : b > max * 0.9 ? Color.FromArgb(226, 190, 110) : Colors.LightText;
        lblBox.Text = $"In Thomas's stockpile  ({save.Storage.Count} of {DesSave.StorageMax})";
        UpdateTally();
    }

    // How much each side's picked items weigh (with Amount when one stack is picked), and whether taking them would go over the item burden.
    void UpdateTally()
    {
        if (save == null) return;
        bool w = DesSave.HasWeights;
        var inv = SelectedOf(invList, shownInv); var box = SelectedOf(boxList, shownBox);
        uint Moving(Item it, int picked, bool fromBox)
        {
            uint max = DesSave.StackMax(it.Cat, it.Id, false);
            uint n = picked == 1 && amount.Value > 0 && max > 1 ? Math.Min(it.Count, (uint)amount.Value) : it.Count;
            return fromBox && max > 1 ? Math.Min(n, max) : n;
        }
        float invW = inv.Sum(it => DesSave.WeightOf(it.Cat, it.Id) * Moving(it, inv.Count, false));
        float boxW = box.Sum(it => DesSave.WeightOf(it.Cat, it.Id) * Moving(it, box.Count, true));
        float room = save.MaxBurden - save.Burden();
        bool over = w && box.Count > 0 && boxW > room + 0.0005f;
        takeW = boxW; takeRoom = room;
        lblInvSel.Text = w && inv.Count > 0 ? $"Selected: {invW:0.0} weight" : "";
        lblBoxSel.Text = w && box.Count > 0 ? $"Selected: {boxW:0.0}   (room {Math.Max(0, room):0.0})" : "";
        lblBoxSel.ForeColor = over ? Color.FromArgb(230, 95, 85) : Colors.LightText;
        btnTake.Enabled = !over;
    }

    static List<Item> SelectedOf(DarkListView lv, List<Item> shown) => lv.SelectedIndices.Where(i => i < shown.Count).Select(i => shown[i]).ToList();

    static void Reselect(DarkListView lv, List<Item> shown, List<Item> keep, bool byKey)
    {
        if (keep.Count == 0 || shown.Count == 0) return;   // (SelectItems fails on an empty list)
        var at = new Dictionary<Item, int>(shown.Count);
        for (int i = 0; i < shown.Count; i++) at[shown[i]] = i;
        var idx = new List<int>();
        foreach (var it in keep)
        {
            int i = at.TryGetValue(it, out var j) ? j : -1;
            if (i < 0 && byKey)
                for (int n = 0; n < shown.Count; n++)
                    if (!idx.Contains(n) && shown[n].Cat == it.Cat && shown[n].Id == it.Id && shown[n].Count == it.Count) { i = n; break; }
            if (i >= 0 && !idx.Contains(i)) idx.Add(i);
        }
        if (idx.Count > 0) lv.SelectItems(idx);
    }

    // Puts up to n of an item into the box (a new stack when the old one is full). Returns how many went in.
    uint PutInBox(uint cat, uint id, uint n, ushort misc1, uint[] dur) => PutInBox(save, cat, id, n, misc1, dur);
    static uint PutInBox(DesSave save, uint cat, uint id, uint n, ushort misc1, uint[] dur)
    {
        uint max = DesSave.StackMax(cat, id, true), put = 0;
        if (DesSave.IsUnique(cat, id))
        {   // one entry, moved whole (the game itself keeps a count of 2 on the Iron Ring of Keys), and never a second one
            if (n == 0 || save.Storage.Any(x => x.Cat == cat && x.Id == id) || save.Storage.Count >= DesSave.StorageMax) return 0;
            save.Storage.Add(new Item { Cat = cat, Id = id, Count = n, Misc1 = misc1, Misc2 = 0x21, Dur = new[] { dur[0], dur[1] }, IsNew = true });
            return n;
        }
        while (n > 0)
        {
            var ex = max > 1 ? save.Storage.FirstOrDefault(x => x.Cat == cat && x.Id == id && x.Count < max) : null;
            if (ex != null) { uint k = Math.Min(n, max - ex.Count); ex.Count += k; n -= k; put += k; continue; }
            if (save.Storage.Count >= DesSave.StorageMax) break;
            uint take = Math.Min(n, max);
            save.Storage.Add(new Item { Cat = cat, Id = id, Count = take, Misc1 = misc1, Misc2 = 0x21, Dur = new[] { dur[0], dur[1] }, IsNew = true });
            n -= take; put += take;
        }
        return put;
    }

    internal static uint[] CleanDur(Item it)
    {
        if (it.Cat != 0 && it.Cat != 0x10000000) return new uint[] { 0, 0 };
        uint mx = DesSave.MaxDurability(it.Cat, it.Id);
        return mx > 0 && it.Dur[0] > mx ? new uint[] { mx, 0 } : new[] { it.Dur[0], it.Dur[1] };
    }

    void Store()
    {
        var sel = SelectedOf(invList, shownInv);
        if (sel.Count == 0) { Say("Pick something on the character first.", false); return; }
        // Equipped items: ask, then unequip them and store them (No leaves them equipped and stores the rest). Storing only part of a
        // stack leaves what stays equipped, so it doesn't ask.
        bool part = sel.Count == 1 && amount.Value > 0 && sel[0].Count > amount.Value && DesSave.StackMax(sel[0].Cat, sel[0].Id, true) > 1;
        var worn = part ? new List<Item>() : sel.Where(it => save.Equip.Contains(it)).ToList();
        if (worn.Count > 0 && AskOnce.Show(this, "ask.unequip.store", worn.Count == 1 ? $"{names.Name(worn[0])} is equipped.\n\nUnequip it and store it?" : $"{worn.Count} of these are equipped.\n\nUnequip them and store them?",
                "Unequip item and store?", DarkMessageBoxIcon.Warning, DarkDialogButton.YesNo, DialogResult.Yes) == DialogResult.Yes)
            foreach (var it in worn) save.Unequip(it);
        int moved = 0, equipped = 0, full = 0, single = 0;
        foreach (var it in sel)
        {
            if (save.Equip.Contains(it)) { equipped++; continue; }
            if (DesSave.IsUnique(it.Cat, it.Id) && save.Storage.Any(x => x.Cat == it.Cat && x.Id == it.Id)) { single++; continue; }   // only ever one
            uint want = sel.Count == 1 && amount.Value > 0 && DesSave.StackMax(it.Cat, it.Id, true) > 1 ? Math.Min(it.Count, (uint)amount.Value) : it.Count;
            uint put = PutInBox(it.Cat, it.Id, want, it.Misc1, CleanDur(it));
            if (put < want) full++;
            if (put == 0) continue;
            moved++; it.Count -= put;
            if (it.Count == 0 || DesSave.StackMax(it.Cat, it.Id, false) == 1) save.Items.Remove(it);
        }
        Finish(moved > 0);
        Say($"Stored {moved} {(moved == 1 ? "thing" : "things")}." + (equipped > 0 ? $" {equipped} equipped {(equipped == 1 ? "item was" : "items were")} left alone: unequip first." : "") + (full > 0 ? " The stockpile or a stack is full: the rest stayed on the character." : "") + (single > 0 ? " One-of-a-kind items already in the stockpile stayed on the character: there can only be one." : ""), moved > 0);
    }

    void Take()
    {
        var sel = SelectedOf(boxList, shownBox);
        if (sel.Count == 0) { Say("Pick something in the stockpile first.", false); return; }
        UpdateTally();   // Take (button or double-click) only moves what fits the item burden
        if (!btnTake.Enabled)
        {
            Say($"Too heavy to take: that weighs {takeW:0.0} and {save.Name} has room for {Math.Max(0, takeRoom):0.0} more. Pick less, or store something first.", false);
            lblNote.ForeColor = Color.FromArgb(230, 95, 85);
            return;
        }
        int moved = 0, blocked = 0, heavy = 0;
        foreach (var s in sel)
        {
            if (DesSave.IsUnique(s.Cat, s.Id) && save.Items.Any(x => x.Cat == s.Cat && x.Id == s.Id)) { blocked++; continue; }   // only ever one
            uint maxChar = DesSave.StackMax(s.Cat, s.Id, false);
            uint want = sel.Count == 1 && amount.Value > 0 && maxChar > 1 ? Math.Min(s.Count, (uint)amount.Value) : s.Count;
            float wt = DesSave.WeightOf(s.Cat, s.Id);
            if (DesSave.HasWeights && wt > 0)   // the character can only carry so much (70 + 2 x Vitality); the stockpile has no weight limit
            {
                uint fit = (uint)Math.Max(0, Math.Floor((save.MaxBurden - save.Burden() + 0.0005f) / wt));
                if (fit < want) { want = fit; heavy++; }
                if (want == 0) continue;
            }
            uint got = 0;
            if (maxChar > 1)
            {
                var ex = save.Items.FirstOrDefault(x => x.Cat == s.Cat && x.Id == s.Id);
                if (ex != null) { got = Math.Min(want, maxChar - Math.Min(maxChar, ex.Count)); ex.Count += got; if (got > 0) ex.FromPick = false; }
                else if (save.Items.Count < DesSave.InvLimit) { got = Math.Min(want, maxChar); var ni = DesSave.NewItem(s.Cat, s.Id, got); ni.Misc1 = s.Misc1; save.Items.Add(ni); }
            }
            else if (save.Items.Count < DesSave.InvLimit)
            {
                got = DesSave.IsUnique(s.Cat, s.Id) ? s.Count : 1;   // a one-of-a-kind entry moves whole
                var ni = DesSave.NewItem(s.Cat, s.Id, got); ni.Misc1 = s.Misc1; ni.Dur = CleanDur(s); save.Items.Add(ni);
            }
            if (got < want) blocked++;
            if (got == 0) continue;
            moved++; s.Count -= got; if (s.Count == 0 || maxChar == 1) save.Storage.Remove(s);
        }
        Finish(moved > 0);
        Say($"Took {moved} {(moved == 1 ? "thing" : "things")} out." + (blocked > 0 ? " Some stayed in the stockpile: the character already holds the most of that item (one, for a one-of-a-kind item), or has no room." : "") + (heavy > 0 ? $" Some stayed in the stockpile: too heavy for the item burden limit ({save.MaxBurden}, from Vitality {save.Stats[0]})." : ""), moved > 0);
    }

    void Remove()
    {
        var sel = SelectedOf(boxList, shownBox);
        if (sel.Count == 0) { Say("Pick something in the stockpile first.", false); return; }
        bool one = sel.Count == 1 && amount.Value > 0 && sel[0].Count > amount.Value && DesSave.StackMax(sel[0].Cat, sel[0].Id, true) > 1;
        if (one) sel[0].Count -= (uint)amount.Value; else foreach (var s in sel) save.Storage.Remove(s);
        Finish(true);
        Say(one ? $"Removed {amount.Value:0} from the stack." : $"Removed {sel.Count} {(sel.Count == 1 ? "thing" : "things")} from the stockpile.", true);
    }

    // ------------------------------------------------------------------ right-click menus
    // The character's side: Store, Equip to, Remove. The stockpile's side: Take, Take and equip, Remove. A right-click picks the row it is on.
    void RightClick(DarkListView lv, bool box, Point at)
    {
        var shown = box ? shownBox : shownInv;
        int i = lv.LastDownIndex; if (i < 0 || i >= shown.Count) return;
        var it = shown[i];
        var m = DarkMenus.New(lv.Font);
        if (box)
        {
            DarkMenus.Action(m.Items, "Take", Take, bold: true, font: m.Font, enabled: btnTake.Enabled);
            if (EquipMenu?.Invoke(it, "Take and equip to", true) is ToolStripMenuItem eq) m.Items.Add(eq);
            DarkMenus.AddWeaponLevels(m.Items, it, names, () => Finish(true));
            DarkMenus.Sep(m.Items);
            DarkMenus.Action(m.Items, "Remove", Remove);
        }
        else
        {
            DarkMenus.Action(m.Items, "Store", Store, bold: true, font: m.Font);
            if (EquipMenu?.Invoke(it, "Equip to", false) is ToolStripMenuItem eq) m.Items.Add(eq);
            DarkMenus.AddWeaponLevels(m.Items, it, names, () => Finish(true));
            DarkMenus.Sep(m.Items);
            DarkMenus.Action(m.Items, "Remove", RemoveFromCharacter);
        }
        m.Closed += (o, a) => BeginInvoke(new Action(m.Dispose));
        m.Show(lv, at);
    }

    // ------------------------------------------------------------------ give all menu
    static readonly (string Key, string Text, uint Cat)[] GiveKinds =
    {
        ("weapons", "Weapons, shields, arrows and bolts", 0u), ("armor", "Armor", 0x10000000u), ("rings", "Rings", 0x20000000u), ("items", "Items", 0x40000000u),
    };
    static bool GiveOpt(string key, bool def) => EditorSettings.Get("giveall." + key) is string v ? v == "1" : def;

    void BuildGiveAllMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), BackColor = Colors.LightBackground };
        var go = new ToolStripMenuItem("Give now") { ForeColor = Colors.LightText };
        go.Click += (s, e) => GiveAll(false);
        menu.Items.Add(go);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripLabel("Give these kinds:") { ForeColor = Colors.DisabledText });
        ToolStripMenuItem Check(string key, string text, bool def)
        {
            var it = new ToolStripMenuItem(text) { CheckOnClick = true, Checked = GiveOpt(key, def), ForeColor = Colors.LightText };
            it.CheckedChanged += (s, e) => EditorSettings.Set("giveall." + key, it.Checked ? "1" : "0");
            menu.Items.Add(it); return it;
        }
        foreach (var (key, text, _) in GiveKinds) Check(key, text, true);
        menu.Items.Add(new ToolStripSeparator());
        Check("nokeys", "Leave out keys and quest items", true);
        menu.Items.Add(new ToolStripSeparator());
        var keysOnly = new ToolStripMenuItem("Give key items only") { ForeColor = Colors.LightText };
        keysOnly.Click += (s, e) => GiveAll(true);
        menu.Items.Add(keysOnly);
        menu.Closing += (s, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && menu.GetItemAt(menu.PointToClient(Cursor.Position)) is ToolStripMenuItem m && m.CheckOnClick) e.Cancel = true; };
        // left or right click opens the menu; a second click closes it
        DarkMenus.Attach(btnGiveAll, menu, () => { menu.Font = Font; go.Font = new Font(Font, FontStyle.Bold); return new Point(btnGiveAll.Width - menu.PreferredSize.Width, btnGiveAll.Height); });
    }

    // ------------------------------------------------------------------ store all
    // Store all: stores everything the character carries that isn't equipped (equipped too, unequipped first, when "Include equipped
    // items" is ticked), within the kinds ticked in its menu and leaving what the "keep" options name. Keys and quest items always
    // stay. The choices are remembered.
    static readonly (string Key, string Text, bool Default)[] AutoKinds =
    {
        ("weapons", "Weapons and shields", true), ("armor", "Armor", true), ("rings", "Rings", true), ("items", "Items", true),
    };
    static readonly (string Key, string Text, bool Default)[] AutoEquipped = { ("equipped", "Include equipped items", false) };
    static readonly (string Key, string Text, bool Default)[] AutoKeeps =
    {
        ("keep.healing", "Keep healing items (grasses, spices)", true),
        ("keep.ammo", "Keep arrows and bolts", true),
        ("keep.upgrade", "Keep upgrade materials (shards, chunks)", false),
        ("keep.unique", "Keep one-of-a-kind items", false),
    };
    static bool AutoOpt(string key, bool def) => EditorSettings.Get("autostore." + key) is string v ? v == "1" : def;

    void BuildAutoStoreMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), BackColor = Colors.LightBackground };
        var go = new ToolStripMenuItem("Store now") { ForeColor = Colors.LightText, Font = new Font(Font, FontStyle.Bold) };
        go.Click += (s, e) => AutoStore();
        menu.Items.Add(go);
        menu.Items.Add(new ToolStripSeparator());
        AddStoreAllOptions(menu);
        // left or right click opens the menu; a second click closes it
        DarkMenus.Attach(btnAutoStore, menu, () => { menu.Font = Font; go.Font = new Font(Font, FontStyle.Bold); return new Point(0, btnAutoStore.Height); });
    }

    // The Store all options (kinds to store, things to keep), saved under "autostore.*": the Store all menu here and the item burden
    // prompt in the main window both show them. Ticking one leaves the menu open.
    public static void AddStoreAllOptions(ContextMenuStrip menu)
    {
        menu.Items.Add(new ToolStripLabel("Store these kinds:") { ForeColor = Colors.DisabledText });
        var sep = new[] { ((string, string, bool))("", "", false) };
        foreach (var (key, text, def) in AutoKinds.Concat(sep).Concat(AutoEquipped).Concat(sep).Concat(AutoKeeps))
        {
            if (key == "") { menu.Items.Add(new ToolStripSeparator()); continue; }
            var it = new ToolStripMenuItem(text) { CheckOnClick = true, Checked = AutoOpt(key, def), ForeColor = Colors.LightText };
            it.CheckedChanged += (s, e) =>
            {
                // The first time Include equipped items is ticked: say once what it does (Cancel unticks it, and it asks again next time).
                if (key == "equipped" && it.Checked && EditorSettings.Get("autostore.equipped.warned") != "1")
                {
                    // asked once the menu has closed (a message box opened from inside the menu's own click doesn't behave)
                    var owner = menu.SourceControl?.FindForm() ?? Form.ActiveForm;
                    menu.Close();
                    owner?.BeginInvoke(new Action(() =>
                    {
                        using var warn = new DarkMessageBox("With every kind above ticked, Store all will unequip and store your equipped weapons, armor, rings and quick items too. " +
                            "The keep options still apply (healing items, arrows and bolts stay if those are ticked), and Ctrl+Z takes it back.\n\nYou'll only see this once.",
                            "Include equipped items", DarkMessageBoxIcon.Warning, DarkDialogButton.OkCancel) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = 520 };
                        if (warn.ShowDialog(owner) == DialogResult.OK) EditorSettings.Set("autostore.equipped.warned", "1");
                        else it.Checked = false;   // (saves "0" through this same handler)
                    }));
                }
                EditorSettings.Set("autostore." + key, it.Checked ? "1" : "0");
            };
            menu.Items.Add(it);
        }
        menu.Closing += (s, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked && menu.GetItemAt(menu.PointToClient(Cursor.Position)) is ToolStripMenuItem m && m.CheckOnClick) e.Cancel = true; };
    }

    bool AutoStores(Item it) => AutoStores(save, names, it);
    static bool AutoStores(DesSave save, Names names, Item it)
    {
        if (IsNoEquipment(it)) return false;
        if (save.Equip.Contains(it) && !AutoOpt("equipped", false)) return false;   // the kind and keep ticks below still apply to equipped items
        if (it.Cat == 0x40000000 && GiveAllSkip(it.Id)) return false;   // keys and quest items
        string kind = it.Cat switch { 0 => "weapons", 0x10000000 => "armor", 0x20000000 => "rings", _ => "items" };
        if (!AutoOpt(kind, true)) return false;
        string n = names.Name(it);
        if (AutoOpt("keep.healing", true) && it.Cat == 0x40000000 && (n.Contains("Grass", StringComparison.OrdinalIgnoreCase) || n.Contains("Spice", StringComparison.OrdinalIgnoreCase))) return false;
        if (AutoOpt("keep.ammo", true) && DesSave.IsAmmoId(it.Cat, it.Id)) return false;
        if (AutoOpt("keep.upgrade", false) && it.Cat == 0x40000000 && (n.Contains("Shard of", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Chunk of", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Pure ", StringComparison.OrdinalIgnoreCase))) return false;
        if (AutoOpt("keep.unique", false) && DesSave.IsUnique(it.Cat, it.Id)) return false;
        return true;
    }

    // Store all on a character, with the saved options: what it moved, what didn't fit the box, and one-of-a-kind items already stored.
    // keep: an item that stays whatever the options say (the stack the main window is about to grow).
    public static (int Moved, int Full, int Single) StoreAll(DesSave save, Names names, Item keep = null)
    {
        int moved = 0, full = 0, single = 0;
        foreach (var it in save.Items.Where(x => x != keep && AutoStores(save, names, x)).ToList())
        {
            if (DesSave.IsUnique(it.Cat, it.Id) && save.Storage.Any(x => x.Cat == it.Cat && x.Id == it.Id)) { single++; continue; }
            // an equipped item (Include equipped items): taken off first; if any of it stays on the character, it goes back on
            var slots = Enumerable.Range(0, save.Equip.Length).Where(i => save.Equip[i] == it).ToList();
            if (slots.Count > 0) save.Unequip(it);
            uint put = PutInBox(save, it.Cat, it.Id, it.Count, it.Misc1, CleanDur(it));
            if (put < it.Count) full++;
            if (put > 0)
            {
                moved++; it.Count -= put;
                if (it.Count == 0 || DesSave.StackMax(it.Cat, it.Id, false) == 1) save.Items.Remove(it);
            }
            if (save.Items.Contains(it)) foreach (var i in slots) save.Equip[i] = it;
        }
        return (moved, full, single);
    }

    void AutoStore()
    {
        if (!save.Items.Any(AutoStores)) { Say("Nothing to store: everything left is equipped or kept by the Store all options.", false); return; }
        var kinds = AutoKinds.Where(k => AutoOpt(k.Key, k.Default)).Select(k => k.Text.ToLowerInvariant()).ToList();
        var keeps = AutoKeeps.Where(k => AutoOpt(k.Key, k.Default)).Select(k => k.Text["Keep ".Length..]).ToList();
        string msg = "Store all moves into the stockpile what the character carries: " + string.Join(", ", kinds)
            + (AutoOpt("equipped", false) ? ", equipped things included (they're unequipped first)." : ", but not what's equipped.")
            + (keeps.Count > 0 ? " It keeps " + string.Join("; ", keeps) + "." : "") + " Keys and quest items always stay."
            + "\n\nThe menu beside Store all sets what it stores. Nothing is written until you save, and Ctrl+Z takes it back.";
        if (AskOnce.Once(this, "once.storeall", msg, "Store all", DarkMessageBoxIcon.Warning, DarkDialogButton.YesNo, DialogResult.Yes) != DialogResult.Yes) return;
        var (moved, full, single) = StoreAll(save, names);
        Finish(moved > 0);
        Say($"Stored {moved} {(moved == 1 ? "thing" : "things")}. Ctrl+Z takes it back." + (full > 0 ? " The stockpile ran out of room for some." : "") + (single > 0 ? $" {single} one-of-a-kind {(single == 1 ? "item stayed" : "items stayed")}: the stockpile already has one." : ""), moved > 0);
    }

    // Remove from the character (not into the stockpile). Equipped items are taken off first, if you say so.
    void RemoveFromCharacter()
    {
        var sel = SelectedOf(invList, shownInv);
        if (sel.Count == 0) { Say("Pick something on the character first.", false); return; }
        if (sel.Count == 1 && amount.Value > 0 && sel[0].Count > amount.Value && DesSave.StackMax(sel[0].Cat, sel[0].Id, false) > 1)
        {   // part of a stack: what stays can stay equipped
            sel[0].Count -= (uint)amount.Value;
            Finish(true); Say($"Removed {amount.Value:0} from the stack.", true); return;
        }
        var worn = sel.Where(it => save.Equip.Contains(it)).ToList();
        if (worn.Count > 0 && AskOnce.Show(this, "ask.unequip.remove", worn.Count == 1 ? $"{names.Name(worn[0])} is equipped.\n\nUnequip it and remove it?" : $"{worn.Count} of these are equipped.\n\nUnequip them and remove them?",
            "Unequip item and remove?", DarkMessageBoxIcon.Warning, DarkDialogButton.YesNo, DialogResult.Yes) != DialogResult.Yes) return;
        foreach (var it in worn) save.Unequip(it);
        foreach (var it in sel) save.Items.Remove(it);
        Finish(true);
        Say($"Removed {sel.Count} {(sel.Count == 1 ? "thing" : "things")} from {save.Name}." + (worn.Count > 0 ? $" {worn.Count} {(worn.Count == 1 ? "was" : "were")} unequipped first." : ""), true);
    }

    void AddDirect()
    {
        if (addPick == null) { Say("Type in the box and pick an item from the list first.", false); return; }
        var (cat, id) = ((uint, uint))addPick.Tag;
        if (DesSave.IsUnique(cat, id) && save.HasAny(cat, id)) { Say($"{names.Name(cat, id)} is one of a kind and {save.Name} already has it.", false); return; }
        // A weapon with more than one upgrade path or level: ask which, and how many copies (each is its own entry)
        uint copies = 1;
        if (cat == 0 && WeaponAddDialog.Upgradeable(names, id))
        {
            using var dlg = new WeaponAddDialog(names, id, Consts.ZoomOf(this), Math.Max(1, DesSave.StorageMax - save.Storage.Count)) { Owner = this };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            id = dlg.Id; copies = dlg.Count;
        }
        var fresh = DesSave.NewItem(cat, id, 1);
        uint put = PutInBox(cat, id, DesSave.StackMax(cat, id, true) > 1 ? (uint)addCount.Value : copies, 0, CleanDur(fresh));
        addPick = null; addSearch.SetDisplay("");
        Finish(put > 0);
        // scroll to what was added and pick it (the last entry of it, where a stack grew or a new one went)
        if (put > 0 && save.Storage.LastOrDefault(x => x.Cat == cat && x.Id == id) is Item added && shownBox.IndexOf(added) is int at && at >= 0)
        { boxList.SelectItem(at); boxList.EnsureVisible(); UpdateTally(); }
        Say(put > 0 ? $"Added {names.Name(cat, id)}{(put > 1 ? " x" + put : "")} to the stockpile." : "The stockpile is full.", put > 0);
    }

    // Give all leaves out the keys and quest items (story progress, not loot), and never gives the items the game hides from its menus (the unused
    // "Kick Item" and the cut "Large ... Shard" materials). Both come from the game's item table (GameData).
    static bool GiveAllSkip(uint id) => GameData.KeyItems.Contains(id) || GameData.Hidden.Contains(id);

    // What Give all puts in: every version of every weapon (each upgrade path) at the highest level the editor allows it, every armor piece and
    // ring once, and 99 of each item and arrow or bolt (one of the one-of-a-kind items). Levels come from Names.Has, the same limits the level
    // buttons use, and a version has to be in the game's own weapon table (its durability) as well, so nothing is made past its real maximum.
    public static List<(uint Cat, uint Id, uint Count)> GiveAllList(Names names, uint? only = null) =>
        GiveAllEverything(names, false).Where(x => only == null || x.Cat == only).ToList();
    // keys: keys and quest items come too (one each; the hidden items never do)
    static List<(uint Cat, uint Id, uint Count)> GiveAllEverything(Names names, bool keys)
    {
        var list = new List<(uint, uint, uint)>();
        bool table = DesSave.MaxDurability(0, 10000) > 0;   // the durability table is there (it lists every weapon and armor row of the game)
        foreach (uint fam in names.BaseItems("weapons").Select(kv => kv.Key / 100).Distinct())
        {
            var best = new Dictionary<string, (uint Id, int Lv)>();
            for (uint off = 0; off < 100; off++)
            {
                uint id = fam * 100 + off;
                if (!names.Has(0, id) || DesSave.IsNoEquipment(0, id) || (table && DesSave.MaxDurability(0, id) == 0)) continue;
                var m = System.Text.RegularExpressions.Regex.Match(names.Name(0, id), @"^(.*?)\s*\+(\d+)$");
                string version = m.Success ? m.Groups[1].Value : names.Name(0, id).Trim();   // "Quality Dagger+5" -> "Quality Dagger"
                int lv = m.Success ? int.Parse(m.Groups[2].Value) : 0;
                if (!best.TryGetValue(version, out var b) || lv > b.Lv) best[version] = (id, lv);
            }
            foreach (var b in best.Values) list.Add((0u, b.Id, DesSave.IsAmmoId(0, b.Id) ? 99u : 1u));
        }
        foreach (var kv in names.BaseItems("armor"))
            if (!DesSave.IsNoEquipment(0x10000000, kv.Key) && kv.Key / 100000 <= 4 && (!table || DesSave.MaxDurability(0x10000000, kv.Key) > 0)
                && (!DesSave.HasWeights || DesSave.WeightOf(0x10000000, kv.Key) > 0))   // weightless armor is the NPCs' (the Roaming sets)
                list.Add((0x10000000u, kv.Key, 1u));
        foreach (var kv in names.BaseItems("accessories")) list.Add((0x20000000u, kv.Key, 1u));
        foreach (var kv in names.BaseItems("goods"))
            if (!GiveAllSkip(kv.Key) || (keys && !GameData.Hidden.Contains(kv.Key))) list.Add((0x40000000u, kv.Key, Math.Min(99u, DesSave.StackMax(0x40000000, kv.Key, true))));
        return list;
    }

    void GiveAll(bool keysOnly)
    {
        List<(uint Cat, uint Id, uint Count)> list; string what;
        if (keysOnly)
        {
            list = GiveAllEverything(names, true).Where(x => x.Cat == 0x40000000 && GameData.KeyItems.Contains(x.Id)).ToList();
            what = "one of every key and quest item";
        }
        else
        {
            var cats = GiveKinds.Where(k => GiveOpt(k.Key, true)).Select(k => k.Cat).ToHashSet();
            if (cats.Count == 0) { Say("Tick at least one kind in the Give all menu first.", false); return; }
            bool keys = !GiveOpt("nokeys", true);
            list = GiveAllEverything(names, keys).Where(x => cats.Contains(x.Cat)).ToList();
            var parts = new List<string>();
            if (cats.Contains(0)) parts.Add("every weapon in each of its versions (every upgrade path) at its highest level, and 99 of every arrow and bolt");
            if (cats.Contains(0x10000000)) parts.Add("every armor piece");
            if (cats.Contains(0x20000000)) parts.Add("every ring");
            if (cats.Contains(0x40000000)) parts.Add("99 of every item (just one of the one-of-a-kind items, like the Brass Telescope)" + (keys ? ", keys and quest items included" : "; keys and quest items are left out"));
            what = string.Join("; ", parts);
        }
        if (AskOnce.Once(this, "once.giveall", "Give all puts into the stockpile what the character doesn't have yet: " + what + ".\n\nNothing is written until you save, and Ctrl+Z takes it back.", "Give all", DarkMessageBoxIcon.Warning, DarkDialogButton.YesNo, DialogResult.Yes) != DialogResult.Yes) return;
        int added = 0, full = 0;
        foreach (var (cat, id, count) in list)
        {
            if (count > 1)
            {   // stacks are topped up to the count in the stockpile
                uint have = (uint)save.Storage.Where(x => x.Cat == cat && x.Id == id).Sum(x => (long)x.Count);
                if (have >= count) continue;
                uint put = PutInBox(cat, id, count - have, 0, new uint[] { 0, 0 });
                if (put > 0) added++; if (put < count - have) full++;
                continue;
            }
            if (save.HasAny(cat, id)) continue;   // already carried or stored
            if (PutInBox(cat, id, 1, 0, CleanDur(DesSave.NewItem(cat, id, 1))) > 0) added++; else full++;
        }
        Finish(added > 0);
        Say(added == 0 && full == 0 ? $"{save.Name} already has everything Give all hands out." :
            $"Added {added} {(added == 1 ? "thing" : "things")} to the stockpile." + (full > 0 ? $" It filled up: {full} didn't fit." : ""), added > 0);
    }

    // Rebuilds the lists once, then tells the main window; its Sync() calls while it catches up are skipped (raising), so the lists aren't rebuilt again.
    void Finish(bool changed)
    {
        if (changed) Changed = true;
        RefreshLists();
        if (!changed) return;
        raising = true;
        try { DataChanged?.Invoke(); }
        finally { raising = false; }
    }
}
