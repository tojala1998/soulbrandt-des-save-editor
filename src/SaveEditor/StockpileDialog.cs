using System.Drawing;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

// Stockpile Thomas: the storage box that sits in the Nexus. The character's items on the left, the box on the right; move things across, add to the box
// directly, or take things out of it. Everything is done to the character in memory: nothing is written until the main window saves.
public sealed class StockpileDialog : DarkForm
{
    readonly DesSave save;
    readonly Names names;
    readonly DarkListView invList = new() { MultiSelect = true, HorizontalScroll = false }, boxList = new() { MultiSelect = true, HorizontalScroll = false };
    readonly DarkTextBox invFilter = new(), boxFilter = new();
    readonly DarkLabel lblInv = new() { AutoSize = true }, lblBox = new() { AutoSize = true }, lblNote = new() { AutoSize = false };
    readonly DarkButton btnStore = new() { Text = "Store  →" }, btnTake = new() { Text = "←  Take" }, btnRemove = new() { Text = "Delete" }, btnDone = new() { Text = "Done" }, btnAdd = new() { Text = "Add" };
    readonly DarkNumericUpDown amount = new() { Minimum = 0, Maximum = 999, Width = 70, TextAlign = HorizontalAlignment.Right };
    readonly DarkNumericUpDown addCount = new() { Minimum = 1, Maximum = 99, Value = 1, Width = 70, TextAlign = HorizontalAlignment.Right };
    readonly DarkComboBox addCat = new() { Width = 110, DropDownHeight = 400 };
    readonly SearchBox addSearch = new();
    Entry addPick;
    List<Item> shownInv = new(), shownBox = new();
    public bool Changed { get; private set; }

    static bool IsNoEquipment(Item it) => (it.Cat == 0 && it.Id == 100300) || (it.Cat == 0x10000000 && (it.Id == 101700 || it.Id == 201700 || it.Id == 301500 || it.Id == 401500));
    static int CatOrder(uint cat) => cat switch { 0 => 0, 0x10000000 => 1, 0x20000000 => 2, _ => 3 };
    string CatLabel(uint cat) => DesSave.Cats.Where(c => c.Code == cat).Select(c => c.Label).DefaultIfEmpty("Other").First();
    string Label(Item it, bool box)
    {
        bool stack = DesSave.StackMax(it.Cat, it.Id, box) > 1;
        return $"{names.Name(it)}{(stack ? "  x" + it.Count : "")}   [{CatLabel(it.Cat)}]";
    }

    public StockpileDialog(DesSave save, Names names)
    {
        this.save = save; this.names = names;
        Text = "Stockpile Thomas  -  " + save.Name;
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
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

        Controls.Add(new DarkLabel { Text = "Add something to the stockpile directly", AutoSize = true, Location = new Point(14, 548), Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) });
        foreach (var c in DesSave.Cats) addCat.Items.Add(c.Label);
        addCat.Location = new Point(14, 580); Controls.Add(addCat);
        addSearch.SetBounds(146, 580, 520, 26); Controls.Add(addSearch);
        Controls.Add(new DarkLabel { Text = "Count", AutoSize = true, Location = new Point(684, 584) });
        addCount.Location = new Point(736, 578); Controls.Add(addCount);
        btnAdd.SetBounds(820, 576, 100, 32); Controls.Add(btnAdd);

        lblNote.SetBounds(14, 628, 800, 58); Controls.Add(lblNote);
        btnDone.SetBounds(926, 650, 100, 36); Controls.Add(btnDone);

