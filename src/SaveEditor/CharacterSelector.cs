using System.Drawing;
using System.Drawing.Drawing2D;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

// The first window. It manages one slot set at a time: a save folder and the four slots of the game's character select it holds (Soulbrandt's
// normal saves, its co-op saves, or a folder the user chose). Each slot is a card: double-click a character to edit it. A character can be moved
// to another slot, put on the game's select screen when its files are there but the game's slot list doesn't have it, stored away in the
// editor's own storage to free its slot, and a character from anywhere else (a PS3 save, a file, the storage) can be imported into an empty slot.
public sealed class CharacterSelector : ZoomForm
{
    protected override string WindowKey => "selector";
    // Until it is given a size of its own: half the width of the Stockpile Thomas window at the main window's zoom. No maximize button.
    protected override double SizeFactor => 0.5 * 1040 / 560;
    readonly List<(string Dir, bool Coop)> sets = new();
    readonly DarkComboBox setBox = new() { DropDownHeight = 240 };
    readonly List<CharCard> cards = new();
    readonly Panel host = new() { AutoScroll = true };
    readonly DarkButton btnOpen = new() { Text = "Edit", Enabled = false };
    readonly DarkButton btnUp = new() { Text = "Move up" }, btnDown = new() { Text = "Move down" };
    readonly DarkButton btnImport = new() { Text = "Import a save here…" }, btnStore = new() { Text = "Store…" }, btnDelete = new() { Text = "Delete…" };
    readonly DarkButton btnCancel = new() { Text = "Quit" };
    const string ChooseItem = "Choose another folder…";   // the dropdown's last entry: picks a folder and adds it as a slot set
    int shownSet = -1;                                     // the slot set on show (the dropdown goes back to it when choosing is cancelled)
    readonly DarkLabel note = new() { AutoSize = false };
    readonly ToolTip tip = new() { InitialDelay = 500, AutoPopDelay = 12000 };
    int cardsHeight;
    SlotTable table;
    List<CharacterSave> chars = new();
    public CharacterSave Chosen { get; private set; }
    public bool Reload { get; private set; }   // the folder was changed: the selector is made again

    const int ListH = 4 * 96 + 4;

    public CharacterSelector(string extraFolder = null)
    {
        Text = "Soulbrandt Save Editor  -  Choose a character";
        Font = new Font("Segoe UI", 9.5f);
        MinimizeBox = true; MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.Sizable;   // any shape, the contents scale to fit and stay centred (see ZoomForm); no maximize button
        ClientSize = new Size(560, 84 + ListH + 3 * 44 + 76);
        Controls.Add(new DarkLabel { Text = "Choose a character", AutoSize = true, Font = new Font("Segoe UI", 14f), Location = new Point(16, 12) });
        Controls.Add(new DarkLabel { Text = "Slots in", AutoSize = true, ForeColor = Colors.DisabledText, Location = new Point(18, 51) });
        setBox.SetBounds(80, 46, 464, 28); Controls.Add(setBox);
        host.SetBounds(16, 84, 528, ListH); host.BackColor = Colors.GreyBackground; Controls.Add(host);

        int by = 84 + ListH + 12;
        btnOpen.SetBounds(16, by, 166, 34); btnUp.SetBounds(190, by, 120, 34); btnDown.SetBounds(318, by, 118, 34); btnCancel.SetBounds(444, by, 100, 34);
        btnImport.SetBounds(16, by + 44, 166, 34); btnStore.SetBounds(190, by + 44, 120, 34); btnDelete.SetBounds(318, by + 44, 118, 34);
        note.SetBounds(16, by + 88, 528, 60); note.ForeColor = Colors.DisabledText;
        foreach (var b in new Control[] { btnOpen, btnUp, btnDown, btnImport, btnStore, btnCancel, btnDelete, note }) Controls.Add(b);
        tip.SetToolTip(btnDelete, "Delete this slot's character (for example one imported by mistake). The whole folder is backed up first, so it can be put back from the Backups folder.");
        tip.SetToolTip(btnImport, "Copy a character from somewhere else (a PS3 save, a file, or the editor's storage) into this slot");
        tip.SetToolTip(btnStore, "Take this character out of its slot and keep it in the editor's storage, so the slot is free. It can be imported again any time.");

        // The slot sets: Soulbrandt's save folders, and the folder chosen by hand (or given on the command line) if there is one.
        sets.AddRange(SaveLibrary.GameFolders());
        string custom = extraFolder ?? EditorSettings.SaveFolder;
        if (custom != null && Directory.Exists(custom))
        {
            custom = Path.GetFullPath(custom);
            if (!sets.Any(s => Same(s.Dir, custom))) sets.Add((custom, custom.Contains("savedata-coop", StringComparison.OrdinalIgnoreCase)));
        }
        foreach (var s in sets) setBox.Items.Add(SetLabel(s));
        setBox.Items.Add(ChooseItem);
        setBox.SelectedIndexChanged += (s, e) =>
        {
            int i = setBox.SelectedIndex;
            if (i == sets.Count) { ChooseFolder(); return; }
            if (i < 0 || i == shownSet) return;
            shownSet = i; EditorSettings.Set("slotset", sets[i].Dir); Fill();
        };
        btnOpen.Click += (s, e) => Open();
        btnUp.Click += (s, e) => MoveSlot(-1);
        btnDown.Click += (s, e) => MoveSlot(1);
        btnImport.Click += (s, e) => Import();
        btnStore.Click += (s, e) => StoreAway();
        btnDelete.Click += (s, e) => DeleteChar();
        btnCancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
        AcceptButton = btnOpen;   // no CancelButton: Esc doesn't close the character select
        host.Resize += (s, e) => LayoutCards();

        if (sets.Count == 0) { Say("No save folders were found: start the game once and make a character, or pick \"" + ChooseItem + "\" above for a folder that holds character files (USER.DAT, 02USER.DAT …)."); UpdateButtons(); return; }
        int start = extraFolder != null ? sets.FindIndex(s => Same(s.Dir, Path.GetFullPath(extraFolder)))
            : EditorSettings.Get("slotset") is string last ? sets.FindIndex(s => Same(s.Dir, last)) : -1;
        setBox.SelectedIndex = Math.Max(0, start);
    }

