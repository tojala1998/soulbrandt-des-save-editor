using System.Diagnostics;
using System.Drawing;
using System.Security.Cryptography;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

public class MainForm : DarkForm
{
    // ---- editable equipment slots (index into the file's 17 equipped-item slots). Layout follows the in-game screen.
    record Slot(int Index, string Label, uint Cat);
    static readonly Slot[] HandSlots = { new(1, "Rt Hand 1", 0), new(0, "Lt Hand 1", 0), new(2, "Rt Hand 2", 0), new(3, "Lt Hand 2", 0) };
    static readonly Slot[] RingSlots = { new(11, "Ring 1", 0x20000000), new(12, "Ring 2", 0x20000000) };
    static readonly Slot[] ArmorSlots = { new(6, "Head", 0x10000000), new(7, "Chest", 0x10000000), new(8, "Hands", 0x10000000), new(9, "Legs", 0x10000000) };
    static readonly Slot[] ToolSlots = { new(13, "Item 1", 0x40000000), new(14, "Item 2", 0x40000000), new(15, "Item 3", 0x40000000), new(16, "Item 4", 0x40000000) };
    const uint NoWeaponId = 100300; // the game's "No Equipment" weapon (empty hand)
    // Empty armor slots hold a real "No Equipment" armor record (not a blank slot); a blank slot makes the character invisible.
    static readonly Dictionary<int, uint> NoArmorId = new() { { 6, 101700 }, { 7, 201700 }, { 8, 301500 }, { 9, 401500 } };

    readonly string startupPath;
    Names names;
    DesSave save;
    string filePath;
    bool loading;

    readonly DarkLabel lblFile = new() { AutoSize = true };
    readonly DarkTextBox txtName = new() { MaxLength = 16, Font = new Font("Georgia", 13f, FontStyle.Bold), Width = 250 };
    readonly SearchBox clsBox = new();
    readonly DarkLabel lblGender = new() { AutoSize = true, ForeColor = Colors.DisabledText };
    readonly DarkLabel lblLevel = new() { AutoSize = true, Font = new Font("Georgia", 16f, FontStyle.Bold), ForeColor = Color.FromArgb(214, 178, 100) };
    readonly DarkNumericUpDown[] stat = new DarkNumericUpDown[8];
    readonly DarkLabel[] statBase = new DarkLabel[8];
    readonly DarkNumericUpDown souls = Num(0, 999999999, 0);
    readonly DarkNumericUpDown tendChar = Num(-200, 200, 1);
    readonly DarkNumericUpDown[] tendArea = new DarkNumericUpDown[7];
    readonly Dictionary<int, SearchBox> slotBox = new();
    readonly Dictionary<int, LevelStrip> slotLevel = new();
    readonly DarkListView invList = new();
    readonly DarkNumericUpDown invCount = Num(1, 99, 0);
    readonly DarkButton btnRemove = new() { Text = "Remove" };
    readonly LevelStrip invLevel = new();
    readonly DarkComboBox addCat = new() { Width = 110 };
    readonly SearchBox addSearch = new();
    readonly DarkNumericUpDown addCount = Num(1, 99, 0);
    readonly DarkButton btnAdd = new() { Text = "Add" };
    readonly DarkButton btnSave = new() { Text = "Save…", ButtonStyle = DarkButtonStyle.Normal };
    readonly DarkButton btnRevert = new() { Text = "Undo all changes" };
    readonly DarkButton btnOpen = new() { Text = "Open another file…" };
    readonly DarkLabel lblStatus = new() { AutoSize = true };
    readonly Panel body = new() { Dock = DockStyle.Fill, AutoScroll = true };
    readonly Panel bar = new() { Dock = DockStyle.Bottom, Height = 52 };
    Entry addPick;
    readonly DarkListView spellList = new();
    readonly SearchBox spellAdd = new();
    readonly DarkButton btnSpellAdd = new() { Text = "Add" };
    readonly DarkButton btnSpellRemove = new() { Text = "Remove" };
    readonly DarkNumericUpDown spellSlots = Num(0, 10, 0);
    readonly DarkNumericUpDown miracleSlots = Num(0, 10, 0);
    Entry spellPick;
    readonly DarkButton btnMemorize = new() { Text = "Memorize" };
    readonly DarkLabel lblSlotUse = new() { AutoSize = true, ForeColor = Colors.DisabledText };
    readonly DarkComboBox spellStatus = new() { Width = 120 };
    List<Spell> shownSpells = new();