        invFilter.TextChanged += (s, e) => RefreshLists(); boxFilter.TextChanged += (s, e) => RefreshLists();
        btnStore.Click += (s, e) => Store(); btnTake.Click += (s, e) => Take(); btnRemove.Click += (s, e) => Remove();
        btnAdd.Click += (s, e) => AddDirect();
        btnDone.Click += (s, e) => DialogResult = Changed ? DialogResult.OK : DialogResult.Cancel;
        CancelButton = btnDone;
        addCat.SelectedIndexChanged += (s, e) => FillAddList();
        addSearch.Picked += e => { addPick = e; var (cat, id) = ((uint, uint))e.Tag; uint max = DesSave.StackMax(cat, id, true); addCount.Maximum = Math.Max(1, max); addCount.Enabled = max > 1; if (addCount.Value > addCount.Maximum) addCount.Value = addCount.Maximum; };
        addCat.SelectedIndex = 3;
        FillAddList();
        RefreshLists();
        Say("The stockpile is Thomas's box in the Nexus. Pick things on one side and move them across; nothing is written until you save in the main window.", false);
    }

    void Say(string text, bool good) { lblNote.Text = text; lblNote.ForeColor = good ? Color.FromArgb(143, 184, 122) : Colors.LightText; }

    void FillAddList()
    {
        var c = DesSave.Cats[addCat.SelectedIndex < 0 ? 3 : addCat.SelectedIndex];
        addSearch.SetEntries(names.BaseItems(c.Key).Where(kv => !IsNoEquipment(new Item { Cat = c.Code, Id = kv.Key }) && (c.Code != 0x10000000 || kv.Key / 100000 <= 4))
            .Select(kv => new Entry(kv.Value, (c.Code, kv.Key))));
        addSearch.SetDisplay(""); addPick = null;
        addCount.Enabled = c.Code == 0x40000000; addCount.Maximum = 99;
    }

    IEnumerable<Item> Sorted(IEnumerable<Item> items, string filter) =>
        items.Where(i => filter.Length == 0 || names.Name(i).Contains(filter, StringComparison.OrdinalIgnoreCase))
             .OrderBy(i => CatOrder(i.Cat)).ThenBy(i => names.Name(i), StringComparer.OrdinalIgnoreCase);

    void RefreshLists()
    {
        var keepInv = SelectedOf(invList, shownInv); var keepBox = SelectedOf(boxList, shownBox);
        shownInv = Sorted(save.Items.Where(i => !IsNoEquipment(i)), invFilter.Text.Trim()).ToList();
        shownBox = Sorted(save.Storage, boxFilter.Text.Trim()).ToList();
        invList.Items.Clear(); boxList.Items.Clear();
        foreach (var it in shownInv)
        {
            bool eq = save.Equip.Contains(it);
            invList.Items.Add(new DarkListItem(Label(it, false) + (eq ? "   (equipped)" : "")) { TextColor = eq ? Color.FromArgb(226, 190, 110) : Colors.LightText });
        }
        foreach (var it in shownBox) boxList.Items.Add(new DarkListItem(Label(it, true)));
        var reInv = keepInv.Select(i => shownInv.IndexOf(i)).Where(i => i >= 0).ToList(); var reBox = keepBox.Select(i => shownBox.IndexOf(i)).Where(i => i >= 0).ToList();
        if (reInv.Count > 0) invList.SelectItems(reInv);   // (SelectItems fails on an empty list)
        if (reBox.Count > 0) boxList.SelectItems(reBox);
        bool w = DesSave.HasWeights; float b = save.Burden(); int max = save.MaxBurden;
        lblInv.Text = $"On {save.Name}  ({save.Items.Count(i => !IsNoEquipment(i))} items)" + (w ? $"   Item burden {b:0.0} / {max}" : "");
        lblInv.ForeColor = !w ? Colors.LightText : b > max ? Color.FromArgb(220, 100, 100) : b > max * 0.9 ? Color.FromArgb(226, 190, 110) : Colors.LightText;
        lblBox.Text = $"In Thomas's stockpile  ({save.Storage.Count} of {DesSave.StorageMax})" + (w ? $"   weighs {DesSave.StorageBurden(save.Storage):0.#}, no limit" : "");
    }

    static List<Item> SelectedOf(DarkListView lv, List<Item> shown) => lv.SelectedIndices.Where(i => i < shown.Count).Select(i => shown[i]).ToList();

    // Puts up to n of an item into the box (a new stack when the old one is full). Returns how many went in.
    uint PutInBox(uint cat, uint id, uint n, ushort misc1, uint[] dur)
    {
        uint max = DesSave.StackMax(cat, id, true), put = 0;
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

    static uint[] CleanDur(Item it)
    {
        if (it.Cat != 0 && it.Cat != 0x10000000) return new uint[] { 0, 0 };
        uint mx = DesSave.MaxDurability(it.Cat, it.Id);
        return mx > 0 && it.Dur[0] > mx ? new uint[] { mx, 0 } : new[] { it.Dur[0], it.Dur[1] };
    }

    void Store()
    {
        var sel = SelectedOf(invList, shownInv);
        if (sel.Count == 0) { Say("Pick something on the character first.", false); return; }
        int moved = 0, equipped = 0, full = 0;
        foreach (var it in sel)
        {
            if (save.Equip.Contains(it)) { equipped++; continue; }
            uint want = sel.Count == 1 && amount.Value > 0 && DesSave.StackMax(it.Cat, it.Id, true) > 1 ? Math.Min(it.Count, (uint)amount.Value) : it.Count;
            uint put = PutInBox(it.Cat, it.Id, want, it.Misc1, CleanDur(it));
            if (put < want) full++;
            if (put == 0) continue;
            moved++; it.Count -= put;
            if (it.Count == 0 || DesSave.StackMax(it.Cat, it.Id, false) == 1) save.Items.Remove(it);
        }
        Finish(moved > 0);
        Say($"Stored {moved} {(moved == 1 ? "thing" : "things")}." + (equipped > 0 ? $" {equipped} equipped {(equipped == 1 ? "item was" : "items were")} left alone: unequip first." : "") + (full > 0 ? " The stockpile or a stack is full: the rest stayed on the character." : ""), moved > 0);
    }

    void Take()
    {
        var sel = SelectedOf(boxList, shownBox);
        if (sel.Count == 0) { Say("Pick something in the stockpile first.", false); return; }
        int moved = 0, blocked = 0, heavy = 0;
        foreach (var s in sel)
        {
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
                got = 1; var ni = DesSave.NewItem(s.Cat, s.Id, 1); ni.Misc1 = s.Misc1; ni.Dur = CleanDur(s); save.Items.Add(ni);
            }
            if (got < want) blocked++;
            if (got == 0) continue;
            moved++; s.Count -= got; if (s.Count == 0 || maxChar == 1) save.Storage.Remove(s);
        }
        Finish(moved > 0);
        Say($"Took {moved} {(moved == 1 ? "thing" : "things")} out." + (blocked > 0 ? " Some stayed in the stockpile: the character already holds the most of that item (or has no room)." : "") + (heavy > 0 ? $" Some stayed in the stockpile: too heavy for the item burden limit ({save.MaxBurden}, from Vitality {save.Stats[0]})." : ""), moved > 0);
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

    void AddDirect()
    {
        if (addPick == null) { Say("Type in the box and pick an item from the list first.", false); return; }
        var (cat, id) = ((uint, uint))addPick.Tag;
        var fresh = DesSave.NewItem(cat, id, 1);
        uint put = PutInBox(cat, id, DesSave.StackMax(cat, id, true) > 1 ? (uint)addCount.Value : 1, 0, CleanDur(fresh));
        addPick = null; addSearch.SetDisplay("");
        Finish(put > 0);
        Say(put > 0 ? $"Added {names.Name(cat, id)}{(put > 1 ? " x" + put : "")} to the stockpile." : "The stockpile is full.", put > 0);
    }

    void Finish(bool changed) { if (changed) Changed = true; RefreshLists(); }
}