    static bool Same(string a, string b) => string.Equals(a?.TrimEnd('\\'), b?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    static string SetLabel((string Dir, bool Coop) s)
    {
        bool game = SaveLibrary.GameFolders().Any(g => Same(g.Dir, s.Dir));
        string kind = game ? (s.Coop ? "Soulbrandt co-op saves" : "Soulbrandt saves") : "Folder";
        return $"{kind}   ({(s.Dir.Length > 50 ? "…" + s.Dir.Substring(s.Dir.Length - 49) : s.Dir)})";
    }
    string Dir => shownSet < 0 ? null : sets[shownSet].Dir;
    bool Coop => shownSet >= 0 && sets[shownSet].Coop;
    void Say(string text, bool good = false) { note.Text = text; note.ForeColor = good ? Color.FromArgb(143, 184, 122) : Colors.DisabledText; }

    // The four slots of the chosen folder as cards (an empty slot is a card too), then any character whose file names aren't a slot's.
    void Fill(int select = -1)
    {
        int keep = select >= 0 ? select : picked?.Slot ?? 0;
        foreach (var c in cards) { host.Controls.Remove(c); c.Dispose(); }
        cards.Clear(); picked = null;
        table = Dir == null ? null : SlotTable.Load(Dir);
        chars = Dir == null ? new() : SaveLibrary.InFolder(Dir, Coop);
        var shown = new List<(int Slot, CharacterSave C)>();
        for (int s = 0; s < SlotTable.SlotCount; s++) shown.Add((s, chars.FirstOrDefault(c => c.Slot == s)));
        shown.AddRange(chars.Where(c => c.Slot >= SlotTable.SlotCount).Select(c => (c.Slot, c)));
        int y = 0;
        foreach (var (slot, c) in shown)
        {
            bool junk = c == null && slot < SlotTable.SlotCount && SlotTable.SlotFiles(Dir, slot).Count > 0;
            var card = new CharCard(c, slot, junk) { Location = new Point(0, y), Size = new Size(510, CardHeight) };
            card.Selected += () => Pick(card);
            card.Opened += () => { Pick(card); if (card.Character != null) Open(); else if (!junk) Import(); };
            if (c != null) tip.SetToolTip(card, c.Folder + "\n" + string.Join("\n", c.Files.Select(Path.GetFileName)) + "  (saved to both)");
            cards.Add(card); host.Controls.Add(card); y += RowPitch;
        }
        host.AutoScrollMinSize = new Size(0, y); cardsHeight = y;
        ZoomChanged();
        Pick(cards.FirstOrDefault(k => k.Slot == keep) ?? cards.FirstOrDefault());
        if (Dir != null && table == null) Say("This folder has no slot list (04USER.DAT), so it is listed as files: characters can be edited, but not moved, imported or stored here.");
        else if (note.ForeColor != Color.FromArgb(143, 184, 122)) Say(Hint());
    }

    string Hint()
    {
        int free = Enumerable.Range(0, SlotTable.SlotCount).Count(s => chars.All(c => c.Slot != s) && SlotTable.SlotFiles(Dir, s).Count == 0);
        if (chars.Any(c => c.Listed == false)) return "A character marked \"Not in game\" has its files in a slot but isn't on the game's select screen: store it away, then import it back into a slot, and the game lists it.";
        return free > 0 ? $"Double-click a character to edit it. {free} slot{(free == 1 ? " is" : "s are")} free: pick one and import a save into it."
                        : "Double-click a character to edit it. All four slots are full: store one away to import another save.";
    }

    // The base class put each card back at its design spot, unscrolled and at its design width: place them again for this zoom, as far down
    // as the list is scrolled now, then give them the list's width.
    protected override void ZoomChanged()
    {
        if (cards.Count == 0) return;
        host.AutoScrollMinSize = new Size(0, Px(cardsHeight));   // first, so a scroll position it clamps is the one the cards are placed for
        int top = host.AutoScrollPosition.Y;   // 0 or less: how far the list is scrolled
        for (int i = 0; i < cards.Count; i++) cards[i].SetBounds(0, Px(i * RowPitch) + top, cards[i].Width, Px(CardHeight));
        LayoutCards();
    }

    const int RowPitch = 96, CardHeight = 88;   // a card and the gap below it, at the design size

    protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }

    void LayoutCards() { foreach (var c in cards) c.Width = host.ClientSize.Width - 2; }

    protected override void OnShown(EventArgs e) { base.OnShown(e); LayoutCards(); }

    CharCard picked;
    void Pick(CharCard c)
    {
        picked = c;
        foreach (var k in cards) k.IsPicked = k == c;
        if (c != null) host.ScrollControlIntoView(c);
        UpdateButtons();
    }

    CharacterSave At(int slot) => chars.FirstOrDefault(c => c.Slot == slot);
    bool InSlot(CharCard c) => c != null && c.Slot < SlotTable.SlotCount;
    bool Empty(int s) => At(s) == null && SlotTable.SlotFiles(Dir, s).Count == 0;

    void UpdateButtons()
    {
        var c = picked; bool slots = table != null && InSlot(c);
        btnOpen.Enabled = c?.Character != null;
        // Only a character moves (into an empty neighbour or swapping with another character); an empty slot doesn't.
        btnUp.Enabled = slots && c.Character != null && c.Slot > 0 && c.Slot < SlotTable.SlotCount;
        btnDown.Enabled = slots && c.Character != null && c.Slot < SlotTable.SlotCount - 1;
        btnImport.Enabled = slots;
        btnStore.Enabled = slots && c.Character != null;
        btnDelete.Enabled = slots && (c.Character != null || SlotTable.SlotFiles(Dir, c.Slot).Count > 0);
    }

    void Open() { if (picked?.Character == null) return; Chosen = picked.Character; DialogResult = DialogResult.OK; }