    static DarkNumericUpDown Num(decimal min, decimal max, int dec) => new() { Minimum = min, Maximum = max, DecimalPlaces = dec, Width = 80, TextAlign = HorizontalAlignment.Right };

    public MainForm(string path)
    {
        startupPath = path;
        Text = "Soulbrandt Save Editor  -  Demon's Souls";
        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(1440, wa.Width - 40), Math.Min(916, wa.Height - 70));
        MinimumSize = new Size(700, 420);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        var namesPath = ExistingNamesPath();
        if (namesPath != null) InitNames(namesPath);   // otherwise the first-run setup below makes it from the user's game folder
    }

    void InitNames(string namesPath)
    {
        names = Names.Load(namesPath);
        names.LoadMaxLevels(Path.Combine(AppContext.BaseDirectory, "weapon-max-levels.json"));
        DesSave.SpellNamer = id => names.Table("spells").TryGetValue(id, out var n) ? n : "Spell " + id;
        BuildUi();
    }

    // names.json sits next to the program; if that folder can't be written to, in the user's app data.
    static string AppDataNames => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "names.json");
    static string ExistingNamesPath() => new[] { Path.Combine(AppContext.BaseDirectory, "names.json"), AppDataNames }.FirstOrDefault(File.Exists);
    static string NamesPathToWrite()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "names.json");
        try { using (File.Create(beside + ".test", 1, FileOptions.DeleteOnClose)) { } return beside; } catch (Exception) { return AppDataNames; }
    }

    // First run: the item names are read once from the user's own copy of the game. Soulbrandt's log says which folder it
    // runs from, so offer that first, and let the user point to a game folder (a PS3 dump) instead.
    bool SetupNames()
    {
        NamesBuilder.Found found = null;
        var auto = NamesBuilder.SoulbrandtGameFolders().Select(f => (Folder: f, Item: NamesBuilder.FindItemText(f))).FirstOrDefault(x => x.Item != null);
        string intro = "The editor needs a list of item names. It reads them once from your own copy of Demon's Souls; none are included with the program.";
        if (auto.Item != null)
        {
            if (Box(DarkMessageBoxIcon.Information, intro + "\n\nSoulbrandt runs the game from:\n" + auto.Folder + "\n\nRead the names from there? (No lets you pick another game folder.)", "Item names needed", DarkDialogButton.YesNo) == DialogResult.Yes) found = auto.Item;
        }
        else Box(DarkMessageBoxIcon.Information, intro + "\n\nNext, choose your Demon's Souls game folder: the one that contains PS3_GAME (the same folder Soulbrandt was set up from).", "Item names needed");
        while (found == null)
        {
            using var dlg = new FolderBrowserDialog { Description = "Choose your Demon's Souls game folder (the one that contains PS3_GAME)", UseDescriptionForTitle = true, ShowNewFolderButton = false };
            if (dlg.ShowDialog(this) != DialogResult.OK) return false;
            Cursor = Cursors.WaitCursor; found = NamesBuilder.FindItemText(dlg.SelectedPath); Cursor = Cursors.Default;
            if (found == null && Box(DarkMessageBoxIcon.Warning, "I couldn't find the item text in that folder. It should have PS3_GAME\\USRDIR\\msg\\...\\item.msgbnd inside. Try another folder?", "Not found", DarkDialogButton.YesNo) != DialogResult.Yes) return false;
        }
        try
        {
            var tables = NamesBuilder.Read(found.File);
            var outPath = NamesPathToWrite();
            NamesBuilder.Write(tables, outPath);
            InitNames(outPath);
            Box(DarkMessageBoxIcon.Information, $"Done. The item names ({tables.Values.Sum(v => v.Count):N0} entries, from {found.Language}) were saved to:\n{outPath}\n\nYou won't be asked again. Next, choose a character file to edit.", "Item names ready");
            return true;
        }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Couldn't read the item names: " + ex.Message, "Item names"); return false; }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (names == null && !SetupNames()) { Close(); return; }
        if (!(startupPath != null && TryOpen(startupPath)) && !PromptOpen()) Close();
    }

    DialogResult Box(DarkMessageBoxIcon icon, string message, string caption, DarkDialogButton buttons = DarkDialogButton.Ok)
    {
        using var d = new DarkMessageBox(message, caption, icon, buttons) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = 480 };
        return d.ShowDialog(this);
    }

    // ------------------------------------------------------------------ layout
    DarkSectionPanel Col(string header, int x, int w, int h) { var p = new DarkSectionPanel { SectionHeader = header, Location = new Point(x, 84), Size = new Size(w, 770) }; body.Controls.Add(p); return p; }
    static T At<T>(T c, int x, int y, int w = 0, int h = 0) where T : Control { c.Location = new Point(x, y); if (w > 0) c.Width = w; if (h > 0) c.Height = h; return c; }

    void BuildUi()
    {
        body.Controls.Add(At(new DarkLabel { Text = "Name", AutoSize = true, ForeColor = Colors.DisabledText }, 14, 6));
        body.Controls.Add(At(txtName, 14, 22));
        txtName.TextChanged += (s, e) => { if (loading || save == null) return; save.Name = txtName.Text; UpdateStatus(); };
        body.Controls.Add(At(new DarkLabel { Text = "Starting class", AutoSize = true, ForeColor = Colors.DisabledText }, 290, 6));
        body.Controls.Add(At(clsBox, 290, 22, 180));
        clsBox.SetEntries(DesSave.Classes.Select((c, i) => new Entry(c.Name, i)));
        clsBox.Picked += e => { if (loading || save == null) return; save.Cls = (int)e.Tag; UpdateAll(); };
        body.Controls.Add(At(lblGender, 490, 28));
        body.Controls.Add(At(lblFile, 16, 52));
        lblFile.ForeColor = Colors.DisabledText;
        body.Controls.Add(At(btnOpen, 1240, 14, 170, 28));
        btnOpen.Click += (s, e) => { if (ConfirmDiscard()) PromptOpen(); };

        // ---- column 1: stats
        var c1 = Col("CHARACTER", 12, 330, 760);
        c1.Controls.Add(At(new DarkLabel { Text = "Soul Level", AutoSize = true, Font = new Font("Segoe UI", 11f) }, 14, 42));
        c1.Controls.Add(At(lblLevel, 270, 36));
        c1.Controls.Add(At(new DarkLabel { Text = "Base", AutoSize = true, ForeColor = Colors.DisabledText }, 168, 76));
        c1.Controls.Add(At(new DarkLabel { Text = "Current", AutoSize = true, ForeColor = Colors.DisabledText }, 238, 76));
        for (int i = 0; i < 8; i++)
        {
            int y = 100 + i * 36;
            c1.Controls.Add(At(new DarkLabel { Text = DesSave.StatNames[i], AutoSize = true, Font = new Font("Segoe UI", 10.5f) }, 14, y + 3));
            statBase[i] = At(new DarkLabel { AutoSize = true, ForeColor = Colors.DisabledText }, 178, y + 4);
            stat[i] = At(Num(1, 99, 0), 232, y, 70);
            int k = i;
            stat[i].ValueChanged += (s, e) => { if (loading) return; save.Stats[k] = (int)stat[k].Value; UpdateAll(); };
            c1.Controls.Add(statBase[i]); c1.Controls.Add(stat[i]);
        }
        c1.Controls.Add(At(new DarkLabel { Text = "Souls held", AutoSize = true, Font = new Font("Segoe UI", 10.5f) }, 14, 410));
        c1.Controls.Add(At(souls, 190, 406, 112));
        souls.ValueChanged += (s, e) => { if (loading) return; save.Souls = (uint)souls.Value; UpdateStatus(); };
        c1.Controls.Add(At(new DarkLabel { Text = "CHARACTER TENDENCY", AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, 452));
        c1.Controls.Add(At(tendChar, 190, 448, 112));
        tendChar.ValueChanged += (s, e) => { if (loading) return; save.TendChar = (float)tendChar.Value; UpdateStatus(); };
        c1.Controls.Add(At(new DarkLabel { Text = "WORLD TENDENCY", AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, 494));
        for (int i = 0; i < 6; i++)
        {
            int k = i, y = 520 + i * 32;
            tendArea[i] = At(Num(-200, 200, 1), 190, y, 112);
            c1.Controls.Add(At(new DarkLabel { Text = DesSave.TendNames[i], AutoSize = true }, 14, y + 4));
            c1.Controls.Add(tendArea[i]);
            tendArea[i].ValueChanged += (s, e) => { if (loading) return; save.TendAreas[k] = (float)tendArea[k].Value; UpdateStatus(); };
        }
        c1.Controls.Add(At(new DarkLabel { Text = "Positive = white, negative = black. Slot-to-world names come from the reference editor's offsets.", AutoSize = false, Size = new Size(300, 40), ForeColor = Colors.DisabledText, Font = new Font("Segoe UI", 8.5f) }, 14, 716));

        // ---- column 2: hands + rings
        var c2 = Col("WEAPONS AND RINGS", 350, 430, 760);
        int yy = 40;
        foreach (var s in HandSlots)
        {
            c2.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, yy));
            AddSlotBox(c2, s, 14, yy + 20, 390);
            var strip = At(new LevelStrip(), 14, yy + 50, 390);
            slotLevel[s.Index] = strip; c2.Controls.Add(strip);
            int idx = s.Index;
            strip.Changed += () => { RefreshSlotDisplay(idx); RefreshInventory(); UpdateStatus(); };
            yy += 122;
            if (s.Index == 1) { }
        }
        foreach (var s in RingSlots)
        {
            c2.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, yy));
            AddSlotBox(c2, s, 14, yy + 20, 390);
            yy += 62;
        }

        // ---- column 3: armor + quick items
        var c3 = Col("ARMOR AND ITEMS", 788, 300, 760);
        yy = 40;
        foreach (var s in ArmorSlots) { c3.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, yy)); AddSlotBox(c3, s, 14, yy + 20, 270); yy += 62; }
        yy += 12;
        foreach (var s in ToolSlots) { c3.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, yy)); AddSlotBox(c3, s, 14, yy + 20, 270); yy += 62; }

        // ---- spells (bottom of column 3)
        c3.Controls.Add(At(new DarkLabel { Text = "SPELLS AND MIRACLES (learned)", AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, 552));
        c3.Controls.Add(At(spellList, 14, 574, 270, 66));
        c3.Controls.Add(At(spellAdd, 14, 646, 190));
        c3.Controls.Add(At(btnSpellAdd, 210, 644, 74, 28));
        c3.Controls.Add(At(new DarkLabel { Text = "Status", AutoSize = true }, 14, 683));
        foreach (var n in Spell.StatusNames) spellStatus.Items.Add(n);
        c3.Controls.Add(At(spellStatus, 64, 678));
        c3.Controls.Add(At(btnSpellRemove, 194, 678, 90, 26));
        c3.Controls.Add(At(btnMemorize, 14, 710, 100, 26));
        c3.Controls.Add(At(lblSlotUse, 122, 715));
        c3.Controls.Add(At(new DarkLabel { Text = "Magic slots", AutoSize = true }, 14, 747));
        c3.Controls.Add(At(spellSlots, 94, 742, 56));
        c3.Controls.Add(At(new DarkLabel { Text = "Miracle slots", AutoSize = true }, 158, 747));
        c3.Controls.Add(At(miracleSlots, 236, 742, 48));
        btnMemorize.Click += (s, e) => ToggleMemorize();
        spellStatus.SelectedIndexChanged += (s, e) =>
        {
            if (loading) return; var sp = SelectedSpell();
            if (sp != null && spellStatus.SelectedIndex >= 0) { sp.Status = (uint)spellStatus.SelectedIndex; RefreshSpells(sp); UpdateStatus(); }
        };
        spellSlots.ValueChanged += (s, e) => { if (loading) return; save.SpellSlots = (uint)spellSlots.Value; RefreshSpells(SelectedSpell()); UpdateStatus(); };
        miracleSlots.ValueChanged += (s, e) => { if (loading) return; save.MiracleSlots = (uint)miracleSlots.Value; RefreshSpells(SelectedSpell()); UpdateStatus(); };
        spellAdd.SetEntries(names.Table("spells").Where(kv => kv.Key >= 1000).OrderBy(kv => kv.Key).Select(kv => new Entry(kv.Value, kv.Key)));
        spellAdd.Picked += e => spellPick = e;
        btnSpellAdd.Click += (s, e) => AddSpell();
        btnSpellRemove.Click += (s, e) => { var sp = SelectedSpell(); if (sp != null) { save.Spells.Remove(sp); save.MemMagic.Remove(sp.Id); save.MemMiracle.Remove(sp.Id); RefreshSpells(); UpdateStatus(); } };
        spellList.SelectedIndicesChanged += (s, e) => OnSpellSelect();

        // ---- column 4: inventory
        var c4 = Col("INVENTORY", 1096, 332, 760);
        c4.Controls.Add(At(invList, 12, 36, 304, 330));
        invList.SelectedIndicesChanged += (s, e) => OnInvSelect();
        c4.Controls.Add(At(new DarkLabel { Text = "Stack", AutoSize = true }, 14, 380));
        c4.Controls.Add(At(invCount, 60, 376, 70));
        invCount.ValueChanged += (s, e) => { if (loading) return; var it = SelectedItem(); if (it != null) { it.Count = (uint)invCount.Value; RefreshInventory(keepSel: true); UpdateStatus(); } };
        c4.Controls.Add(At(btnRemove, 200, 374, 112, 28));
        btnRemove.Click += (s, e) => { var it = SelectedItem(); if (it != null && !save.Equip.Contains(it)) { save.Items.Remove(it); RefreshInventory(); UpdateStatus(); } };
        c4.Controls.Add(At(invLevel, 12, 410, 304));
        invLevel.Changed += () => { RefreshInventory(keepSel: true); RefreshAllSlotDisplays(); UpdateStatus(); };
        c4.Controls.Add(At(new DarkLabel { Text = "ADD AN ITEM", AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, 490));
        foreach (var c in DesSave.Cats) addCat.Items.Add(c.Label);
        addCat.SelectedIndex = 3;
        c4.Controls.Add(At(addCat, 14, 518));
        addCat.SelectedIndexChanged += (s, e) => FillAddList();
        c4.Controls.Add(At(addSearch, 14, 552, 300));
        addSearch.Picked += e => addPick = e;
        c4.Controls.Add(At(new DarkLabel { Text = "Count", AutoSize = true }, 14, 592));
        c4.Controls.Add(At(addCount, 66, 588, 70));
        c4.Controls.Add(At(btnAdd, 200, 586, 112, 28));
        btnAdd.Click += (s, e) => AddItem();
        c4.Controls.Add(At(new DarkLabel { Text = "Weapons are added at +0; use the level buttons after adding.", AutoSize = false, Size = new Size(300, 50), ForeColor = Colors.DisabledText, Font = new Font("Segoe UI", 8.5f) }, 14, 626));

        // ---- bottom bar
        bar.Controls.Add(At(btnSave, 12, 9, 170, 34));
        bar.Controls.Add(At(btnRevert, 192, 9, 160, 34));
        bar.Controls.Add(At(lblStatus, 370, 18));
        Controls.Add(body); Controls.Add(bar); body.BringToFront();
        btnSave.Click += (s, e) => DoSave();
        btnRevert.Click += (s, e) => { if (save != null && Box(DarkMessageBoxIcon.Warning, "Throw away every change you've made since opening the file?", "Undo all changes", DarkDialogButton.YesNo) == DialogResult.Yes) Bind(DesSave.Parse(save.Orig)); };
        btnAdd.Enabled = false;
        addSearch.SetDisplay("");
        FillAddList();
        SetEnabled(false);
    }

    void AddSlotBox(Control parent, Slot s, int x, int y, int w)
    {
        var sb = At(new SearchBox(), x, y, w);
        slotBox[s.Index] = sb; parent.Controls.Add(sb);
        string key = Names.KeyFor(s.Cat);
        var list = new List<Entry> { new("(none)", null) };
        list.AddRange(names.BaseItems(key).Select(kv => new Entry(kv.Value, (s.Cat, kv.Key))));
        sb.SetEntries(list);
        sb.Picked += e => PickForSlot(s, e);
    }

    void SetEnabled(bool on) { foreach (Control c in body.Controls.Cast<Control>().Concat(bar.Controls.Cast<Control>())) if (c != btnOpen && c != lblFile) c.Enabled = on; }

    // ------------------------------------------------------------------ opening
    bool PromptOpen()
    {
        while (true)
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Open a character file (e.g. 202USER.DAT)", Filter = "Demon's Souls character (*USER.DAT)|*USER.DAT|All files|*.*",
                InitialDirectory = DefaultFolder()
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return save != null;
            if (TryOpen(dlg.FileName)) return true;
        }
    }

    static string DefaultFolder()
    {
        var p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt", "gamedata", "dev_hdd0", "home", "00000001", "savedata");
        return Directory.Exists(p) ? p : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    }

    bool TryOpen(string path)
    {
        try
        {
            var m = DesSave.Parse(File.ReadAllBytes(path));
            filePath = path; Bind(m); return true;
        }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, ex.Message, "Can't open that file"); return false; }
    }

    bool ConfirmDiscard()
    {
        if (save == null || save.Changes(names.Name).Count == 0) return true;
        return Box(DarkMessageBoxIcon.Warning, "You have unsaved changes. Discard them?", "Unsaved changes", DarkDialogButton.YesNo) == DialogResult.Yes;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (save != null && e.CloseReason == CloseReason.UserClosing && !ConfirmDiscard()) e.Cancel = true;
        base.OnFormClosing(e);
    }

    // ------------------------------------------------------------------ model <-> UI
    void Bind(DesSave m)
    {
        loading = true; save = m; SetEnabled(true);
        txtName.Text = m.Name; clsBox.SetDisplay(m.ClassName); lblGender.Text = m.Body == 0 ? "female" : "male";
        lblFile.Text = filePath + "   (stage " + m.World + ")";
        var o = DesSave.Parse(m.Orig);
        for (int i = 0; i < 8; i++) { statBase[i].Text = o.Stats[i].ToString(); stat[i].Value = Math.Clamp(m.Stats[i], 1, 99); }
        souls.Value = Math.Min(m.Souls, 999999999u);
        tendChar.Value = Math.Clamp((decimal)m.TendChar, -200, 200);
        for (int i = 0; i < 6; i++) tendArea[i].Value = Math.Clamp((decimal)m.TendAreas[i], -200, 200);
        spellSlots.Value = Math.Min(m.SpellSlots, 10u); miracleSlots.Value = Math.Min(m.MiracleSlots, 10u);
        loading = false;
        RefreshAllSlotDisplays(); RefreshInventory(); RefreshSpells(); UpdateAll();
    }

    void UpdateAll() { lblLevel.Text = save.Level.ToString(); UpdateStatus(); }

    void UpdateStatus()
    {
        int n = save.Changes(names.Name).Count;
        lblStatus.Text = n == 0 ? "No changes" : n + " change" + (n > 1 ? "s" : "") + " not saved";
        lblStatus.ForeColor = n == 0 ? Colors.DisabledText : Color.FromArgb(214, 178, 100);
    }

    void RefreshAllSlotDisplays() { foreach (var i in slotBox.Keys.ToList()) RefreshSlotDisplay(i); }

    void RefreshSlotDisplay(int idx)
    {
        var it = save.Equip[idx];
        slotBox[idx].SetDisplay(it == null ? "(none)" : names.Name(it));
        if (slotLevel.TryGetValue(idx, out var strip)) strip.Bind(it != null && it.Id != NoWeaponId ? it : null, names);
    }

    void PickForSlot(Slot s, Entry e)
    {
        if (loading) return;
        Item item = null;
        if (e.Tag == null) // (none)
        {
            if (s.Cat == 0) item = FindOrAdd(0, NoWeaponId);
            else if (NoArmorId.TryGetValue(s.Index, out var na)) item = FindOrAdd(0x10000000, na);
        }
        else { var (cat, id) = ((uint, uint))e.Tag; item = FindOrAdd(cat, id); }
        save.Equip[s.Index] = item;
        RefreshSlotDisplay(s.Index); RefreshInventory(); UpdateStatus();
    }

    // The slot should point at an inventory record: reuse one with the same item, else create it.
    Item FindOrAdd(uint cat, uint id)
    {
        var it = save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id);
        if (it != null) return it;
        it = DesSave.NewItem(cat, id, 1);
        save.Items.Add(it);
        return it;
    }

    // ------------------------------------------------------------------ inventory
    List<Item> shownItems = new();

    void RefreshInventory(bool keepSel = false)
    {
        var sel = keepSel ? SelectedItem() : null;
        loading = true;
        invList.Items.Clear(); shownItems = save.Items.ToList();
        foreach (var it in shownItems)
        {
            string cat = DesSave.Cats.Where(c => c.Code == it.Cat).Select(c => c.Label).DefaultIfEmpty("Other").First();
            bool eq = save.Equip.Contains(it);
            invList.Items.Add(new DarkListItem($"{names.Name(it)}{(it.Cat == 0x40000000 ? "  x" + it.Count : "")}   [{cat}]{(eq ? "  equipped" : "")}"));
        }
        loading = false;
        if (sel != null && shownItems.Contains(sel)) { loading = true; invList.SelectItem(shownItems.IndexOf(sel)); loading = false; }
        OnInvSelect();
    }

    Item SelectedItem() => invList.SelectedIndices.Count > 0 && invList.SelectedIndices[0] < shownItems.Count ? shownItems[invList.SelectedIndices[0]] : null;

    void OnInvSelect()
    {
        if (loading && false) return;
        var it = SelectedItem();
        bool was = loading; loading = true;
        invCount.Enabled = it != null && it.Cat == 0x40000000;
        invCount.Value = it != null && it.Cat == 0x40000000 ? Math.Clamp(it.Count, 1, 99) : 1;
        btnRemove.Enabled = it != null && !save.Equip.Contains(it);
        invLevel.Bind(it != null && it.Cat == 0 && it.Id != NoWeaponId ? it : null, names);
        loading = was;
    }

    void FillAddList()
    {
        int ci = addCat.SelectedIndex < 0 ? 3 : addCat.SelectedIndex;
        var c = DesSave.Cats[ci];
        addSearch.SetEntries(names.BaseItems(c.Key).Select(kv => new Entry(kv.Value, (c.Code, kv.Key))));
        addSearch.SetDisplay(""); addPick = null; btnAdd.Enabled = true;
        addCount.Enabled = c.Code == 0x40000000;
    }

    void AddItem()
    {
        if (addPick == null) { Box(DarkMessageBoxIcon.Information, "Type in the box and pick an item from the list first.", "Add an item"); return; }
        var (cat, id) = ((uint, uint))addPick.Tag;
        uint count = cat == 0x40000000 ? (uint)addCount.Value : 1;
        Item it;
        if (cat == 0x40000000 && save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id) is Item ex) { ex.Count = Math.Min(99, ex.Count + count); it = ex; }
        else { it = DesSave.NewItem(cat, id, count); save.Items.Add(it); }
        addPick = null; addSearch.SetDisplay("");
        RefreshInventory();
        loading = true; invList.SelectItem(save.Items.IndexOf(it)); loading = false; OnInvSelect();
        UpdateStatus();
    }

    // ------------------------------------------------------------------ spells
    bool IsMem(uint id) => save.MemMagic.Contains(id) || save.MemMiracle.Contains(id);

    void ToggleMemorize()
    {
        var sp = SelectedSpell(); if (sp == null) return;
        bool mir = sp.Id >= 2000; var list = mir ? save.MemMiracle : save.MemMagic;
        if (list.Contains(sp.Id)) list.Remove(sp.Id);
        else
        {
            int room = (int)save.SlotsTotal(mir) - save.SlotsUsed(mir);
            if (DesSave.CostOf(sp.Id) > room) { Box(DarkMessageBoxIcon.Information, $"{names.Table("spells")[sp.Id]} needs {DesSave.CostOf(sp.Id)} slot(s) and only {Math.Max(room, 0)} are free. Raise the slot count or forget another spell first.", "Memorize"); return; }
            if (list.Count >= (mir ? DesSave.MemMiracleMax : DesSave.MemMagicMax)) { Box(DarkMessageBoxIcon.Information, "All memory entries are in use.", "Memorize"); return; }
            list.Add(sp.Id);
        }
        RefreshSpells(sp); UpdateStatus();
    }

    Spell SelectedSpell() => spellList.SelectedIndices.Count > 0 && spellList.SelectedIndices[0] < shownSpells.Count ? shownSpells[spellList.SelectedIndices[0]] : null;

    void RefreshSpells(Spell keep = null)
    {
        bool was = loading; loading = true;
        spellList.Items.Clear(); shownSpells = save.Spells.ToList();
        foreach (var s in shownSpells) spellList.Items.Add(new DarkListItem((names.Table("spells").TryGetValue(s.Id, out var n) ? n : "Spell " + s.Id) + "  [" + Spell.StatusNames[Math.Min(s.Status, 3u)] + "]" + (IsMem(s.Id) ? "  MEMORIZED" : "")));
        if (keep != null && shownSpells.Contains(keep)) spellList.SelectItem(shownSpells.IndexOf(keep));
        loading = was;
        OnSpellSelect();
    }

    void OnSpellSelect()
    {
        var sp = SelectedSpell(); bool was = loading; loading = true;
        btnSpellRemove.Enabled = sp != null; spellStatus.Enabled = sp != null;
        btnMemorize.Enabled = sp != null; btnMemorize.Text = sp != null && IsMem(sp.Id) ? "Forget" : "Memorize";
        lblSlotUse.Text = $"magic {save.SlotsUsed(false)}/{save.SpellSlots}   miracle {save.SlotsUsed(true)}/{save.MiracleSlots}" + (sp != null ? $"   (costs {DesSave.CostOf(sp.Id)})" : "");
        spellStatus.SelectedIndex = sp == null ? -1 : (int)Math.Min(sp.Status, 3u);
        loading = was;
    }

    void AddSpell()
    {
        if (spellPick == null) { Box(DarkMessageBoxIcon.Information, "Type in the box and pick a spell from the list first.", "Add a spell"); return; }
        uint id = (uint)spellPick.Tag;
        spellPick = null; spellAdd.SetDisplay("");
        if (save.Spells.Any(x => x.Id == id)) { Box(DarkMessageBoxIcon.Information, "That spell is already learned.", "Add a spell"); return; }
        if (save.Spells.Count >= DesSave.SpellMax) { Box(DarkMessageBoxIcon.Warning, "The spell list is full.", "Add a spell"); return; }
        save.Spells.Add(new Spell { Id = id, Status = 3, Sort = DesSave.SortKey.TryGetValue(id, out var k) ? k : 99, IsNew = true });
        RefreshSpells(); UpdateStatus();
    }

    // ------------------------------------------------------------------ save
    void DoSave()
    {
        var changes = save.Changes(names.Name);
        if (changes.Count == 0) { Box(DarkMessageBoxIcon.Information, "Nothing has changed.", "Save"); return; }
        if (filePath.Contains("Soulbrandt", StringComparison.OrdinalIgnoreCase) && Process.GetProcessesByName("Soulbrandt").Length > 0)
        {
            Box(DarkMessageBoxIcon.Error, "Soulbrandt is running. Close the game first, or it can overwrite your edit.", "Game is open"); return;
        }
        byte[] outBytes;
        try { outBytes = save.Serialize(); DesSave.Parse(outBytes); }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Can't build the file: " + ex.Message, "Save"); return; }

        string backupDir = Path.Combine(AppContext.BaseDirectory, "Backups");
        string shown = string.Join("\n", changes.Take(8)) + (changes.Count > 8 ? $"\n...and {changes.Count - 8} more" : "");
        var ask = Box(DarkMessageBoxIcon.Warning, 
            $"Overwrite this file?\n{filePath}\n\n{shown}\n\nA dated copy of the current file goes into:\n{backupDir}", "Confirm save", DarkDialogButton.YesNo);
        if (ask != DialogResult.Yes) return;

        try
        {
            Directory.CreateDirectory(backupDir);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
            string backup = Path.Combine(backupDir, $"{Path.GetFileNameWithoutExtension(filePath)}_{stamp}{Path.GetExtension(filePath)}");
            File.Copy(filePath, backup, overwrite: false);
            if (!SHA256.HashData(File.ReadAllBytes(backup)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(filePath)))) throw new IOException("The backup doesn't match the original, so nothing was changed.");
            string tmp = filePath + ".editor-tmp";
            File.WriteAllBytes(tmp, outBytes);
            File.Move(tmp, filePath, overwrite: true);
            if (!File.ReadAllBytes(filePath).SequenceEqual(outBytes)) throw new IOException("The saved file doesn't match what was written. Restore from: " + backup);
            Bind(DesSave.Parse(outBytes));
            lblStatus.Text = "Saved. Backup: " + Path.GetFileName(backup);
            lblStatus.ForeColor = Color.FromArgb(143, 184, 122);
        }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Save failed: " + ex.Message, "Save"); }
    }
}
