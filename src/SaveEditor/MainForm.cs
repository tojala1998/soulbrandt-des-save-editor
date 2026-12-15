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
    static readonly Slot[] AmmoSlots = { new(4, "Arrows", 0), new(5, "Bolts", 0) };
    static readonly Slot[] RingSlots = { new(11, "Ring 1", 0x20000000), new(12, "Ring 2", 0x20000000) };
    static readonly Slot[] ArmorSlots = { new(6, "Head", 0x10000000), new(7, "Chest", 0x10000000), new(8, "Hands", 0x10000000), new(9, "Legs", 0x10000000) };
    static readonly Slot[] ToolSlots = { new(13, "Item 1", 0x40000000), new(14, "Item 2", 0x40000000), new(15, "Item 3", 0x40000000), new(16, "Item 4", 0x40000000), new(17, "Item 5", 0x40000000) };
    const uint NoWeaponId = 100300; // the game's "No Equipment" weapon (empty hand)
    // Empty armor slots hold a real "No Equipment" armor record (not a blank slot); a blank slot makes the character invisible.
    static readonly Dictionary<int, uint> NoArmorId = new() { { 6, 101700 }, { 7, 201700 }, { 8, 301500 }, { 9, 401500 } };

    readonly CharacterSave startChar;
    CharacterSave current;               // the character being edited: one or two save files
    public bool WantsSelector;           // set when "Load another character" closed this window, so the selector opens again
    Names names;
    DesSave save;
    string filePath;
    bool loading;

    readonly DarkLabel lblFile = new() { AutoSize = true };
    readonly DarkTextBox txtName = new() { MaxLength = 16, Font = new Font("Georgia", 13f, FontStyle.Bold), Width = 250 };
    readonly SearchBox clsBox = new();
    readonly DarkCheckBox chkBelow = new() { Text = "Allow stats below the class minimum", AutoSize = true };
    readonly DarkLabel lblGender = new() { AutoSize = true, ForeColor = Colors.DisabledText };
    readonly DarkLabel lblLevel = new() { AutoSize = true, Font = new Font("Georgia", 16f, FontStyle.Bold), ForeColor = Color.FromArgb(214, 178, 100) };
    readonly DarkNumericUpDown[] stat = new DarkNumericUpDown[8];
    readonly DarkLabel[] statBase = new DarkLabel[8];
    readonly DarkNumericUpDown souls = Num(0, 999999999, 0);
    readonly DarkNumericUpDown soulMem = Num(-9000000000m, 4294967295m, 0);   // read-only: what soul memory would be at the current level
    readonly ToolTip tips = new() { InitialDelay = 400, AutoPopDelay = 12000 };
    long loadedMem, loadedSouls;
    readonly DarkNumericUpDown tendChar = Num(-200, 200, 1);
    readonly DarkNumericUpDown[] tendArea = new DarkNumericUpDown[7];
    readonly Dictionary<int, SearchBox> slotBox = new();
    // The most arrows or bolts one stack holds. No source states it (the wikis do not list a limit and the game's parameter table is not on this PC): 99 is the same
    // limit the quick items have, and it is a single number to change here once it is known.
    public const int AmmoMax = 99;
    readonly Dictionary<int, DarkNumericUpDown> ammoCount = new();   // the stack size of the ammo in the arrow and bolt slots
    static bool IsAmmo(Item it) => it != null && it.Cat == 0 && (it.Id / 10000 == 16 || it.Id / 10000 == 17);
    readonly Dictionary<int, DarkNumericUpDown> toolCount = new();   // the stack size of the item in each quick-item slot
    readonly Dictionary<int, LevelStrip> slotLevel = new();
    readonly DarkListView invList = new();
    readonly DarkNumericUpDown invCount = Num(1, 99, 0);
    readonly DarkButton btnRemove = new() { Text = "Remove" };
    readonly LevelStrip invLevel = new();
    readonly DarkComboBox addCat = new() { Width = 110, DropDownHeight = 400 };   // tall enough that all four kinds show; the list only takes the room its rows need
    readonly SearchBox addSearch = new();
    readonly DarkNumericUpDown addCount = Num(1, 99, 0);
    readonly DarkButton btnAdd = new() { Text = "Add" };
    readonly DarkLabel lblBurden = new() { AutoSize = true, Text = "" }, lblEquipLoad = new() { AutoSize = true, Text = "" };
    readonly DarkButton btnSave = new() { Text = "Save…", ButtonStyle = DarkButtonStyle.Normal };
    readonly DarkButton btnRevert = new() { Text = "Undo all changes" };
    readonly DarkButton btnHistory = new() { Text = "Version history…" };
    readonly DarkButton btnStock = new() { Text = "Stockpile (Thomas)…" };
    readonly DarkButton btnOpen = new() { Text = "Load another character…" };
    readonly DarkLabel lblStatus = new() { AutoSize = true };
    readonly DarkLabel lblZoom = new() { AutoSize = true, ForeColor = Colors.DisabledText, Font = new Font("Segoe UI", 8.5f) };
    // A scrolling panel that doesn't jump to the focused control whenever the window is resized.
    sealed class BodyPanel : Panel { protected override Point ScrollToControl(Control activeControl) => DisplayRectangle.Location; }
    readonly Panel body = new BodyPanel();   // the "stage": the whole layout at the current zoom, centred in outer
    readonly Panel outer = new() { Dock = DockStyle.Fill };
    readonly Panel bar = new() { Dock = DockStyle.Bottom, Height = 52 };
    Entry addPick;
    readonly SpellListView spellList = new();
    readonly Panel magicHost = new(), miracleHost = new();
    readonly DarkLabel lblMagicFree = new() { AutoSize = true }, lblMiracleFree = new() { AutoSize = true };
    List<Spell> shownSpells = new();
    readonly SearchBox learnBox = new();
    readonly DarkButton btnLearn = new() { Text = "Learn" };
    readonly DarkLabel lblMemNote = new() { Text = "* Currently Memorized", AutoSize = true, ForeColor = Colors.DisabledText, Font = new Font("Segoe UI", 8f) };
    Entry learnPick;

    static DarkNumericUpDown Num(decimal min, decimal max, int dec) => new() { Minimum = min, Maximum = max, DecimalPlaces = dec, Width = 80, TextAlign = HorizontalAlignment.Right };

    public MainForm(string path) : this(path == null ? null : SaveLibrary.ForPath(path)) { }

    public MainForm(CharacterSave start)
    {
        startChar = start;
        Text = "Soulbrandt Save Editor  -  Demon's Souls";
        // The layout is drawn once at a fixed design size and scaled as a whole: dragging the window keeps its shape and everything grows or shrinks with it.
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        double z0 = StartZoom();
        ClientSize = new Size((int)Math.Round(DesignW * z0), (int)Math.Round(DesignH * z0));
        StartPosition = FormStartPosition.CenterScreen;
        var namesPath = ExistingNamesPath();
        if (namesPath != null) InitNames(namesPath);
        else if (!SetupNames()) Load += (sender, e) => Close();   // first run: make names.json from the user's game folder
    }

    string hintGame;   // where the names were just read from, if this run made them

    void InitNames(string namesPath)
    {
        names = Names.Load(namesPath);
        DurabilityBuilder.EnsureWeights(hintGame); DurabilityBuilder.EnsureTable(hintGame);   // the most durability each piece of gear can have: made once from the same game, like the names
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
        string intro = "The editor needs a list of item names. It reads them once from your own copy of Demon's Souls; none are included with the program.";
        // Soulbrandt's own record of where the game is: the game folder it runs from, else the copy of the text in its own cache.
        Cursor = Cursors.WaitCursor;
        string where = null;
        var game = NamesBuilder.SoulbrandtGameFolders().Select(f => (Folder: f, Item: NamesBuilder.FindItemText(f))).FirstOrDefault(x => x.Item != null);
        if (game.Item != null) { found = game.Item; where = "Soulbrandt runs the game from:\n" + game.Folder; }
        else
        {
            foreach (var d in NamesBuilder.SoulbrandtDataFolders()) { found = NamesBuilder.FindInCache(d); if (found != null) { where = "The game folder is gone, but Soulbrandt's own files still hold a copy:\n" + d; break; } }
        }
        Cursor = Cursors.Default;
        if (found != null)
        {
            if (Box(DarkMessageBoxIcon.Information, intro + "\n\n" + where + "\n\nRead the names from there? (No lets you pick a folder yourself.)", "Item names needed", DarkDialogButton.YesNo) != DialogResult.Yes) found = null;
        }
        else Box(DarkMessageBoxIcon.Information, intro + "\n\nNext, choose your Demon's Souls game folder (the one that contains PS3_GAME), or Soulbrandt's data folder.", "Item names needed");
        while (found == null)
        {
            using var dlg = new FolderBrowserDialog { Description = "Choose your Demon's Souls game folder (the one that contains PS3_GAME), or Soulbrandt's data folder", UseDescriptionForTitle = true, ShowNewFolderButton = false };
            if (dlg.ShowDialog(this) != DialogResult.OK) return false;
            Cursor = Cursors.WaitCursor; found = NamesBuilder.FindAnywhere(dlg.SelectedPath); Cursor = Cursors.Default;
            if (found == null && Box(DarkMessageBoxIcon.Warning, "I couldn't find the item text in that folder. A game folder has PS3_GAME\\USRDIR\\msg\\...\\item.msgbnd inside; Soulbrandt's data folder has hdd1\\cache. Try another folder?", "Not found", DarkDialogButton.YesNo) != DialogResult.Yes) return false;
        }
        try
        {
            var tables = NamesBuilder.Read(found.File);
            hintGame = found.File;
            var outPath = NamesPathToWrite();
            NamesBuilder.Write(tables, outPath);
            InitNames(outPath);
            Box(DarkMessageBoxIcon.Information, $"Done. The item names ({tables.Values.Sum(v => v.Count):N0} entries, from {found.Language}) were saved to:\n{outPath}\n\nYou won't be asked again.", "Item names ready");
            return true;
        }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Couldn't read the item names: " + ex.Message, "Item names"); return false; }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (names == null) return;
        MinimumSize = new Size(Width - ClientSize.Width + (int)(DesignW * MinZoom), Height - ClientSize.Height + (int)(DesignH * MinZoom));
        SetZoom(Math.Min(ClientSize.Width / (double)DesignW, ClientSize.Height / (double)DesignH), true);
        ready = true;
        if (startChar == null || !TryOpen(startChar))
            lblFile.Text = "No character loaded. Click  \"Load another character\"  to choose one.";   // stay open instead of closing the whole program
    }

    DialogResult Box(DarkMessageBoxIcon icon, string message, string caption, DarkDialogButton buttons = DarkDialogButton.Ok)
    {
        using var d = new DarkMessageBox(message, caption, icon, buttons) { StartPosition = FormStartPosition.CenterParent, MaximumWidth = 480 };
        return d.ShowDialog(this);
    }

    // ------------------------------------------------------------------ zoom
    // The window is one picture drawn at a fixed design size (DesignW x DesignH, in 96-dpi pixels) and scaled as a whole by `zoom`:
    // dragging any edge keeps the window's shape (WM_SIZING), and every box, font and gap grows or shrinks together.
    // Ctrl + / Ctrl - change the zoom, Ctrl 0 goes back to the size that suits this screen. The last size is remembered.
    const int DesignW = 1398, DesignH = 934;
    const double MinZoom = 0.6;
    double zoom = 1;
    bool ready, userZoomed, inZoom, dragging;
    // While an edge is being dragged, the window shows a stretched picture of itself (instant); the real layout follows on release.
    sealed class DragOverlay : Control
    {
        public Bitmap Bmp;
        public DragOverlay() { SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true); Visible = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Bmp == null) return;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            e.Graphics.DrawImage(Bmp, ClientRectangle);
        }
    }
    readonly DragOverlay overlay = new();
    readonly Dictionary<Control, (Rectangle B, Font F)> design = new();
    readonly Dictionary<(string, FontStyle, int), Font> fontCache = new();
    static readonly System.Reflection.MethodInfo OnResizeMethod = typeof(Control).GetMethod("OnResize", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    static string ZoomFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "window-zoom.txt");
    static double? SavedZoom()
    {
        try { return double.TryParse(File.ReadAllText(ZoomFile).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var z) && z >= MinZoom && z <= 4 ? z : (double?)null; }
        catch (Exception) { return null; }
    }
    static double MaxZoomFor(Rectangle wa, int ncW, int ncH) => Math.Min((wa.Width - ncW) / (double)DesignW, (wa.Height - ncH) / (double)DesignH);
    Rectangle ScreenArea() => (IsHandleCreated ? Screen.FromControl(this) : Screen.FromPoint(Cursor.Position)).WorkingArea;
    (int W, int H) Frame() => IsHandleCreated ? (Width - ClientSize.Width, Height - ClientSize.Height) : (16, 47);
    // The size the display scaling asks for (125% -> 1.25), but never bigger than the screen's work area allows.
    double AutoZoom() { var f = Frame(); return Math.Clamp(Math.Min(DeviceDpi / 96.0, MaxZoomFor(ScreenArea(), f.W, f.H)), MinZoom, 4); }
    double StartZoom() { var f = Frame(); var s = SavedZoom(); return s == null ? AutoZoom() : Math.Clamp(Math.Min(s.Value, MaxZoomFor(ScreenArea(), f.W, f.H)), MinZoom, 4); }

    void CaptureDesign()
    {
        design.Clear();
        design[this] = (Rectangle.Empty, Font);
        void Walk(Control c)
        {
            design[c] = (c.Bounds, c.Font);
            if (c is LevelStrip || c is SearchBox) return;   // these lay out their own insides
            if (c is Panel) foreach (Control k in c.Controls) Walk(k);
        }
        Walk(outer); Walk(bar);
    }

    Font Scaled(Font f, double k)
    {
        float pt = (float)Math.Round(f.SizeInPoints * k, 1);
        var key = (f.FontFamily.Name, f.Style, (int)Math.Round(pt * 10));
        if (fontCache.Count > 300) fontCache.Clear();
        if (!fontCache.TryGetValue(key, out var r)) fontCache[key] = r = new Font(f.FontFamily, pt, f.Style);
        return r;
    }

    void SetZoom(double z, bool force = false)
    {
        if (design.Count == 0 || inZoom) return;
        z = Math.Max(MinZoom, Math.Round(z, 3));
        if (!force && Math.Abs(z - zoom) < 0.002) { LayoutCols(); return; }
        inZoom = true;
        SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);   // no repainting until the whole window is rearranged
        SuspendLayout(); outer.SuspendLayout(); body.SuspendLayout();
        try
        {
            zoom = z; DarkUI.Config.Consts.Zoom = z;
            DarkUI.Config.Consts.ScrollBarSize = Math.Max(10, Px(15)); DarkUI.Config.Consts.ArrowButtonSize = DarkUI.Config.Consts.ScrollBarSize;
            DarkUI.Config.Consts.CheckBoxSize = Px(12); DarkUI.Config.Consts.RadioButtonSize = Px(12);
            DarkUI.Config.Consts.MinimumThumbSize = Px(11); DarkUI.Config.Consts.HeaderHeight = Px(25);
            double fk = z * 96.0 / DeviceDpi;   // points -> pixels at this zoom
            var panels = cols.Select(c => c.P).Concat(stacked.Values.Select(s => s.Below)).ToList();
            var managed = new HashSet<Control>(panels) { body, outer, bar };
            foreach (var kv in design) kv.Key.Font = Scaled(kv.Value.F, fk);
            foreach (var kv in design)
            {
                var c = kv.Key; if (c == this || managed.Contains(c)) continue;
                var b = kv.Value.B;
                if (c.AutoSize) c.SetBounds(Px(b.X), Px(b.Y), 0, 0, BoundsSpecified.Location);   // labels and check boxes size themselves from their text
                else c.SetBounds(Px(b.X), Px(b.Y), Px(b.Width), Px(b.Height));
            }
            bar.Height = Px(52);
            spellList.ItemHeight = Px(26); invList.ItemHeight = Px(26);
            foreach (var p in panels) ((DarkSectionPanel)p).ApplyZoom();
            ScaleHostRows();
            LayoutCols();
            PlaceLevelDiff();
            foreach (var p in panels) OnResizeMethod.Invoke(p, new object[] { EventArgs.Empty });   // each box re-places what it positions itself
            lblZoom.Text = $"Zoom {Math.Round(z * 100)}%     Ctrl +  /  Ctrl -     Ctrl 0 = fit this screen";
            PlaceZoomLabel();
        }
        finally
        {
            body.ResumeLayout(true); outer.ResumeLayout(true); ResumeLayout(true);
            SendMessage(Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
            Invalidate(true);
            inZoom = false;
        }
    }

    // The spell dropdowns are made as needed, so they aren't part of the design snapshot: re-place them here.
    void ScaleHostRows()
    {
        foreach (var host in new[] { magicHost, miracleHost })
        {
            int r = 0;
            foreach (Control c in host.Controls) { c.Font = Font; c.SetBounds(0, r * Px(32), host.Width, c.Height); r++; }
        }
    }

    void PlaceZoomLabel() => lblZoom.Location = new Point(bar.Width - lblZoom.Width - Px(16), (bar.Height - lblZoom.Height) / 2);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!ready || WindowState == FormWindowState.Minimized || ClientSize.Width < 100 || ClientSize.Height < 100) return;
        if (dragging) { overlay.Bounds = new Rectangle(Point.Empty, ClientSize); overlay.Invalidate(); return; }
        SetZoom(Math.Min(ClientSize.Width / (double)DesignW, ClientSize.Height / (double)DesignH));
    }

    // While the window is dragged by an edge or corner, hold its shape: the other side follows.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0214 && ready && WindowState == FormWindowState.Normal)   // WM_SIZING
        {
            var r = System.Runtime.InteropServices.Marshal.PtrToStructure<RECT>(m.LParam);
            if (!dragging) BeginDrag();
            int edge = (int)m.WParam, ncW = Width - ClientSize.Width, ncH = Height - ClientSize.Height;
            double z = edge == 3 || edge == 6 ? (r.Bottom - r.Top - ncH) / (double)DesignH : (r.Right - r.Left - ncW) / (double)DesignW;
            z = Math.Max(MinZoom, z);
            int nw = (int)Math.Round(DesignW * z) + ncW, nh = (int)Math.Round(DesignH * z) + ncH;
            if (edge == 1 || edge == 4 || edge == 7) r.Left = r.Right - nw; else r.Right = r.Left + nw;
            if (edge == 3 || edge == 4 || edge == 5) r.Top = r.Bottom - nh; else r.Bottom = r.Top + nh;
            System.Runtime.InteropServices.Marshal.StructureToPtr(r, m.LParam, false);
            userZoomed = true;
            m.Result = (IntPtr)1; return;
        }
        if (m.Msg == 0x0232 && dragging) { base.WndProc(ref m); EndDrag(); return; }   // WM_EXITSIZEMOVE
        base.WndProc(ref m);
    }

    void BeginDrag()
    {
        var bmp = new Bitmap(ClientSize.Width, ClientSize.Height);
        outer.DrawToBitmap(bmp, new Rectangle(outer.Left, outer.Top, outer.Width, outer.Height));
        var bb = new Bitmap(bar.Width, bar.Height); bar.DrawToBitmap(bb, new Rectangle(0, 0, bar.Width, bar.Height));
        using (var g = Graphics.FromImage(bmp)) g.DrawImageUnscaled(bb, bar.Left, bar.Top);
        bb.Dispose();
        overlay.Bmp?.Dispose(); overlay.Bmp = bmp; dragging = true;
        overlay.Bounds = new Rectangle(Point.Empty, ClientSize); overlay.Visible = true; overlay.BringToFront();
    }

    void EndDrag()
    {
        dragging = false; overlay.Visible = false; overlay.Bmp?.Dispose(); overlay.Bmp = null;
        if (ready && WindowState == FormWindowState.Normal) SetZoom(Math.Min(ClientSize.Width / (double)DesignW, ClientSize.Height / (double)DesignH), true);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (ready && (keyData & Keys.Control) != 0 && (keyData & Keys.Alt) == 0)
        {
            var k = keyData & Keys.KeyCode;
            if (k == Keys.Oemplus || k == Keys.Add) { ChangeZoom(zoom + 0.1); return true; }
            if (k == Keys.OemMinus || k == Keys.Subtract) { ChangeZoom(zoom - 0.1); return true; }
            if (k == Keys.D0 || k == Keys.NumPad0) { ChangeZoom(AutoZoom(), true); return true; }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void ChangeZoom(double z, bool reset = false)
    {
        if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
        var wa = ScreenArea(); var f = Frame();
        z = Math.Clamp(z, MinZoom, Math.Max(MinZoom, MaxZoomFor(wa, f.W, f.H)));
        ClientSize = new Size((int)Math.Round(DesignW * z), (int)Math.Round(DesignH * z));
        var b = Bounds;
        if (b.Bottom > wa.Bottom) b.Y = Math.Max(wa.Top, wa.Bottom - b.Height);
        if (b.Right > wa.Right) b.X = Math.Max(wa.Left, wa.Right - b.Width);
        if (b.Location != Bounds.Location) Location = b.Location;
        userZoomed = !reset;
        if (reset) { try { File.Delete(ZoomFile); } catch (Exception) { } }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (!userZoomed || WindowState != FormWindowState.Normal) return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(ZoomFile)); File.WriteAllText(ZoomFile, zoom.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)); } catch (Exception) { }
    }

    // ------------------------------------------------------------------ layout
    // Columns are laid out by LayoutCols: design width (at 96 dpi) plus a share of any extra window width.
    readonly List<(DarkSectionPanel P, int W, double Grow)> cols = new();
    int Px(int v) => (int)Math.Round(v * zoom);   // design pixels -> current pixels
    DarkSectionPanel spellPanel;
    DarkLabel lblMiracleTitle, lblLearnedTitle;
    const int SpellRow = 29;   // one memorized-spell dropdown and its gap, in design pixels
    const int ColH = 780;   // every column is this tall (design pixels); nothing stretches below the content
    readonly Dictionary<DarkSectionPanel, (DarkSectionPanel Below, int TopH, int BelowH)> stacked = new();
    // A second box under an existing column's box: the first is TopH tall, the new one BelowH (both fit their content).
    DarkSectionPanel StackBelow(DarkSectionPanel above, string header, int topH, int belowH)
    {
        var p = new DarkSectionPanel { SectionHeader = header, Size = new Size(above.Width, 200) };
        body.Controls.Add(p); stacked[above] = (p, topH, belowH); return p;
    }
    DarkSectionPanel Col(string header, int w, double grow)
    {
        var p = new DarkSectionPanel { SectionHeader = header, Location = new Point(12, 84), Size = new Size(w, 770) };
        body.Controls.Add(p); cols.Add((p, w, grow)); return p;
    }
    // The columns sit side by side at their design widths (times the zoom); the stage holding them is centred in the window.
    void LayoutCols()
    {
        if (cols.Count == 0 || !IsHandleCreated) return;
        int top = Px(90), gap = Px(12), h = Px(ColH);
        int dw = cols.Sum(c => Px(c.W)) + gap * (cols.Count + 1), sh = top + h + gap;
        body.SetBounds(Math.Max(0, (outer.ClientSize.Width - dw) / 2), Math.Max(0, (outer.ClientSize.Height - sh) / 2), dw, sh);
        int x = gap;
        foreach (var c in cols)
        {
            int w = Px(c.W);
            if (stacked.TryGetValue(c.P, out var st))
            {
                int th = Px(st.TopH);
                c.P.SetBounds(x, top, w, th); st.Below.SetBounds(x, top + th + gap, w, h - th - gap);
            }
            else c.P.SetBounds(x, top, w, h);
            x += w + gap;
        }
        btnOpen.Left = dw - btnOpen.Width - gap;
    }
    static T At<T>(T c, int x, int y, int w = 0, int h = 0) where T : Control { c.Location = new Point(x, y); if (w > 0) c.Width = w; if (h > 0) c.Height = h; return c; }

    void BuildUi()
    {
        body.Controls.Add(At(new DarkLabel { Text = "Name", AutoSize = true, ForeColor = Colors.DisabledText }, 14, 4));
        body.Controls.Add(At(txtName, 14, 26));
        txtName.TextChanged += (s, e) => { if (loading || save == null) return; save.Name = txtName.Text; UpdateStatus(); };
        body.Controls.Add(At(new DarkLabel { Text = "Starting class", AutoSize = true, ForeColor = Colors.DisabledText }, 290, 4));
        body.Controls.Add(At(clsBox, 290, 26, 180));
        clsBox.SetEntries(DesSave.Classes.Select((c, i) => new Entry(c.Name, i)));
        clsBox.Picked += e => { if (loading || save == null) return; save.Cls = (int)e.Tag; ApplyStatMins(); };
        body.Controls.Add(At(chkBelow, 560, 30));
        chkBelow.CheckedChanged += (s, e) => { if (!loading && save != null) ApplyStatMins(); };
        body.Controls.Add(At(lblGender, 490, 32));
        body.Controls.Add(At(lblFile, 16, 62));
        lblFile.ForeColor = Colors.DisabledText;
        body.Controls.Add(At(btnOpen, 1240, 12, 210, 32));
        btnOpen.Click += (s, e) => { WantsSelector = true; Close(); };   // closing asks about unsaved changes; the selector then opens again

        // ---- column 1: stats
        var c1 = Col("CHARACTER", 276, 0);
        c1.Controls.Add(At(new DarkLabel { Text = "Soul Level", AutoSize = true, Font = new Font("Segoe UI", 11f) }, 14, 42));
        c1.Controls.Add(At(lblLevel, 214, 36)); c1.Controls.Add(At(lblLevelDiff, 120, 42));
        c1.Controls.Add(At(new DarkLabel { Text = "Min", AutoSize = true, ForeColor = Colors.DisabledText }, 156, 76));
        c1.Controls.Add(At(new DarkLabel { Text = "Current", AutoSize = true, ForeColor = Colors.DisabledText }, 198, 76));
        for (int i = 0; i < 8; i++)
        {
            int y = 100 + i * 36;
            c1.Controls.Add(At(new DarkLabel { Text = DesSave.StatNames[i], AutoSize = true, Font = new Font("Segoe UI", 10.5f) }, 14, y + 3));
            statBase[i] = At(new DarkLabel { AutoSize = true, ForeColor = Colors.DisabledText }, 162, y + 4);
            stat[i] = At(Num(1, 99, 0), 188, y, 74);
            int k = i;
            stat[i].ValueChanged += (s, e) =>
            {
                if (loading) return;
                save.Stats[k] = (int)stat[k].Value;
                if (k == 1 || k == 6) { SyncSlots(); RefreshSpells(); }
                UpdateAll();
            };
            c1.Controls.Add(statBase[i]); c1.Controls.Add(stat[i]);
        }
        c1.Controls.Add(At(new DarkLabel { Text = "Souls held", AutoSize = true, Font = new Font("Segoe UI", 10.5f) }, 14, 410));
        c1.Controls.Add(At(souls, 172, 406, 90));
        souls.ValueChanged += (s, e) => { if (loading) return; save.Souls = (uint)souls.Value; save.SoulMem = (uint)Math.Clamp(loadedMem + ((long)save.Souls - loadedSouls), 0L, (long)uint.MaxValue); UpdateSoulMem(); UpdateStatus(); };
        c1.Controls.Add(At(new DarkLabel { Text = "Soul memory (est.)", AutoSize = true, Font = new Font("Segoe UI", 10.5f) }, 14, 446));
        c1.Controls.Add(At(soulMem, 160, 442, 106));
        soulMem.Enabled = false; soulMem.ThousandsSeparator = true;
        tips.SetToolTip(soulMem, "Soul memory as it will be: the loaded value, plus or minus the souls you add or take away above (that part is written to the save), plus or minus the souls the level changes cost (an estimate only: nobody has confirmed the game counts levels this way, so that part is not written).");
        c1.Controls.Add(At(new DarkLabel { Text = "CHAR. TENDENCY", AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, 486));
        c1.Controls.Add(At(tendChar, 192, 482, 70));
        tendChar.ValueChanged += (s, e) => { if (loading) return; save.TendChar = (float)tendChar.Value; UpdateStatus(); };
        c1.Controls.Add(At(new DarkLabel { Text = "WORLD TENDENCY", AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, 528));
        for (int i = 0; i < 6; i++)
        {
            // shown in world order (Nexus, 1-x ... 5-x); the file stores them in a different order, so i is the file slot and the row is its place in this list
            int k = i, y = 554 + Array.IndexOf(new[] { 0, 1, 5, 3, 2, 4 }, i) * 32;
            tendArea[i] = At(Num(-200, 200, 1), 198, y, 64);
            c1.Controls.Add(At(new DarkLabel { Text = DesSave.TendNames[i], AutoSize = true }, 14, y + 4));
            c1.Controls.Add(tendArea[i]);
            tendArea[i].ValueChanged += (s, e) => { if (loading) return; save.TendAreas[k] = (float)tendArea[k].Value; UpdateStatus(); };
        }
        c1.Controls.Add(At(new DarkLabel { Text = "Positive = white, negative = black.", AutoSize = false, Size = new Size(248, 22), ForeColor = Colors.DisabledText, Font = new Font("Segoe UI", 8.5f) }, 14, 750));

        // ---- column 2: a WEAPONS box with the four hands, and a RINGS box under it
        var c2 = Col("WEAPONS", 226, 0);
        int yy = 40;
        foreach (var s in HandSlots)
        {
            c2.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, yy - 3));
            AddSlotBox(c2, s, 14, yy + 20, 198);
            var strip = At(new LevelStrip(), 14, yy + 50, 198);
            slotLevel[s.Index] = strip; c2.Controls.Add(strip);
            int idx = s.Index;
            strip.Changed += () => { RefreshSlotDisplay(idx); RefreshInventory(); UpdateStatus(); };
            yy += 146;
        }
        var c2b = StackBelow(c2, "RINGS", 40 + HandSlots.Length * 146 - 4, 0);
        yy = 40;
        foreach (var s in RingSlots)
        {
            c2b.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, yy - 3));
            AddSlotBox(c2b, s, 14, yy + 20, 198);
            yy += 56;
        }
        foreach (var box in new[] { c2, c2b })
        {
            var p = box;
            p.Resize += (s, e) => { foreach (Control c in p.Controls) if (c is SearchBox || c is LevelStrip) c.Width = p.Width - Px(28); };
        }

        // ---- column 3: an ARMOR box, and an ITEMS box (the five quick-item slots, each with a count) under it
        var c3 = Col("ARMOR", 262, 0);
        yy = 40;
        foreach (var s in ArmorSlots) { c3.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, yy - 3)); AddSlotBox(c3, s, 14, yy + 20, 234); yy += 80; }
        c3.Resize += (s, e) => { foreach (Control c in c3.Controls) if (c is SearchBox) c.Width = c3.Width - Px(28); };
        c3.Controls.Add(At(lblEquipLoad, 14, 40 + 3 * 80 + 58));
        var c3b = StackBelow(c3, "ITEMS", 40 + 3 * 80 + 56 + 32, 0);
        yy = 40;
        foreach (var s in ToolSlots)
        {
            c3b.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, yy - 3));
            c3b.Controls.Add(At(new DarkLabel { Text = "Count", AutoSize = true, ForeColor = Colors.DisabledText }, 180, yy - 3));
            AddSlotBox(c3b, s, 14, yy + 20, 156);
            var cnt = At(Num(1, 99, 0), 180, yy + 18, 68); toolCount[s.Index] = cnt; c3b.Controls.Add(cnt);
            int idx = s.Index;
            cnt.ValueChanged += (a, b) =>
            {
                if (loading) return;
                var it = save.Equip[idx]; if (it == null || it.Cat != 0x40000000) return;
                it.Count = (uint)cnt.Value;
                foreach (var o in toolCount.Keys.ToList()) RefreshSlotDisplay(o);   // another slot holding the same item shows the new count too
                RefreshInventory(keepSel: true); UpdateStatus();
            };
            yy += 84;
        }
        c3b.Resize += (s, e) =>
        {
            foreach (Control c in c3b.Controls) if (c is SearchBox sb) c.Width = c3b.Width - Px(28) - Px(80);
            foreach (var c in toolCount.Values) c.Left = c3b.Width - Px(14) - c.Width;
            foreach (Control c in c3b.Controls) if (c is DarkLabel l && l.Text == "Count") l.Left = c3b.Width - Px(14) - Px(68);
        };

        // ---- column 4: spells. A slot-based builder like the Mugen Monkey planner: each spell you pick uses its slots, and the
        //      number of empty dropdowns is the number of slots still free.
        var c4 = Col("SPELLS AND MIRACLES", 232, 0);
        spellPanel = c4;
        var c4b = StackBelow(c4, "AMMO", ColH - 12 - 148, 0);
        yy = 40;
        foreach (var s in AmmoSlots)
        {
            c4b.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, yy - 3));
            AddSlotBox(c4b, s, 14, yy + 20, 148);
            var ac = At(Num(1, AmmoMax, 0), 168, yy + 18, 46); ammoCount[s.Index] = ac; c4b.Controls.Add(ac);
            int aidx = s.Index;
            ac.ValueChanged += (a, b) =>
            {
                if (loading) return;
                var it = save.Equip[aidx]; if (!IsAmmo(it)) return;
                it.Count = (uint)Math.Clamp(ac.Value, 1, AmmoMax);
                RefreshAllSlotDisplays(); RefreshInventory(keepSel: true); UpdateStatus();
            };
            yy += 56;
        }
        c4b.Resize += (s, e) => { foreach (Control c in c4b.Controls) if (c is SearchBox) c.Width = c4b.Width - Px(28) - Px(54); foreach (var c in ammoCount.Values) c.Left = c4b.Width - Px(14) - c.Width; };
        var gold = Color.FromArgb(214, 178, 100);
        c4.Controls.Add(At(new DarkLabel { Text = "MAGIC", AutoSize = true, ForeColor = gold, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) }, 14, 34));
        c4.Controls.Add(At(lblMagicFree, 82, 38));
        c4.Controls.Add(At(magicHost, 14, 62, 272, 7 * SpellRow));
        c4.Controls.Add(At(lblMiracleTitle = new DarkLabel { Text = "MIRACLES", AutoSize = true, ForeColor = gold, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) }, 14, 272));
        c4.Controls.Add(At(lblMiracleFree, 100, 276));
        c4.Controls.Add(At(miracleHost, 14, 298, 272, 5 * SpellRow));
        c4.Controls.Add(At(lblLearnedTitle = new DarkLabel { Text = "LEARNED", AutoSize = true, ForeColor = gold, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) }, 14, 450));
        c4.Controls.Add(At(lblMemNote, 150, 455));
        c4.Controls.Add(At(learnBox, 14, 476, 190)); c4.Controls.Add(At(btnLearn, 210, 475, 76, 28));
        learnBox.Picked += e => learnPick = e;
        btnLearn.Click += (s, e) =>
        {
            if (learnPick == null) { Box(DarkMessageBoxIcon.Information, "Type in the box and pick a spell from the list first.", "Learn a spell"); return; }
            uint id = (uint)learnPick.Tag;
            if (!EnsureLearned(id)) return;
            var sp = save.Spells.First(x => x.Id == id); sp.FromPick = false;   // learned on purpose, so it stays even if it is never memorized
            RefreshSpells(); UpdateStatus();
        };
        spellList.ItemHeight = 26; spellList.Font = new Font("Segoe UI", 10f);
        c4.Controls.Add(At(spellList, 14, 510, 272, 62));
        c4.Resize += (s, e) =>
        {
            int w = c4.Width, h = c4.Height;
            foreach (var host in new[] { magicHost, miracleHost }) { host.Width = w - Px(28); foreach (Control c in host.Controls) c.Width = host.Width; }
            spellList.Width = w - Px(28);
            learnBox.Width = w - Px(28) - Px(86); btnLearn.Left = w - Px(14) - btnLearn.Width; lblMemNote.Left = w - Px(14) - lblMemNote.Width;
            LayoutSpells();
        };
        spellList.RemoveClicked += row =>
        {
            if (save == null || row >= shownSpells.Count) return;
            var sp = shownSpells[row];
            save.MemMagic.Remove(sp.Id); save.MemMiracle.Remove(sp.Id); loadedKnown.Remove(sp.Id);   // unlearning on purpose: it is no longer protected
            if (sp.IsNew) save.Spells.Remove(sp); else sp.Status = 1;   // a record the game already had stays, as "not learned"
            RefreshSpells(); UpdateStatus();
        };
        // Double-click a learned spell: memorize it in the first free slot, if the slots have room for it.
        spellList.DoubleClick += (s, e) =>
        {
            var sp = SelectedSpell(); if (sp == null || save == null || IsMem(sp.Id) || spellList.LastDownWasX) return;
            bool miracle = sp.Id >= 2000;
            var mem = miracle ? save.MemMiracle : save.MemMagic;
            int free = (int)save.SlotsTotal(miracle) - save.SlotsUsed(miracle);
            int cap = miracle ? DesSave.MemMiracleMax : DesSave.MemMagicMax;
            if (mem.Count >= cap || DesSave.CostOf(sp.Id) > free) return;
            mem.Add(sp.Id);
            RefreshSpells(); UpdateStatus();
        };

        // ---- column 5: inventory (the list takes all the spare height; the add-an-item block sits at the bottom)
        var c5 = Col("INVENTORY", 330, 0);
        invList.ItemHeight = 26; invList.Font = new Font("Segoe UI", 10.5f); invList.HorizontalScroll = false;
        c5.Controls.Add(At(invList, 12, 36, 306, 408));
        invList.SelectedIndicesChanged += (s, e) => OnInvSelect();
        var lblStack = At(new DarkLabel { Text = "Stack", AutoSize = true }, 14, 458); c5.Controls.Add(lblStack);
        c5.Controls.Add(At(invCount, 60, 454, 70));
        invCount.ValueChanged += (s, e) => { if (loading) return; var it = SelectedItem(); if (it != null) { LimitToBurden(it); it.Count = (uint)invCount.Value; RefreshAllSlotDisplays(); RefreshInventory(keepSel: true); UpdateStatus(); } };
        c5.Controls.Add(At(btnRemove, 210, 452, 108, 28));
        btnRemove.Click += (s, e) => { var it = SelectedItem(); if (it != null && !save.Equip.Contains(it)) { save.Items.Remove(it); RefreshInventory(); UpdateStatus(); } };
                c5.Controls.Add(At(invLevel, 12, 484, 306));
        c5.Controls.Add(At(lblBurden, 14, 540));
        invLevel.Changed += () => { RefreshInventory(keepSel: true); RefreshAllSlotDisplays(); UpdateStatus(); };
        var lblAdd = At(new DarkLabel { Text = "ADD AN ITEM", AutoSize = true, ForeColor = Color.FromArgb(214, 178, 100) }, 14, 564); c5.Controls.Add(lblAdd);
        foreach (var c in DesSave.Cats) addCat.Items.Add(c.Label);
        addCat.SelectedIndex = 3;
        c5.Controls.Add(At(addCat, 14, 592));
        addCat.SelectedIndexChanged += (s, e) => FillAddList();
        c5.Controls.Add(At(addSearch, 14, 626, 302));
        addSearch.Picked += e => addPick = e;
        var lblCount = At(new DarkLabel { Text = "Count", AutoSize = true }, 14, 666); c5.Controls.Add(lblCount);
        c5.Controls.Add(At(addCount, 66, 662, 70));
        c5.Controls.Add(At(btnAdd, 206, 660, 112, 28));
        btnAdd.Click += (s, e) => AddItem();
        var lblNote = At(new DarkLabel { Text = "Weapons are added at +0; use the level buttons after adding.", AutoSize = false, Size = new Size(302, 50), ForeColor = Colors.DisabledText, Font = new Font("Segoe UI", 8.5f) }, 14, 700); c5.Controls.Add(lblNote);
        var lblLegend = At(new DarkLabel { Text = "Gold = equipped", AutoSize = true, ForeColor = Color.FromArgb(226, 190, 110), Font = new Font("Segoe UI", 8f) }, 200, 6); c5.Controls.Add(lblLegend);
        c5.Resize += (s, e) =>
        {
            int w = c5.Width, h = c5.Height;
            lblLegend.Left = w - lblLegend.Width - Px(12);
            invList.Width = w - Px(24); invList.Height = Math.Max(Px(80), h - Px(36) - Px(326));
            lblStack.Top = h - Px(312); invCount.Top = h - Px(316); btnRemove.Top = h - Px(318); btnRemove.Left = w - Px(12) - btnRemove.Width;
            invLevel.Top = h - Px(286); invLevel.Width = w - Px(24);
            lblAdd.Top = h - Px(206); addCat.Top = h - Px(178); addSearch.Top = h - Px(144); addSearch.Width = w - Px(28);
            lblCount.Top = h - Px(104); addCount.Top = h - Px(108); btnAdd.Top = h - Px(110); btnAdd.Left = w - Px(14) - btnAdd.Width;
            lblNote.Top = h - Px(70); lblNote.Width = w - Px(28);
        };


        // ---- bottom bar
        bar.Controls.Add(At(btnSave, 12, 9, 170, 34));
        bar.Controls.Add(At(btnRevert, 192, 9, 160, 34));
        bar.Controls.Add(At(btnHistory, 362, 9, 170, 34));
        bar.Controls.Add(At(btnStock, 542, 9, 200, 34));
        bar.Controls.Add(At(lblStatus, 756, 18));
        btnHistory.Click += (s, e) => DoHistory();
        btnStock.Click += (s, e) => DoStockpile();
        outer.Controls.Add(body); outer.Resize += (s, e) => LayoutCols(); Controls.Add(outer); Controls.Add(bar); outer.BringToFront();
        bar.Controls.Add(lblZoom); bar.Resize += (s, e) => PlaceZoomLabel();
        btnSave.Click += (s, e) => DoSave();
        btnRevert.Click += (s, e) => { if (save != null && Box(DarkMessageBoxIcon.Warning, "Throw away every change you've made since opening the file?", "Undo all changes", DarkDialogButton.YesNo) == DialogResult.Yes) Bind(DesSave.Parse(save.Orig)); };
        btnAdd.Enabled = false;
        addSearch.SetDisplay("");
        FillAddList();
        SetEnabled(false);
        Controls.Add(overlay);
        CaptureDesign();
    }

    // Armor ids start with the piece type: 1 head, 2 chest, 3 hands, 4 legs (5 is hair, which has no slot here). A slot only takes its own type.
    bool FitsSlot(Slot s, uint id)
    {
        if (s.Cat == 0 && s.Index <= 5)
        {
            uint kind = id / 10000;   // weapon ids: 16xxxx arrows, 17xxxx bolts
            return s.Index < 4 ? kind != 16 && kind != 17 : kind == (s.Index == 4 ? 16u : 17u);
        }
        return s.Cat != 0x10000000 || (id / 100000 == (uint)(s.Index - 5) && FitsGender(id));
    }

    // Some armor is male-only or female-only (wikidot / demonssouls.com armor-sets pages). The piece number within a set is (id % 100000) / 100.
    // Male only: Shaman's (0, not head), Dark Silver (9), Saint's (12, not head), Ancient King's (11), Venerable Sage's (14).
    // Female only: Gold Mask (head 0), Silver Bracelets (hands 17), Rogue's (18, not head), Dull Gold (19), Binded (20), Old Ragged + Three-Cornered Hat (21).
    // Anything not listed (Silver Coronet, Official's Cap, Roaming sets) is offered to both because no source says otherwise.
    static readonly uint[] MaleOnlySets = { 9, 11, 14 }, FemaleOnlySets = { 19, 20, 21 };
    static bool IsMaleOnly(uint id) { uint t = id / 100000, n = id % 100000 / 100; return MaleOnlySets.Contains(n) || (t != 1 && (n == 0 || n == 12)); }
    static bool IsFemaleOnly(uint id) { uint t = id / 100000, n = id % 100000 / 100; return FemaleOnlySets.Contains(n) || (t == 1 && n == 0) || (t == 3 && n == 17) || (t != 1 && n == 18); }
    bool FitsGender(uint id) => save == null || (save.Body == 0 ? !IsMaleOnly(id) : !IsFemaleOnly(id));

    void AddSlotBox(Control parent, Slot s, int x, int y, int w)
    {
        var sb = At(new SearchBox(), x, y, w);
        slotBox[s.Index] = sb; parent.Controls.Add(sb);
        FillSlotList(s);
        sb.Picked += e => PickForSlot(s, e);
    }

    void FillSlotList(Slot s)
    {
        // "(none)" is pinned to the top. In weapon and armor slots it stands for the game's No Equipment item (see PickForSlot), which is not listed under its own name.
        var list = new List<Entry> { new("(none)", null) };
        list.AddRange(names.BaseItems(Names.KeyFor(s.Cat)).Where(kv => FitsSlot(s, kv.Key) && !IsNoEquipment(s.Cat, kv.Key)).Select(kv => new Entry(kv.Value, (s.Cat, kv.Key))));
        slotBox[s.Index].SetEntries(list);
    }

    // "No Equipment" can be equipped but is just an empty slot: it never shows in the inventory box.
    static bool IsNoEquipment(Item it) => IsNoEquipment(it.Cat, it.Id);
    static bool IsNoEquipment(uint cat, uint id) => (cat == 0 && id == NoWeaponId) || (cat == 0x10000000 && (id == 101700 || id == 201700 || id == 301500 || id == 401500));

    void SetEnabled(bool on) { foreach (Control c in body.Controls.Cast<Control>().Concat(bar.Controls.Cast<Control>())) if (c != btnOpen && c != lblFile && c != lblZoom) c.Enabled = on; }

    // ------------------------------------------------------------------ opening
    bool TryOpen(CharacterSave c)
    {
        try
        {
            var m = DesSave.Parse(File.ReadAllBytes(c.Newest));
            current = c; filePath = c.Newest; Bind(m); return true;
        }
        catch (Exception ex)
        {
            bool inUse = ex is IOException && !(ex is FileNotFoundException) && !(ex is DirectoryNotFoundException);
            Box(DarkMessageBoxIcon.Error, inUse
                ? "That file is being used by another program, most likely the game. Close Demon's Souls (and Soulbrandt) if it's running and try again, or load a different character."
                : "Couldn't read that file as a character: " + ex.Message + " Load a different character, or close the game if it's open and try again.", "Can't open that file");
            return false;
        }
    }

    bool ConfirmDiscard()
    {
        if (save == null || save.Changes(names.Name).Count == 0) return true;
        return Box(DarkMessageBoxIcon.Warning, $"You have unsaved changes to {save.Name}. Exit without saving them?", "Unsaved changes", DarkDialogButton.ExitCancel) == DialogResult.OK;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (save != null && e.CloseReason == CloseReason.UserClosing && !ConfirmDiscard()) { e.Cancel = true; WantsSelector = false; }
        base.OnFormClosing(e);
    }

    // ------------------------------------------------------------------ model <-> UI
    void Bind(DesSave m)
    {
        loading = true; save = m; loadedLevel = m.Level; SetEnabled(true);
        txtName.Text = m.Name; clsBox.SetDisplay(m.ClassName); lblGender.Text = m.Body == 0 ? "female" : "male";
        lblFile.Text = (current.IsCoop ? "[Co-op]  " : "") + filePath + (current.Files.Count > 1 ? "  +  " + string.Join("  +  ", current.Files.Take(current.Files.Count - 1).Select(Path.GetFileName)) : "") + "   (stage " + m.World + ")";
        // A character that is already below its class minimum (edited earlier) opens with the switch on, so nothing is changed behind your back.
        chkBelow.Checked = Enumerable.Range(0, 8).Any(i => m.Stats[i] < m.ClassMin(i));
        for (int i = 0; i < 8; i++)
        {
            statBase[i].Text = m.ClassMin(i).ToString();
            stat[i].Minimum = chkBelow.Checked ? 1 : m.ClassMin(i);
            stat[i].Value = Math.Clamp(m.Stats[i], (int)stat[i].Minimum, 99);
        }
        souls.Value = Math.Min(m.Souls, 999999999u);
        loadedMem = m.SoulMem; loadedSouls = m.Souls; soulMem.Enabled = false;
        tendChar.Value = Math.Clamp((decimal)m.TendChar, -200, 200);
        for (int i = 0; i < 6; i++) tendArea[i].Value = Math.Clamp((decimal)m.TendAreas[i], -200, 200);
        SyncSlots();
        loading = false;
        loadedKnown.Clear(); foreach (var sp in save.Spells.Where(x => x.Status == 3 || IsMem(x.Id))) loadedKnown.Add(sp.Id);
        foreach (var a in ArmorSlots) FillSlotList(a);   // the choices depend on the character's gender
        RefreshAllSlotDisplays(); RefreshInventory(); RefreshSpells(); UpdateAll();
        var wrong = ArmorSlots.Where(a => save.Equip[a.Index] is Item w && w.Cat == 0x10000000 && !FitsSlot(a, w.Id)).Select(a => $"{names.Name(save.Equip[a.Index])} in the {a.Label} slot ({(FitsGender(save.Equip[a.Index].Id) ? "wrong piece type" : save.Body == 0 ? "male-only armor on a female character" : "female-only armor on a male character")})").ToList();
        if (wrong.Count > 0) BeginInvoke(() => Box(DarkMessageBoxIcon.Warning, "This save has armor in the wrong slot: " + string.Join(", ", wrong) + ". That can make the character look broken in the game. Pick the right piece for each slot and save.", "Armor in the wrong slot"));
    }

    // Stats can't go below the class's starting value unless the switch is on. Turning it off (or changing class) raises anything below.
    void ApplyStatMins()
    {
        bool was = loading; loading = true;
        for (int i = 0; i < 8; i++)
        {
            statBase[i].Text = save.ClassMin(i).ToString();
            stat[i].Minimum = chkBelow.Checked ? 1 : save.ClassMin(i);
            if (stat[i].Value < stat[i].Minimum) stat[i].Value = stat[i].Minimum;
            save.Stats[i] = (int)stat[i].Value;
        }
        loading = was;
        SyncSlots(); RefreshSpells(); UpdateAll();
    }

    int loadedLevel;
    readonly DarkLabel lblLevelDiff = new() { AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
    void UpdateAll() { lblLevel.Text = save.Level.ToString(); UpdateLevelDiff(); UpdateSoulMem(); UpdateStatus(); }

    // Shows what soul memory would be at this level (loaded value +/- the souls the level change costs). Display only: nothing is written.
    void UpdateSoulMem()
    {
        long v = Math.Clamp(loadedMem + DesSave.SoulsBetween(loadedLevel, save.Level) + ((long)save.Souls - loadedSouls), (long)soulMem.Minimum, (long)soulMem.Maximum);
        bool was = loading; loading = true; soulMem.Value = v; loading = was;
    }

    // "+5 levels" in green / "-33 levels" in red: how far the level is from the one the character was loaded (or last saved) at.
    void UpdateLevelDiff()
    {
        int d = save == null ? 0 : save.Level - loadedLevel;
        lblLevelDiff.Text = d == 0 ? "" : $"{(d > 0 ? "+" : "-")}{Math.Abs(d)} level{(Math.Abs(d) == 1 ? "" : "s")}";
        lblLevelDiff.ForeColor = d > 0 ? Color.FromArgb(110, 205, 110) : Color.FromArgb(230, 100, 100);
        PlaceLevelDiff();
    }
    void PlaceLevelDiff()
    {
        lblLevelDiff.Size = lblLevelDiff.GetPreferredSize(Size.Empty);
        lblLevelDiff.Location = new Point(lblLevel.Left - lblLevelDiff.Width - Px(10), lblLevel.Top + (lblLevel.Height - lblLevelDiff.Height) / 2);
    }

    void UpdateStatus()
    {
        ShowBurden();
        int n = save.Changes(names.Name).Count;
        lblStatus.Text = n == 0 ? "No changes" : n + " change" + (n > 1 ? "s" : "") + " not saved";
        lblStatus.ForeColor = n == 0 ? Colors.DisabledText : Color.FromArgb(214, 178, 100);
    }

    void RefreshAllSlotDisplays() { foreach (var i in slotBox.Keys.ToList()) RefreshSlotDisplay(i); }

    void RefreshSlotDisplay(int idx)
    {
        var it = save.Equip[idx];
        slotBox[idx].SetDisplay(it == null || IsNoEquipment(it) ? "(none)" : names.Name(it));
        if (ammoCount.TryGetValue(idx, out var ac))
        {
            bool was = loading; loading = true;
            bool ammo = IsAmmo(it);
            ac.Enabled = ammo; ac.Value = ammo ? Math.Clamp(it.Count, 1, AmmoMax) : 1;
            loading = was;
        }
        if (toolCount.TryGetValue(idx, out var cnt))
        {
            bool was = loading; loading = true;
            bool goods = it != null && it.Cat == 0x40000000;
            cnt.Enabled = goods; cnt.Value = goods ? Math.Clamp(it.Count, 1, 99) : 1;
            loading = was;
        }
        if (slotLevel.TryGetValue(idx, out var strip)) strip.Bind(it != null && it.Id != NoWeaponId ? it : null, names);
    }

    void PickForSlot(Slot s, Entry e)
    {
        if (loading) return;
        if (e.Tag != null && !FitsSlot(s, ((ValueTuple<uint, uint>)e.Tag).Item2)) { RefreshSlotDisplay(s.Index); return; }   // e.g. boots are not a head piece
        Item item = null;
        if (e.Tag == null) // (none)
        {
            if (s.Cat == 0 && s.Index < 4) item = FindOrAdd(0, NoWeaponId);   // the ammo slots just stay empty
            else if (NoArmorId.TryGetValue(s.Index, out var na)) item = FindOrAdd(0x10000000, na);
        }
        else { var (cat, id) = ((uint, uint))e.Tag; item = FindOrAdd(cat, id); }
        var old = save.Equip[s.Index];
        save.Equip[s.Index] = item;
        // Clicking through choices must not leave a trail: an item that only exists because an earlier pick made it goes away again.
        if (old != null && old != item && old.FromPick && !save.Equip.Contains(old)) save.Items.Remove(old);
        RefreshSlotDisplay(s.Index); RefreshInventory(); UpdateStatus();
    }

    // The slot should point at an inventory record: reuse one with the same item, else create it.
    Item FindOrAdd(uint cat, uint id)
    {
        var it = save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id);
        if (it != null) return it;
        it = DesSave.NewItem(cat, id, 1); it.FromPick = true;
        save.Items.Add(it);
        return it;
    }

    // ------------------------------------------------------------------ inventory
    List<Item> shownItems = new();

    void RefreshInventory(bool keepSel = false)
    {
        var sel = keepSel ? SelectedItem() : null;
        loading = true;
        invList.Items.Clear(); shownItems = save.Items.Where(i => !IsNoEquipment(i)).ToList();
        foreach (var it in shownItems)
        {
            string cat = DesSave.Cats.Where(c => c.Code == it.Cat).Select(c => c.Label).DefaultIfEmpty("Other").First();
            bool eq = save.Equip.Contains(it);
            invList.Items.Add(new DarkListItem($"{names.Name(it)}{(it.Cat == 0x40000000 || IsAmmo(it) ? "  x" + it.Count : "")}   [{cat}]") { TextColor = eq ? Color.FromArgb(226, 190, 110) : Colors.LightText });
        }
        loading = false;
        if (sel != null && shownItems.Contains(sel)) { loading = true; invList.SelectItem(shownItems.IndexOf(sel)); loading = false; }
        OnInvSelect(); ShowBurden();
    }

    // Item burden: what the character carries (not equipped) against 70 + 2 x Vitality. Adding or enlarging a stack never goes past the limit.
    void ShowBurden()
    {
        if (save == null) return;
        if (!DesSave.HasWeights) { lblBurden.Text = ""; lblEquipLoad.Text = ""; return; }
        float b = save.Burden(); int max = save.MaxBurden;
        lblBurden.Text = $"Item burden  {b:0.0} / {max}";
        lblBurden.ForeColor = b > max ? Color.FromArgb(220, 100, 100) : b > max * 0.9 ? Color.FromArgb(226, 190, 110) : Colors.LightText;
        float e = save.EquipBurden(); int emax = save.MaxEquipBurden;
        lblEquipLoad.Text = $"Equip load  {e:0.0} / {emax}" + (e > emax ? "  (over: no sprint, rolls stagger)" : "");
        lblEquipLoad.ForeColor = e > emax ? Color.FromArgb(220, 100, 100) : e > emax * 0.7 ? Color.FromArgb(226, 190, 110) : Colors.LightText;
    }

    // Room left for more weight (a large number when there is no weight table to go by).
    float BurdenRoom() => DesSave.HasWeights ? save.MaxBurden - save.Burden() : float.MaxValue;

    // A stack being enlarged to the number in the box: cut it to what still fits.
    void LimitToBurden(Item it)
    {
        float w = DesSave.WeightOf(it.Cat, it.Id); if (w <= 0 || save.Equip.Contains(it)) return;
        long extra = (long)invCount.Value - it.Count; if (extra <= 0) return;
        long fit = (long)Math.Floor((BurdenRoom() + 0.0005f) / w);
        if (extra <= fit) return;
        loading = true; invCount.Value = Math.Max(it.Count, (uint)(it.Count + Math.Max(0, fit))); loading = false;
        Box(DarkMessageBoxIcon.Information, $"That would take the item burden past {save.MaxBurden} (70 + 2 x Vitality {save.Stats[0]}). Raise Vitality or put things in Thomas's stockpile first.", "Item burden");
    }

    Item SelectedItem() => invList.SelectedIndices.Count > 0 && invList.SelectedIndices[0] < shownItems.Count ? shownItems[invList.SelectedIndices[0]] : null;

    void OnInvSelect()
    {
        if (loading && false) return;
        var it = SelectedItem();
        bool was = loading; loading = true;
        invCount.Enabled = it != null && (it.Cat == 0x40000000 || IsAmmo(it));
        invCount.Value = it != null && (it.Cat == 0x40000000 || IsAmmo(it)) ? Math.Clamp(it.Count, 1, 99) : 1;
        btnRemove.Enabled = it != null && !save.Equip.Contains(it);
        invLevel.Bind(it != null && it.Cat == 0 && it.Id != NoWeaponId ? it : null, names);
        loading = was;
    }

    void FillAddList()
    {
        int ci = addCat.SelectedIndex < 0 ? 3 : addCat.SelectedIndex;
        var c = DesSave.Cats[ci];
        addSearch.SetEntries(names.BaseItems(c.Key).Where(kv => !IsNoEquipment(c.Code, kv.Key) && (c.Code != 0x10000000 || (kv.Key / 100000 <= 4 && FitsGender(kv.Key)))).Select(kv => new Entry(kv.Value, (c.Code, kv.Key))));
        addSearch.SetDisplay(""); addPick = null; btnAdd.Enabled = true;
        addCount.Enabled = c.Code == 0x40000000;
    }

    void AddItem()
    {
        if (addPick == null) { Box(DarkMessageBoxIcon.Information, "Type in the box and pick an item from the list first.", "Add an item"); return; }
        var (cat, id) = ((uint, uint))addPick.Tag;
        uint count = cat == 0x40000000 ? (uint)addCount.Value : 1;
        {
            var have = cat == 0x40000000 ? save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id) : null;
            uint added = have != null ? Math.Min(99, have.Count + count) - have.Count : count;
            if (have == null && save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id && x.FromPick) != null) added = 0;   // already carried
            float w = DesSave.StackWeight(cat, id, added);
            if (w > BurdenRoom() + 0.0005f)
            {
                Box(DarkMessageBoxIcon.Information, $"That is {w:0.#} more weight and there is room for {Math.Max(0, BurdenRoom()):0.#}: the item burden limit is {save.MaxBurden} (70 + 2 x Vitality {save.Stats[0]}). Raise Vitality, carry less, or put it in Thomas's stockpile.", "Item burden");
                return;
            }
        }
        Item it;
        if (cat == 0x40000000 && save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id) is Item ex) { ex.Count = Math.Min(99, ex.Count + count); ex.FromPick = false; it = ex; }
        else if (save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id && x.FromPick) is Item had) { had.FromPick = false; it = had; }   // already there from a slot pick: now it is kept on purpose
        else { it = DesSave.NewItem(cat, id, count); save.Items.Add(it); }
        addPick = null; addSearch.SetDisplay("");
        RefreshInventory();
        int at = shownItems.IndexOf(it);   // the list leaves out No Equipment, so its rows are not save.Items positions
        loading = true; if (at >= 0) invList.SelectItem(at); loading = false; OnInvSelect();
        UpdateStatus();
    }

    // ------------------------------------------------------------------ spells
    // Spells the character already knew when the file was loaded (learned, or memorized like a class's starting spell). Swapping them out of a slot never un-learns them.
    readonly HashSet<uint> loadedKnown = new();
    bool IsMem(uint id) => save.MemMagic.Contains(id) || save.MemMiracle.Contains(id);
    Spell SelectedSpell() => spellList.SelectedIndices.Count > 0 && spellList.SelectedIndices[0] < shownSpells.Count ? shownSpells[spellList.SelectedIndices[0]] : null;
    string SpellName(uint id) => names.Table("spells").TryGetValue(id, out var n) ? n : "Spell " + id;
    string SpellLabel(uint id) => SpellName(id) + "   (" + DesSave.CostOf(id) + (DesSave.CostOf(id) == 1 ? " slot)" : " slots)");
    IEnumerable<uint> SpellsOf(bool miracle) => names.Table("spells").Keys.Where(i => miracle ? i >= 2000 : i >= 1000 && i < 2000)
        .OrderBy(i => DesSave.SortKey.TryGetValue(i, out var k) ? k : 99u).ThenBy(i => i);

    // Picking a spell in the builder also makes sure the character has learned it.
    bool EnsureLearned(uint id)
    {
        var sp = save.Spells.FirstOrDefault(x => x.Id == id);
        if (sp != null) { if (sp.Status != 3 && !sp.FromPick) { sp.FromPick = true; sp.OrigStatus = sp.Status; } sp.Status = 3; return true; }
        if (save.Spells.Count >= DesSave.SpellMax) { Box(DarkMessageBoxIcon.Warning, "The spell list is full.", "Spells"); return false; }
        save.Spells.Add(new Spell { Id = id, Status = 3, Sort = DesSave.SortKey.TryGetValue(id, out var k) ? k : 99, IsNew = true, FromPick = true });
        return true;
    }

    // One dropdown per memorized spell (swap it or choose "(empty)"), then one empty dropdown per free slot.
    void RebuildBuilder(Panel host, bool miracle, DarkLabel lblFree)
    {
        var mem = miracle ? save.MemMiracle : save.MemMagic;
        int total = (int)save.SlotsTotal(miracle), used = save.SlotsUsed(miracle), free = Math.Max(0, total - used);
        int cap = miracle ? DesSave.MemMiracleMax : DesSave.MemMagicMax;
        lblFree.Text = $"{free}/{total} free  ({(miracle ? "Faith" : "Int")} {save.Stats[miracle ? 6 : 1]})";
        lblFree.ForeColor = free == 0 ? Colors.DisabledText : Colors.LightText;
        foreach (var c in host.Controls.Cast<Control>().ToList()) { host.Controls.Remove(c); c.Dispose(); }
        int rows = mem.Count + Math.Min(free, Math.Max(0, cap - mem.Count));
        for (int r = 0; r < rows; r++)
        {
            bool filled = r < mem.Count; uint cur = filled ? mem[r] : 0;
            int room = free + (filled ? DesSave.CostOf(cur) : 0);
            var ids = new List<uint?> { null };
            var cb = new DarkComboBox { Location = new Point(0, r * Px(SpellRow)), Width = host.Width, Font = Font };
            host.Controls.Add(cb);   // add first: the control paints its text from the selection once it is in the window
            cb.Items.Add(filled ? "(empty this slot)" : "(choose a spell)");
            if (filled) { cb.Items.Add(SpellLabel(cur)); ids.Add(cur); }
            foreach (var o in SpellsOf(miracle).Where(i => !mem.Contains(i) && DesSave.CostOf(i) <= room)) { cb.Items.Add(SpellLabel(o)); ids.Add(o); }
            cb.SelectedIndex = filled ? 1 : 0;
            int row = r; bool wasFilled = filled;
            cb.SelectedIndexChanged += (s, e) =>
            {
                if (loading || cb.SelectedIndex < 0) return;
                var pick = ids[cb.SelectedIndex];
                BeginInvoke(() => OnBuilderPick(mem, row, wasFilled, pick));   // after this dropdown finishes closing
            };
            cb.Invalidate();
        }
    }

    void OnBuilderPick(List<uint> mem, int row, bool filled, uint? pick)
    {
        if (save == null) return;
        if (pick == null) { if (filled) mem.RemoveAt(row); }
        else
        {
            if (!EnsureLearned(pick.Value)) { RefreshSpells(); return; }
            if (filled) mem[row] = pick.Value; else mem.Add(pick.Value);
        }
        RefreshSpells(); UpdateStatus();
    }

    // Slot totals come only from Intelligence (magic) and Faith (miracles), as in the game. They are never edited on their own.
    void SyncSlots()
    {
        save.SpellSlots = (uint)DesSave.SlotsFromStat(save.Stats[1], false);
        save.MiracleSlots = (uint)DesSave.SlotsFromStat(save.Stats[6], true);
        // A lower stat can no longer hold everything that is memorized: drop the most recently memorized spells until it fits.
        while (save.SlotsUsed(false) > save.SpellSlots && save.MemMagic.Count > 0) save.MemMagic.RemoveAt(save.MemMagic.Count - 1);
        while (save.SlotsUsed(true) > save.MiracleSlots && save.MemMiracle.Count > 0) save.MemMiracle.RemoveAt(save.MemMiracle.Count - 1);
    }

    // The rows under MAGIC and MIRACLES are only as many as the character has slots; what follows moves up to fill the room, so the LEARNED list gets the rest.
    void LayoutSpells()
    {
        if (spellPanel == null || lblMiracleTitle == null) return;
        int mr = magicHost.Controls.Count, rr = miracleHost.Controls.Count;
        magicHost.Height = Px(mr * SpellRow);
        int y = 62 + mr * SpellRow + 6;
        lblMiracleTitle.Top = Px(y); lblMiracleFree.Top = Px(y + 4); miracleHost.Top = Px(y + 26); miracleHost.Height = Px(rr * SpellRow);
        y += 26 + rr * SpellRow + 8;
        lblLearnedTitle.Top = Px(y); lblMemNote.Top = Px(y + 5); learnBox.Top = Px(y + 26); btnLearn.Top = Px(y + 25);
        spellList.Top = Px(y + 60);
        spellList.Height = Math.Max(Px(60), spellPanel.Height - spellList.Top - Px(14));
    }

    void RefreshSpells()
    {
        bool was = loading; loading = true;
        // A spell that was learned only so it could be memorized goes back as it was once it is no longer memorized.
        foreach (var gone in save.Spells.Where(x => x.FromPick && !IsMem(x.Id)).ToList())
        {
            if (gone.IsNew) save.Spells.Remove(gone); else { gone.Status = gone.OrigStatus; gone.FromPick = false; }
        }
        // A spell known from the start (Jenna's Soul Arrow is only memorized, its record says "not learned") is written as learned once it leaves a slot.
        foreach (var k in save.Spells.Where(x => x.Status != 3 && !IsMem(x.Id) && loadedKnown.Contains(x.Id))) k.Status = 3;
        var learnedNow = save.Spells.Where(x => x.Status == 3 || IsMem(x.Id)).Select(x => x.Id).ToHashSet();
        learnBox.SetEntries(SpellsOf(false).Concat(SpellsOf(true)).Where(i => !learnedNow.Contains(i)).Select(i => new Entry(SpellName(i) + (i >= 2000 ? "   (miracle)" : "   (magic)"), i)));
        learnPick = null; learnBox.SetDisplay("");
        RebuildBuilder(magicHost, false, lblMagicFree);
        RebuildBuilder(miracleHost, true, lblMiracleFree);
        spellList.Items.Clear(); // A spell is known when its record says learned (3) or when it is memorized: a class's starting spell (Jenna's Soul Arrow)
        // is memorized while its record still says 1.
        shownSpells = save.Spells.Where(s => s.Status == 3 || IsMem(s.Id)).ToList();
        foreach (var s in shownSpells) spellList.Items.Add(new DarkListItem(SpellName(s.Id) + (IsMem(s.Id) ? "  *" : "")));
        LayoutSpells();
        loading = was;
    }

    // ------------------------------------------------------------------ save
    // Backups live in the user's app data, so they survive replacing or deleting the program folder. Backups that older versions
    // made next to the program are still listed.
    static string BackupDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "Backups");
    static string[] BackupDirs => new[] { BackupDir, Path.Combine(AppContext.BaseDirectory, "Backups") };

    // Backups of coop characters carry a prefix, so a co-op file never shares a name with a normal one.
    string BackupPrefix => current != null && current.IsCoop ? "coop_" : "";

    bool GameOpen() => (current?.InLibrary == true || filePath.Contains("Soulbrandt", StringComparison.OrdinalIgnoreCase)) && Process.GetProcessesByName("Soulbrandt").Length > 0;

    // Write outBytes to every file of this character (both generations). Every file is copied into Backups first (dated, and checked), and only
    // then replaced, oldest first so the newest file stays the newest. Each result is read back and compared. Returns the backups' paths.
    List<string> SafeWriteAll(byte[] outBytes)
    {
        Directory.CreateDirectory(BackupDir);
        var backups = new List<string>();
        foreach (var f in current.Files)
        {
            string backup; var at = DateTime.Now;
            do { backup = Path.Combine(BackupDir, $"{BackupPrefix}{Path.GetFileNameWithoutExtension(f)}_{at:yyyy-MM-dd_HH-mm-ss}{Path.GetExtension(f)}"); at = at.AddSeconds(1); }
            while (File.Exists(backup));   // two backups in the same second get consecutive stamps
            File.Copy(f, backup, overwrite: false);
            if (!SHA256.HashData(File.ReadAllBytes(backup)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(f)))) throw new IOException("The backup of " + Path.GetFileName(f) + " doesn't match the original, so nothing was changed.");
            backups.Add(backup);
        }
        foreach (var f in current.Files)
        {
            string tmp = f + ".editor-tmp";
            File.WriteAllBytes(tmp, outBytes);
            File.Move(tmp, f, overwrite: true);
            if (!File.ReadAllBytes(f).SequenceEqual(outBytes)) throw new IOException("The saved file " + Path.GetFileName(f) + " doesn't match what was written. Restore from: " + backups[current.Files.IndexOf(f)]);
        }
        return backups;
    }

    // Backups of this character, newest first: made from either of its files, and the character inside has the same name.
    List<BackupVersion> LoadVersions()
    {
        var found = new List<BackupVersion>();
        string who = null;
        try { who = DesSave.Parse(File.ReadAllBytes(filePath)).Name; } catch (Exception) { }
        foreach (var file in current.Files)
        {
            string stem = BackupPrefix + Path.GetFileNameWithoutExtension(file), ext = Path.GetExtension(file);
            foreach (var f in BackupDirs.Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, stem + "_*" + ext)))
            {
                var m = System.Text.RegularExpressions.Regex.Match(Path.GetFileNameWithoutExtension(f), @"^" + System.Text.RegularExpressions.Regex.Escape(stem) + @"_(\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d)$");
                if (!m.Success || !DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd_HH-mm-ss", null, System.Globalization.DateTimeStyles.None, out var when)) continue;
                try { var s = DesSave.Parse(File.ReadAllBytes(f)); if (who == null || s.Name == who) found.Add(new BackupVersion(f, when, s)); }
                catch (Exception) { }   // not a character file: leave it out
            }
        }
        return found.OrderByDescending(v => v.When).ToList();
    }

    void DoHistory()
    {
        if (save == null || filePath == null) return;
        var versions = LoadVersions();
        if (versions.Count == 0) { Box(DarkMessageBoxIcon.Information, "There are no saved versions of this character yet. The editor keeps a dated copy of the file every time you save.", "Version history"); return; }
        byte[] now;
        try { now = File.ReadAllBytes(filePath); }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Can't read the character file: " + ex.Message, "Version history"); return; }
        List<string> Diff(BackupVersion v) { var b = DesSave.Parse(File.ReadAllBytes(v.File)); b.Orig = now; return b.Changes(names.Name); }
        using var dlg = new HistoryDialog(save.Name, versions, Diff);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Chosen == null) return;
        var pick = dlg.Chosen;
        if (GameOpen()) { Box(DarkMessageBoxIcon.Error, "Soulbrandt is running. Close the game first, or it can overwrite the file.", "Game is open"); return; }
        string unsaved = save.Changes(names.Name).Count > 0 ? "\n\nYour unsaved changes in the editor will be lost." : "";
        string both = current.Files.Count > 1 ? " Both save files of this character are set to that version." : "";
        if (Box(DarkMessageBoxIcon.Warning, $"Revert {save.Name} to the version from {pick.When:yyyy-MM-dd HH:mm:ss}?{both}\n\nThe files as they are now are backed up first, so you can undo this from Version history.{unsaved}", "Revert to older version", DarkDialogButton.YesNo) != DialogResult.Yes) return;
        try
        {
            var bytes = File.ReadAllBytes(pick.File);
            DesSave.Parse(bytes);   // must still read as a character file
            var backups = SafeWriteAll(bytes);
            Bind(DesSave.Parse(bytes));
            lblStatus.Text = $"Reverted to {pick.When:yyyy-MM-dd HH:mm:ss}. Previous file backed up as " + Path.GetFileName(backups[^1]);
            lblStatus.ForeColor = Color.FromArgb(143, 184, 122);
        }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Revert failed: " + ex.Message, "Version history"); }
    }

    // Stockpile Thomas: move things between the character and his box, or add to or remove from the box.
    void DoStockpile()
    {
        if (save == null) return;
        using var dlg = new StockpileDialog(save, names);
        dlg.ShowDialog(this);
        if (dlg.Changed) { RefreshInventory(true); UpdateStatus(); }
    }

    // Returns true when the changes were written.
    bool DoSave()
    {
        var changes = save.Changes(names.Name);
        if (changes.Count == 0) { Box(DarkMessageBoxIcon.Information, "Nothing has changed.", "Save"); return false; }
        if (GameOpen())
        {
            Box(DarkMessageBoxIcon.Error, "Soulbrandt is running. Close the game first, or it can overwrite your edit.", "Game is open"); return false;
        }
        byte[] outBytes;
        try { outBytes = save.Serialize(); DesSave.Parse(outBytes); }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Can't build the file: " + ex.Message, "Save"); return false; }

        string shown = string.Join("\n", changes.Take(8)) + (changes.Count > 8 ? $"\n...and {changes.Count - 8} more" : "");
        string where = current.Files.Count > 1 ? "Write this to both save files of this character?\n" + string.Join("\n", current.Files.AsEnumerable().Reverse()) : "Overwrite this file?\n" + filePath;
        var ask = Box(DarkMessageBoxIcon.Warning,
            $"{where}\n\n{shown}\n\nA dated copy of each current file goes into:\n{BackupDir}", "Confirm save", DarkDialogButton.YesNo);
        if (ask != DialogResult.Yes) return false;

        try
        {
            var backups = SafeWriteAll(outBytes);
            Bind(DesSave.Parse(outBytes));
            lblStatus.Text = (current.Files.Count > 1 ? $"Saved to {current.Files.Count} files. " : "Saved. ") + "Backup: " + Path.GetFileName(backups[^1]);
            lblStatus.ForeColor = Color.FromArgb(143, 184, 122);
            return true;
        }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Save failed: " + ex.Message, "Save"); return false; }
    }
}