    DialogResult Box(DarkMessageBoxIcon icon, string message, string caption, DarkDialogButton buttons = DarkDialogButton.Ok)
    {
        using var d = new DarkMessageBox(message, caption, icon, buttons) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = 480 };
        return d.ShowDialog(this);
    }

    // Every slot change: the game closed, the whole folder backed up, then the change, then the slots shown again.
    bool Run(string what, Action<SlotTable> change, string done, int select)
    {
        if (table == null) return false;
        if (MainForm.GameOpen()) { Box(DarkMessageBoxIcon.Warning, "Close the game first: it keeps the slot list in memory and would write its own copy back over the change.", "Game slots"); return false; }
        string backup;
        try { backup = table.Backup(what); }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Nothing was changed: the backup of the folder failed.\n\n" + ex.Message, "Game slots"); return false; }
        bool ok;
        try { change(table); ok = true; Say(done, true); }
        catch (Exception ex) { ok = false; Box(DarkMessageBoxIcon.Error, "That didn't work: " + ex.Message + "\n\nThe whole folder was backed up first, in\n" + backup, "Game slots"); }
        Fill(select);
        return ok;
    }

    void MoveSlot(int step)
    {
        if (!InSlot(picked)) return;
        int from = picked.Slot, to = from + step; if (to < 0 || to >= SlotTable.SlotCount) return;
        string a = At(from)?.Name, b = At(to)?.Name;
        if (a == null) return;
        Run("move", t => t.Swap(from, to),
            a != null && b != null ? $"{a} is in slot {to + 1} now, {b} in slot {from + 1}." : $"{a} is in slot {to + 1} now.", to);
    }

    void StoreAway()
    {
        var c = picked?.Character; if (c == null || !InSlot(picked)) return;
        if (Box(DarkMessageBoxIcon.Warning, $"Take {c.Name} out of slot {picked.Slot + 1}?\n\nIts files are moved into the editor's storage (checked copies, plus a backup of the whole folder), and the slot becomes free. \"Import a save here\" brings it back into any free slot.", "Store away", DarkDialogButton.YesNo) != DialogResult.Yes) return;
        int s = picked.Slot;
        Run("store", t => t.Store(s, c.Name, c.ClassName, c.Level), $"{c.Name} is in the editor's storage now; slot {s + 1} is free.", s);
    }

    void DeleteChar()
    {
        if (!InSlot(picked) || table == null) return;
        int s = picked.Slot; string who = picked.Character?.Name ?? "the files in this slot";
        if (Box(DarkMessageBoxIcon.Warning, $"Delete {who} from slot {s + 1}?\n\nIts files are removed and the slot becomes free. The whole folder is backed up first (Backups\\slots_<date>_delete), so it can be put back by copying the files from there.", "Delete", DarkDialogButton.YesNo) != DialogResult.Yes) return;
        Run("delete", t => t.Delete(s), $"{who} was deleted from slot {s + 1}; the slot is free. A backup of the folder from just before is in the editor's Backups folder.", s);
    }

    // An empty slot: pick a character from the editor's storage or a file, and copy it in. A full slot: store its character away first.
    void Import()
    {
        if (!InSlot(picked) || table == null) return;
        int s = picked.Slot;
        // A full slot: back its character up into the editor's storage first, or overwrite it, or cancel. The save to import is chosen first,
        // so cancelling that leaves the slot as it was.
        var occupant = picked.Character;
        bool hasFiles = SlotTable.SlotFiles(Dir, s).Count > 0;
        DialogResult how = DialogResult.None;
        if (occupant != null || hasFiles)
        {
            string who = occupant?.Name ?? "the files in this slot";
            using var ask = new DarkMessageBox($"Slot {s + 1} holds {who}. What should happen to it?\n\nBack up: {who} is moved into the editor's storage, where \"Import a save here\" can bring it back later.\nOverwrite: {who} is deleted (the folder backup taken before every slot change still has it).", "Import a save", DarkMessageBoxIcon.Warning, DarkDialogButton.YesNoCancel) { StartPosition = FormStartPosition.CenterParent };
            ask.Relabel(DialogResult.Yes, "Back up, then import", 160); ask.Relabel(DialogResult.No, "Overwrite", 90);
            ask.MaximumWidth = 520;
            how = ask.ShowDialog(this);
            if (how != DialogResult.Yes && how != DialogResult.No) return;
            if (occupant == null) how = DialogResult.No;   // files that aren't a character: nothing the storage could list
        }
        using var d = new ImportDialog(Dir);
        if (d.ShowDialog(this) != DialogResult.OK || d.Source == null) return;
        if (how == DialogResult.Yes && !Run("store", t => t.Store(s, occupant.Name, occupant.ClassName, occupant.Level), $"{occupant.Name} is in the editor's storage now.", s)) return;
        if (how == DialogResult.No && !Run("overwrite", t => t.Delete(s), $"{occupant?.Name ?? "The old files"} deleted.", s)) return;
        if (!Empty(s)) return;
        var src = d.Source;
        byte[] newest;
        try { newest = File.ReadAllBytes(src.Newest); DesSave.Parse(newest); }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "That file isn't a character the editor can read.\n\n" + ex.Message, "Import a save"); return; }
        bool fromStore = d.FromStorage;
        if (Run("import", t => t.Import(src.Files, s, newest, src.Level), $"{src.Name} was imported into slot {s + 1} and is on the game's select screen." + (fromStore ? "" : " The original files were left where they were."), s) && fromStore)
            try { Directory.Delete(src.Folder, true); } catch (Exception) { }   // it is in the slot now (and in the folder backup)
    }

    void ChooseFolder()
    {
        // Shown after the dropdown has closed, so its list isn't left open behind the folder dialog.
        BeginInvoke(() =>
        {
            using var dlg = new FolderBrowserDialog { Description = "Choose a folder of character files to manage (USER.DAT, 02USER.DAT ...), such as a PS3 save dump. It stays in this list.", UseDescriptionForTitle = true, InitialDirectory = Dir ?? "" };
            if (dlg.ShowDialog(this) != DialogResult.OK) { setBox.SelectedIndex = shownSet; return; }
            var dir = Path.GetFullPath(dlg.SelectedPath);
            int i = sets.FindIndex(s => Same(s.Dir, dir));
            if (i < 0)
            {
                sets.Add((dir, dir.Contains("savedata-coop", StringComparison.OrdinalIgnoreCase)));
                i = sets.Count - 1; setBox.Items.Insert(i, SetLabel(sets[i]));
            }
            if (!SaveLibrary.GameFolders().Any(g => Same(g.Dir, dir))) EditorSettings.SaveFolder = dir;   // kept for next time
            setBox.SelectedIndex = i;
        });
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData == Keys.Down || keyData == Keys.Up) && cards.Count > 0)
        {
            int i = Math.Clamp(cards.IndexOf(picked) + (keyData == Keys.Down ? 1 : -1), 0, cards.Count - 1);
            Pick(cards[i]); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // One slot: the character's portrait on the left, then three rows: name (with tags), soul level, and when it was last saved.
    // An empty slot says so.
    sealed class CharCard : Control
    {
        public readonly CharacterSave Character;
        public readonly int Slot;
        readonly bool junk;   // files in the slot that aren't a character
        public bool IsPicked { get => picked; set { picked = value; Invalidate(); } }
        public event Action Selected, Opened;
        bool picked, hot;
        Bitmap portrait;

        public CharCard(CharacterSave c, int slot, bool junk)
        {
            Character = c; Slot = slot; this.junk = junk;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) Selected?.Invoke(); }
        protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); Opened?.Invoke(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float k = Height / 88f;
            g.Clear(picked ? Color.FromArgb(58, 52, 40) : hot ? Color.FromArgb(46, 46, 46) : Color.FromArgb(36, 36, 36));
            using (var pen = new Pen(picked ? MainForm.GoldColor : Color.FromArgb(60, 60, 60), picked ? 2 * k : 1))
                g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            Fonts(k);
            string slotText = Slot < SlotTable.SlotCount ? $"Slot {Slot + 1}" : "";
            float sw = g.MeasureString(slotText, textFont, int.MaxValue, StringFormat.GenericTypographic).Width;
            g.DrawString(slotText, textFont, Dim, Width - sw - 14 * k, 10 * k + 3 * k);

            int box = (int)(64 * k), px = (int)(12 * k), py = (Height - box) / 2;
            int tx = px + box + (int)(16 * k);
            float y = 10 * k;
            if (Character == null)
            {
                using (var pen = new Pen(Color.FromArgb(70, 70, 70), Math.Max(1, 2 * k)) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, px, py, box, box);
                g.DrawString(junk ? "(files that aren't a character)" : "Empty", nameFont, Dim, tx, y);
                g.DrawString(junk ? "The editor can't read what is in this slot." : "Double-click to import a save here", textFont, Dim, tx, y + 30 * k);
                return;
            }
            if (portrait == null || portrait.Width != box) { portrait?.Dispose(); portrait = Portrait(Character, box); }
            g.DrawImage(portrait, px, py, box, box);
            g.DrawString(Character.Name, nameFont, Gold, tx, y);
            float tagX = tx + g.MeasureString(Character.Name, nameFont, int.MaxValue, StringFormat.GenericTypographic).Width + 8 * k;
            if (Character.IsCoop || Character.IsPs3)
            {
                string tag = Character.IsCoop ? "[Co-op]" : "[PS3 save]";
                g.DrawString(tag, textFont, Character.IsCoop ? CoopTag : Ps3Tag, tagX, y + 3 * k);
                tagX += g.MeasureString(tag, textFont, int.MaxValue, StringFormat.GenericTypographic).Width + 8 * k;
            }
            // Its files are in the slot but the game's slot list doesn't have it: the game's character select doesn't show it.
            if (Character.Listed == false) g.DrawString("[Not in game]", textFont, Unlisted, tagX, y + 3 * k);
            g.DrawString("Soul Level " + Character.Level, textFont, Light, tx, y + 30 * k);
            g.DrawString("Last saved " + Character.Saved.ToString("g"), textFont, Dim, tx, y + 52 * k);
        }

        // k (the card's height over its design height) already holds the window's zoom, display scaling included, so the fonts are made in pixels
        // (13 pt and 10 pt at 96 dpi, times k): made in points they would be scaled by the display a second time. Made again only when k changes.
        static readonly SolidBrush Gold = new(Color.FromArgb(226, 190, 110)), Light = new(Colors.LightText), Dim = new(Colors.DisabledText),
            CoopTag = new(Color.FromArgb(120, 170, 220)), Ps3Tag = new(Color.FromArgb(150, 200, 130)), Unlisted = new(Color.FromArgb(226, 150, 90));
        Font nameFont, textFont;
        float fontK;
        void Fonts(float k)
        {
            if (nameFont != null && Math.Abs(k - fontK) < 0.001f) return;
            nameFont?.Dispose(); textFont?.Dispose();
            fontK = k;
            nameFont = new Font("Segoe UI", 13f * 96f / 72f * k, FontStyle.Bold, GraphicsUnit.Pixel);
            textFont = new Font("Segoe UI", 10f * 96f / 72f * k, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        // The game draws a character's face from its appearance data; the save holds no picture, so each character gets a crest in its class colour.
        internal static Bitmap Portrait(CharacterSave c, int size)
        {
            var bmp = new Bitmap(size, size);
            using var g = Graphics.FromImage(bmp); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float hue = (c.Cls * 36 + 20) % 360;
            Color Hsv(float h, float s, float v)
            {
                int hi = (int)(h / 60) % 6; float f = h / 60 - (int)(h / 60), p = v * (1 - s), q = v * (1 - f * s), t = v * (1 - (1 - f) * s);
                var (r, gg, b) = hi switch { 0 => (v, t, p), 1 => (q, v, p), 2 => (p, v, t), 3 => (p, q, v), 4 => (t, p, v), _ => (v, p, q) };
                return Color.FromArgb((int)(r * 255), (int)(gg * 255), (int)(b * 255));
            }
            var rect = new Rectangle(0, 0, size - 1, size - 1);
            using (var path = RoundRect(rect, size / 8))
            {
                using (var br = new LinearGradientBrush(rect, Hsv(hue, 0.45f, 0.55f), Hsv(hue, 0.55f, 0.18f), 90f)) g.FillPath(br, path);
                using var pen = new Pen(MainForm.GoldColor, Math.Max(2, size / 28f)); g.DrawPath(pen, path);
            }
            string letter = string.IsNullOrEmpty(c.ClassName) ? "?" : c.ClassName.Substring(0, 1);
            using var font = new Font("Georgia", size * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel);
            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using (var shadow = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.DrawString(letter, font, shadow, new RectangleF(2, 2, size, size), sf);
            using (var br = new SolidBrush(Color.FromArgb(240, 226, 190))) g.DrawString(letter, font, br, new RectangleF(0, 0, size, size - 1), sf);
            return bmp;
        }

        static GraphicsPath RoundRect(Rectangle r, int rad)
        {
            var p = new GraphicsPath(); int d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
        }

        protected override void Dispose(bool disposing) { if (disposing) { portrait?.Dispose(); nameFont?.Dispose(); textFont?.Dispose(); } base.Dispose(disposing); }
    }
}

// "Import a save": where the character comes from. The editor's storage (characters taken out of a slot) is listed; any other character file
// (a PS3 save, a copy from someone else) is picked with "From a file…". Its other generation in the same folder comes along.
public sealed class ImportDialog : ZoomForm
{
    protected override string WindowKey => "import";
    protected override double SizeFactor => 0.5 * 1040 / 560 * 520 / 560;
    public CharacterSave Source { get; private set; }
    public bool FromStorage { get; private set; }
    readonly DarkListView list = new() { MultiSelect = false, HorizontalScroll = false };
    readonly List<CharacterSave> stored = new();
    readonly string target;

    public ImportDialog(string targetFolder)
    {
        target = targetFolder;
        Text = "Import a save";
        Font = new Font("Segoe UI", 9.5f);
        ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false; FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(520, 400);
        Controls.Add(new DarkLabel { Text = "From the editor's storage", AutoSize = true, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), Location = new Point(14, 12) });
        list.SetBounds(14, 40, 492, 250); list.ItemHeight = 26; list.Font = new Font("Segoe UI", 10f); Controls.Add(list);
        var btnUse = new DarkButton { Text = "Import the one picked" }; btnUse.SetBounds(14, 300, 180, 34); Controls.Add(btnUse);
        var btnFile = new DarkButton { Text = "From a file…" }; btnFile.SetBounds(202, 300, 140, 34); Controls.Add(btnFile);
        var btnCancel = new DarkButton { Text = "Cancel" }; btnCancel.SetBounds(406, 352, 100, 34); Controls.Add(btnCancel);
        Controls.Add(new DarkLabel { AutoSize = false, Bounds = new Rectangle(14, 340, 380, 52), ForeColor = Colors.DisabledText,
            Text = "A file: pick the character's *USER.DAT (a PS3 save's folder works too, if it was decrypted). The original stays where it is." });

        if (Directory.Exists(SlotTable.StoreRoot))
            foreach (var d in Directory.GetDirectories(SlotTable.StoreRoot).OrderByDescending(Directory.GetCreationTime))
                stored.AddRange(SaveLibrary.InFolder(d, false));
        list.SetItems(stored.Count == 0 ? new List<DarkListItem> { new("(nothing stored yet)") { TextColor = Colors.DisabledText } }
            : stored.Select(c => new DarkListItem($"{c.Name}    {c.ClassName}, SL {c.Level}    stored {Directory.GetCreationTime(c.Folder):g}")).ToList());
        btnUse.Enabled = stored.Count > 0;
        if (stored.Count > 0) list.SelectItem(0);
        btnUse.Click += (s, e) => { if (stored.Count == 0 || list.SelectedIndices.Count != 1) return; Source = stored[list.SelectedIndices[0]]; FromStorage = true; DialogResult = DialogResult.OK; };
        list.DoubleClick += (s, e) => btnUse.PerformClick();
        btnFile.Click += (s, e) => PickFile();
        btnCancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
        CancelButton = btnCancel;
    }

    void PickFile()
    {
        using var dlg = new OpenFileDialog { Title = "Choose the character file to import (for example 02USER.DAT)", Filter = "Demon's Souls character (*USER.DAT)|*USER.DAT|All files|*.*" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(dlg.FileName))?.TrimEnd('\\'), target?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
        {
            using var m = new DarkMessageBox("That file is already in this folder. To put it in another slot, use Move up / Move down instead.", "Import a save", DarkMessageBoxIcon.Information, DarkDialogButton.Ok) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = 480 };
            m.ShowDialog(this); return;
        }
        // Its other generation in the same folder comes along (as the editor saves both).
        var dir = Path.GetDirectoryName(Path.GetFullPath(dlg.FileName));
        Source = SaveLibrary.InFolder(dir, false).FirstOrDefault(c => c.Files.Any(f => string.Equals(f, Path.GetFullPath(dlg.FileName), StringComparison.OrdinalIgnoreCase)))
                 ?? SaveLibrary.ForPath(dlg.FileName);
        FromStorage = false; DialogResult = DialogResult.OK;
    }
}
