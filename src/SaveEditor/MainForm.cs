using System.Diagnostics;
using System.Drawing;
using System.Security.Cryptography;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

public class MainForm : DarkForm, DarkUI.Config.IZoomHost
{
    double DarkUI.Config.IZoomHost.ZoomFactor => zoom;
    // ---- editable equipment slots (index into the file's 17 equipped-item slots). Layout follows the in-game screen.
    record Slot(int Index, string Label, uint Cat);
    static readonly Slot[] HandSlots = { new(1, "Rt Hand 1", 0), new(0, "Lt Hand 1", 0), new(2, "Rt Hand 2", 0), new(3, "Lt Hand 2", 0) };
    static readonly Slot[] AmmoSlots = { new(4, "Arrows", 0), new(5, "Bolts", 0) };
    static readonly Slot[] RingSlots = { new(11, "Ring 1", 0x20000000), new(12, "Ring 2", 0x20000000) };
    static readonly Slot[] ArmorSlots = { new(6, "Head", 0x10000000), new(7, "Chest", 0x10000000), new(8, "Hands", 0x10000000), new(9, "Legs", 0x10000000) };
    static readonly Slot[] ToolSlots = { new(13, "Item 1", 0x40000000), new(14, "Item 2", 0x40000000), new(15, "Item 3", 0x40000000), new(16, "Item 4", 0x40000000), new(17, "Item 5", 0x40000000) };
    const uint NoWeaponId = DesSave.NoWeaponId;   // the game's "No Equipment" weapon (empty hand)
    internal static readonly Color GoldColor = Color.FromArgb(214, 178, 100);   // section titles, slot labels, the soul level
    // Empty armor slots hold a real "No Equipment" armor record (not a blank slot); a blank slot makes the character invisible.
    static readonly Dictionary<int, uint> NoArmorId = new() { { 6, DesSave.NoArmorIds[0] }, { 7, DesSave.NoArmorIds[1] }, { 8, DesSave.NoArmorIds[2] }, { 9, DesSave.NoArmorIds[3] } };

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
    readonly DarkLabel lblLevel = new() { AutoSize = true, Font = new Font("Georgia", 16f, FontStyle.Bold), ForeColor = GoldColor };
    readonly DarkNumericUpDown[] stat = new DarkNumericUpDown[8];
    readonly DarkLabel[] statBase = new DarkLabel[8];
    readonly DarkNumericUpDown souls = Num(0, 999999999, 0);
    readonly DarkNumericUpDown soulMem = Num(-9000000000m, 4294967295m, 0);   // read-only: what soul memory would be at the current level
    readonly ToolTip tips = new() { InitialDelay = 400, AutoPopDelay = 12000 };
    long loadedMem, loadedSouls;
    readonly DarkNumericUpDown tendChar = Num(-200, 200, 1);
    readonly DarkNumericUpDown[] tendArea = new DarkNumericUpDown[7];
    readonly Dictionary<int, SearchBox> slotBox = new();
    // The most arrows or bolts one stack holds. No source states it (the wikis list no limit, and the game's weapon table leaves its "maxBulletNum" at 0): 99 is the
    // same limit the quick items have, and it is a single number to change here once it is known.
    public const int AmmoMax = 99;
    readonly Dictionary<int, DarkNumericUpDown> ammoCount = new();   // the stack size of the ammo in the arrow and bolt slots
    static bool IsAmmo(Item it) => it != null && DesSave.IsAmmoId(it.Cat, it.Id);
    readonly Dictionary<int, DarkNumericUpDown> toolCount = new();   // the stack size of the item in each quick-item slot
    readonly Dictionary<int, LevelStrip> slotLevel = new();
    readonly DarkListView invList = new();
    readonly DarkNumericUpDown invCount = Num(1, 99, 0);
    readonly DarkButton btnRemove = new() { Text = "Remove" };
    readonly KindFilter addCat = new("addfilter.main");   // which kinds the add list shows
    readonly SearchBox addSearch = new();
    readonly DarkNumericUpDown addCount = Num(1, 99, 0);
    readonly DarkButton btnAdd = new() { Text = "Add" };
    readonly DarkLabel lblBurden = new() { AutoSize = false, Text = "", Font = new Font("Segoe UI", 8.5f), BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft }, lblEquipLoad = new() { AutoSize = true, Text = "" };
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
    Action memorizeSelected = () => { };
    // The menu bar (File, Edit, View, Help) is part of the drawn layout: it scales with the rest.
    readonly MenuStrip menu = new() { Dock = DockStyle.Top, AutoSize = false, GripStyle = ToolStripGripStyle.Hidden, Renderer = new DarkMenuRenderer(), BackColor = DarkUI.Config.Colors.GreyBackground, ForeColor = DarkUI.Config.Colors.LightText, Padding = new Padding(6, 2, 0, 2) };
    readonly Font menuFont = new("Segoe UI", 9.5f);
    bool closingForUpdate;   // the update is about to be installed: close without asking again
    Entry addPick;
    readonly SpellListView spellList = new();
    readonly Panel magicHost = new(), miracleHost = new();
    readonly DarkLabel lblMagicFree = new() { AutoSize = true }, lblMiracleFree = new() { AutoSize = true };
    List<Spell> shownSpells = new();
    readonly SearchBox learnBox = new();
    readonly DarkButton btnLearn = new() { Text = "Learn" };
    readonly DarkButton btnLearnAll = new() { Text = "Learn all" }, btnUnlearnAll = new() { Text = "Unlearn all" };
    readonly DarkLabel lblMemNote = new() { Text = "* Currently Memorized", AutoSize = true, ForeColor = Colors.DisabledText, Font = new Font("Segoe UI", 8f) };
    Entry learnPick;

    static DarkNumericUpDown Num(decimal min, decimal max, int dec) => new() { Minimum = min, Maximum = max, DecimalPlaces = dec, Width = 80, TextAlign = HorizontalAlignment.Right };

    public MainForm(string path) : this(path == null ? null : SaveLibrary.ForPath(path)) { }

    public static bool OpenStockpileOnStart;

    // The editor window that is open, for a bug report made after an unexpected error.
    internal static MainForm Active;

    public MainForm(CharacterSave start)
    {
        startChar = start; AppIcon.Apply(this);
        Active = this; FormClosed += (s, e) => { if (Active == this) Active = null; };
        // Help > Check for updates when the editor opens (on unless switched off), at most about once a day.
        Shown += (s, e) =>
        {
            bool due = !DateTime.TryParse(EditorSettings.Get("updates.last"), null, System.Globalization.DateTimeStyles.RoundtripKind, out var last) || DateTime.UtcNow - last > TimeSpan.FromHours(20);
            if (EditorSettings.Get("updates.auto") != "0" && due) BeginInvoke(new Action(() => CheckForUpdates(true)));
        };
        if (OpenStockpileOnStart) Shown += (s, e) => BeginInvoke(new Action(() => { OpenStockpileOnStart = false; DoStockpile(); }));
        Text = "Soulbrandt Save Editor  -  Demon's Souls";
        // The layout is drawn once at a fixed design size and scaled as a whole: dragging the window keeps its shape and everything grows or shrinks with it.
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        double z0 = StartZoom();
        ClientSize = new Size((int)Math.Round(DesignW * z0), (int)Math.Round(DesignH * z0));
        StartPosition = FormStartPosition.CenterScreen;
        // It opens the way it was left: the same place (when that is still on a screen) and size, maximized if it was.
        if (EditorSettings.GetInt("main.x") is int sx && EditorSettings.GetInt("main.y") is int sy
            && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(sx, sy, 120, 60))))
        {
            StartPosition = FormStartPosition.Manual;
            var swa = Screen.FromPoint(new Point(sx + 60, sy + 30)).WorkingArea;
            if (EditorSettings.GetInt("main.w") is int sw && EditorSettings.GetInt("main.h") is int sh0 && sw >= DesignW * MinZoom && sh0 >= DesignH * MinZoom
                && double.TryParse(EditorSettings.Get("main.s"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ms) && Math.Abs(ms - UiScale.Value) < 0.002)
                ClientSize = new Size(Math.Min(sw, swa.Width - EstFrameW), Math.Min(sh0, swa.Height - EstFrameH));
            else
            {
                double zs = Bound(UiScale.Value, MaxZoomFor(swa, EstFrameW, EstFrameH));
                ClientSize = new Size((int)Math.Round(DesignW * zs), (int)Math.Round(DesignH * zs));
            }
            Location = new Point(Math.Max(swa.Left - 8, Math.Min(sx, swa.Right - Width + 8)), Math.Max(swa.Top, Math.Min(sy, swa.Bottom - Height + 8)));
        }
        // The game data is ready by now (Program runs EnsureGameData before the character list).
        if (ExistingNamesPath() is string namesPath && GameData.Weapons.Count > 0) InitNames(namesPath);
        else Load += (sender, e) => Close();
    }

    // Before anything else, the character list included. Everything about the game comes from the user's own copy of it: names.json and
    // gamedata.json, made once from the game folder. An older gamedata.json is made again from the folder Soulbrandt runs the game from. False
    // when there is no game folder to read: the editor then doesn't run.
    public static bool EnsureGameData()
    {
        var namesPath = ExistingNamesPath();
        return namesPath != null && (GameData.Load() || RebuildGameData()) || SetupGame(namesPath != null);
    }

    // A message before any window of the editor is open: in the middle of the screen.
    static DialogResult Ask(DarkMessageBoxIcon icon, string message, string caption, DarkDialogButton buttons = DarkDialogButton.Ok)
    {
        using var d = new DarkMessageBox(message, caption, icon, buttons) { StartPosition = FormStartPosition.CenterScreen, MaximumWidth = 480 };
        return d.ShowDialog();
    }

    // An older gamedata.json (this version reads more from the game): made again from the folder Soulbrandt runs the game from, if there is one.
    static bool RebuildGameData()
    {
        var usr = NamesBuilder.SoulbrandtGameFolders().Select(GameData.FindUsrDir).FirstOrDefault(u => u != null);
        return usr != null && BuildDialog.Run(null, new[] { TablesStep(usr) }, out _);
    }

    static BuildDialog.Step TablesStep(string usr) => new("Reading the game's tables", 4, report =>
    {
        GameData.Build(usr, report);
        if (!GameData.Load()) throw new InvalidDataException("the game's tables didn't read back.");
    });

    void InitNames(string namesPath)
    {
        names = Names.Load(namesPath);
        DesSave.SpellNamer = SpellName;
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

    // First run (or a version that reads more from the game): the item names and the game's tables are read once from the user's own copy of
    // the game. Soulbrandt's log says which folder it runs the game from, so that is offered first; the user can point to another game folder.
    static bool SetupGame(bool update)
    {
        string intro = (update
            ? "This version of the editor reads more from your own copy of Demon's Souls (upgrade limits, class stats, item rules and more)."
            : "The editor needs item names and game data. It reads them from your own copy of Demon's Souls; nothing from the game is included with the program.")
            + " This is done once: afterwards the game folder isn't needed again, unless a later version of the editor reads something new from it.";
        string folder = null, auto = NamesBuilder.SoulbrandtGameFolders().FirstOrDefault(IsGameFolder);
        if (auto != null)
        {
            if (Ask(DarkMessageBoxIcon.Information, intro + "\n\nSoulbrandt runs the game from:\n" + auto + "\n\nRead from there? (No lets you pick a folder yourself.)", "Game data needed", DarkDialogButton.YesNo) == DialogResult.Yes) folder = auto;
        }
        else Ask(DarkMessageBoxIcon.Information, intro + "\n\nNext, choose your Demon's Souls game folder (the one that contains PS3_GAME).", "Game data needed");
        while (folder == null)
        {
            using var dlg = new FolderBrowserDialog { Description = "Choose your Demon's Souls game folder (the one that contains PS3_GAME)", UseDescriptionForTitle = true, ShowNewFolderButton = false };
            if (dlg.ShowDialog() != DialogResult.OK) return false;
            Cursor.Current = Cursors.WaitCursor; bool ok = IsGameFolder(dlg.SelectedPath); Cursor.Current = Cursors.Default;
            if (ok) folder = dlg.SelectedPath;
            else if (Ask(DarkMessageBoxIcon.Warning, "That isn't a Demon's Souls game folder. The editor needs the folder that contains PS3_GAME, with USRDIR\\msg and USRDIR\\param inside. Try another folder?", "Not found", DarkDialogButton.YesNo) != DialogResult.Yes) return false;
        }
        // When the bar completes the editor carries on (to the character list); nothing more to click.
        Dictionary<string, Dictionary<uint, string>> tables = null;
        var outPath = NamesPathToWrite();
        var steps = new[]
        {
            new BuildDialog.Step("Reading item names", 3, _ => tables = NamesBuilder.Read(NamesBuilder.FindItemText(folder).File)),
            new BuildDialog.Step("Saving item names", 1, _ => NamesBuilder.Write(tables, outPath)),
            TablesStep(GameData.FindUsrDir(folder)),
        };
        if (!BuildDialog.Run(null, steps, out var error)) { Ask(DarkMessageBoxIcon.Error, "Couldn't read the game files: " + error.Message, "Game data"); return false; }
        return true;
    }

    static bool IsGameFolder(string folder) => NamesBuilder.FindItemText(folder) != null && GameData.FindUsrDir(folder) != null;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (names == null) return;
        MinimumSize = new Size(Width - ClientSize.Width + (int)(DesignW * MinZoom), Height - ClientSize.Height + (int)(DesignH * MinZoom));
        SetZoom(Math.Min(ClientSize.Width / (double)DesignW, ClientSize.Height / (double)DesignH), true);
        ready = true; lastWindow = Size;
        UiScale.Changed += OnScale;
        if (EditorSettings.GetInt("main.max") == 1) WindowState = FormWindowState.Maximized;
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
    // Ctrl + / Ctrl - change the shared scale (UiScale) that every window follows, Ctrl 0 goes back to the default. The last size is remembered.
    const int DesignW = 1398, DesignH = 934 + MenuDesignH, MenuDesignH = 28;
    const double MinZoom = 0.6;
    double zoom = 1;
    bool ready, inZoom, dragging;
    double? fixedZoom;    // set when the scale changed while the window was maximized or snapped: the contents show at it (scrolling if need be)
    bool pendingFree;     // ... and when a snapped window is let out it takes the scale's size, not the one it had before
    bool moveLoop, sizeDrag, boundedAtLoop, scaleWhileMin;
    Size lastWindow;
    // While an edge is being dragged, the window shows a stretched picture of itself (instant); the real layout follows on release.
    sealed class DragOverlay : Control
    {
        public Bitmap Bmp, BarBmp;   // the contents, and the strip of the bottom bar under them
        public double K;             // how much bigger the new layout is than the pictured one (0: as big as fits)
        public Bitmap Sharp;         // the finished layout, pixel for pixel (shown for a moment before the cover comes off)
        public DragOverlay() { SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true); Visible = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Sharp != null) { e.Graphics.DrawImageUnscaled(Sharp, 0, 0); return; }
            e.Graphics.Clear(DarkUI.Config.Colors.GreyBackground);
            if (Bmp == null) return;
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
            e.Graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            int barH = BarBmp?.Height ?? 0;
            double k = K > 0 ? K : Math.Min(Width / (double)Bmp.Width, Height / (double)(Bmp.Height + barH));
            int w = (int)(Bmp.Width * k), h = (int)(Bmp.Height * k), bh = (int)(barH * k), x = Math.Max(0, (Width - w) / 2);
            e.Graphics.DrawImage(Bmp, new Rectangle(x, Math.Max(0, (Height - bh - h) / 2), w, h));
            if (BarBmp != null) e.Graphics.DrawImage(BarBmp, new Rectangle(x, Height - bh, w, bh));
        }
    }
    readonly DragOverlay overlay = new();
    readonly Dictionary<Control, (Rectangle B, Font F)> design = new();
    readonly Dictionary<(string, FontStyle, int), Font> fontCache = new();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);

    // The zoom the main window had when it was last closed, from its remembered size (null the first time).
    internal static double? SavedZoom()
    {
        if (EditorSettings.GetInt("main.w") is not int w || EditorSettings.GetInt("main.h") is not int h) return null;
        double z = Math.Min(w / (double)DesignW, h / (double)DesignH);
        return z >= MinZoom && z <= 4 ? z : null;
    }
    static double MaxZoomFor(Rectangle wa, int ncW, int ncH) => Math.Min((wa.Width - ncW) / (double)DesignW, (wa.Height - ncH) / (double)DesignH);
    Rectangle ScreenArea() => (IsHandleCreated ? Screen.FromControl(this) : Screen.FromPoint(Cursor.Position)).WorkingArea;
    (int W, int H) Frame() => IsHandleCreated ? (Width - ClientSize.Width, Height - ClientSize.Height) : (EstFrameW, EstFrameH);
    // The default size is a share of the screen: 93.8% of the biggest the main window can be on its screen's work area (the side that runs
    // out first). On a 2560x1440 screen at 125% (work area 2560x1380, frame 18x47) that is 1.3, two Ctrl - steps under the old default of 1.5,
    // so anyone with the same resolution and scaling gets the same window. A window is never bigger than its screen's work area.
    internal const double DefaultShare = 0.938184;
    // The frame before the window exists, from the display scaling (18x47 at 125%, 43x112 at 300%).
    int EstFrameW => (int)Math.Round(DeviceDpi * 0.15);
    int EstFrameH => (int)Math.Round(DeviceDpi * 0.39);
    // The zoom a window gets: what was asked for, at least MinZoom, but the screen wins over MinZoom, so it never runs off the screen
    // (a small screen at a high scaling, like 1280x720 at 300%, has room for less than MinZoom).
    internal static double Bound(double want, double fit) => Math.Min(Math.Max(MinZoom, want), Math.Max(0.1, fit));
    internal static double DefaultFor(Rectangle wa, double dpi) =>
        DefaultShare * MaxZoomFor(wa, (int)Math.Round(dpi * 0.15), (int)Math.Round(dpi * 0.39));   // frame estimated from the dpi (18x47 at 120)
    double StartZoom() { var f = Frame(); return Bound(UiScale.Value, MaxZoomFor(ScreenArea(), f.W, f.H)); }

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
        var boxes = design.Keys.Where(c => c != this && c != outer && c != body && c.Controls.Count > 0 && c is not SearchBox).ToList();
        foreach (var b in boxes) b.SuspendLayout();
        try
        {
            zoom = z; DarkUI.Config.Consts.Zoom = z;
            double fk = z * 96.0 / DeviceDpi;   // points -> pixels at this zoom
            var panels = cols.Select(c => c.P).Concat(stacked.Values.Select(s => s.Below)).ToList();
            var managed = new HashSet<Control>(panels) { body, outer, bar, menu };
            // The boxes' header height first: their contents are anchored to the top of the area under the header, so changing it after the
            // contents are placed would push every label and field down (or up) by the difference.
            foreach (var p in panels) ((DarkSectionPanel)p).ApplyZoom();
            foreach (var kv in design) kv.Key.Font = Scaled(kv.Value.F, fk);
            foreach (var kv in design)
            {
                var c = kv.Key; if (c == this || managed.Contains(c)) continue;
                var b = kv.Value.B;
                if (c.AutoSize && c is not TextBoxBase) c.SetBounds(Px(b.X), Px(b.Y), 0, 0, BoundsSpecified.Location);   // labels and check boxes size themselves from their text
                else c.SetBounds(Px(b.X), Px(b.Y), Px(b.Width), Px(b.Height));
            }
            bar.Height = Px(52);
            menu.Height = Px(MenuDesignH); var mf = Scaled(menuFont, fk); menu.Font = mf;
            foreach (ToolStripMenuItem top in menu.Items) top.DropDown.Font = mf;
            spellList.ItemHeight = Px(26); invList.ItemHeight = Px(26);
            ScaleHostRows();
            LayoutCols();
            PlaceLevelDiff();
            foreach (var p in panels) ((DarkSectionPanel)p).Relayout();   // each box re-places what it positions itself
            lblZoom.Text = $"Zoom {Math.Round(z * 100)}%     Ctrl +  /  Ctrl -     Ctrl 0 = default size";
            PlaceZoomLabel();
        }
        finally
        {
            foreach (var b in boxes) b.ResumeLayout(true);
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
            foreach (Control c in host.Controls) { c.Font = Font; c.SetBounds(0, r * Px(SpellRow), host.Width, c.Height); r++; }
        }
        LayoutSpells();   // the boxes' heights and what sits under them follow the rows
    }

    void PlaceZoomLabel() => lblZoom.Location = new Point((body.Width > 0 ? body.Right : bar.Width) - lblZoom.Width - Px(16), (bar.Height - lblZoom.Height) / 2);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!ready || switching || WindowState == FormWindowState.Minimized || ClientSize.Width < 100 || ClientSize.Height < 100) return;
        if (dragging) { overlay.K = Math.Max(MinZoom, FitZoom()) / zoom; overlay.Bounds = CoverRect(); overlay.Invalidate(); return; }
        if (scaleWhileMin) { scaleWhileMin = false; ApplyScale(); return; }
        // A snapped window let out by other means than a drag (Win+Down, a double click on the title bar): the scale's size now.
        if (pendingFree && !moveLoop && !WindowPlace.Bounded(this)) { ApplyScale(); return; }
        if (Size != lastWindow) { lastWindow = Size; fixedZoom = null; }   // resized, snapped or maximized: as big as fits again
        Rezoom(TargetZoom());
    }

    // The resize cover goes over the contents and the bottom bar, not the menu bar above them.
    Rectangle CoverRect() => new(0, menu.Bottom, ClientSize.Width, Math.Max(1, ClientSize.Height - menu.Bottom));
    double FitZoom() => Math.Min(ClientSize.Width / (double)DesignW, ClientSize.Height / (double)DesignH);
    double TargetZoom() => fixedZoom ?? FitZoom();

    // The shared scale changed (or the window was just let out of a snap): free, take its size; maximized or snapped, show the contents at it in place.
    void ApplyScale()
    {
        if (!ready || IsDisposed) return;
        if (WindowState == FormWindowState.Minimized) { scaleWhileMin = true; return; }
        var wa = ScreenArea(); var f = Frame();
        double freeZ = Bound(UiScale.Value, MaxZoomFor(wa, f.W, f.H));
        var freeClient = new Size((int)Math.Round(DesignW * freeZ), (int)Math.Round(DesignH * freeZ));
        if (!WindowPlace.Bounded(this))
        {
            fixedZoom = null; pendingFree = false;
            if (ClientSize == freeClient) { Rezoom(FitZoom(), true); return; }
            ClientSize = freeClient;   // OnResize redraws at the new size
            var b = Bounds;
            if (b.Bottom > wa.Bottom) b.Y = Math.Max(wa.Top, wa.Bottom - b.Height);
            if (b.Right > wa.Right) b.X = Math.Max(wa.Left, wa.Right - b.Width);
            if (b.Location != Bounds.Location) Location = b.Location;
            return;
        }
        fixedZoom = Math.Max(MinZoom, UiScale.Value);
        if (WindowState == FormWindowState.Maximized) { pendingFree = false; WindowPlace.SetRestoreSize(this, freeClient + new Size(f.W, f.H)); }
        else pendingFree = true;
        before?.Dispose(); before = GrabClient();
        beforeBody = RectangleToClient(body.RectangleToScreen(body.ClientRectangle)); beforeBar = RectangleToClient(bar.RectangleToScreen(bar.ClientRectangle));
        Rezoom(fixedZoom.Value, true);
    }

    void OnScale() { if (!IsDisposed) ApplyScale(); }

    // A change of size in one go (maximize, restore, snap, Ctrl + / -, letting go of a dragged edge). Rearranging some 150 controls takes a few tenths of a
    // second, and they would then paint one after another. So a scaled picture of how the window looked covers it at once, the controls are rearranged
    // underneath, a picture of the finished layout replaces the first one, and only then does the cover come off: the controls repaint over the same picture.
    Bitmap before;   // the window as it looked just before its size changed (see WM_WINDOWPOSCHANGING)
    Rectangle beforeBody, beforeBar;   // where the contents and the bottom bar were in that picture
    void Rezoom(double z, bool force = false)
    {
        bool change = force || Math.Abs(Math.Max(MinZoom, Math.Round(z, 3)) - zoom) >= 0.002;
        if (change && !overlay.Visible && before != null) ShowPreview(before, beforeBody, beforeBar);
        before?.Dispose(); before = null;
        SetZoom(z, force);
        if (!overlay.Visible) return;
        try
        {
            var cover = CoverRect();
            var sharp = new Bitmap(Math.Max(1, cover.Width), Math.Max(1, cover.Height));
            using (var g = Graphics.FromImage(sharp)) g.Clear(DarkUI.Config.Colors.GreyBackground);
            var ob = outer.Bounds; ob.Offset(0, -cover.Top); outer.DrawToBitmap(sharp, ob);
            var bb = bar.Bounds; bb.Offset(0, -cover.Top); bar.DrawToBitmap(sharp, bb);
            overlay.Sharp = sharp; overlay.Bounds = CoverRect(); overlay.Refresh();
        }
        catch (Exception) { }
        HideCover();
    }

    void HideCover()
    {
        overlay.Visible = false;
        overlay.Bmp?.Dispose(); overlay.Bmp = null; overlay.BarBmp?.Dispose(); overlay.BarBmp = null; overlay.Sharp?.Dispose(); overlay.Sharp = null;
    }

    // The window's own picture as it is on screen right now (quick: no control is asked to draw).
    Bitmap GrabClient()
    {
        var cs = ClientSize;
        if (cs.Width < 100 || cs.Height < 100) return null;
        try
        {
            var bmp = new Bitmap(cs.Width, cs.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            using var g = Graphics.FromImage(bmp);
            IntPtr dst = g.GetHdc(), src = GetDC(Handle);
            try { BitBlt(dst, 0, 0, cs.Width, cs.Height, src, 0, 0, 0x00CC0020); }
            finally { ReleaseDC(Handle, src); g.ReleaseHdc(dst); }
            return bmp;
        }
        catch (Exception) { return null; }
    }

    // Puts the cover up with the contents and the bottom bar cut out of a picture of the whole window; it draws them scaled to the new size, in the middle.
    void ShowPreview(Bitmap client, Rectangle bodyAll, Rectangle barAll)
    {
        var all = new Rectangle(0, 0, client.Width, client.Height);
        var bodyRect = Rectangle.Intersect(bodyAll, all);
        var barRect = Rectangle.Intersect(new Rectangle(bodyRect.X, barAll.Y, bodyRect.Width, barAll.Height), all);
        if (bodyRect.Width < 1 || bodyRect.Height < 1) return;
        overlay.Bmp?.Dispose(); overlay.Bmp = client.Clone(bodyRect, client.PixelFormat);
        overlay.BarBmp?.Dispose(); overlay.BarBmp = barRect.Width > 0 && barRect.Height > 0 ? client.Clone(barRect, client.PixelFormat) : null;
        overlay.K = Math.Max(MinZoom, TargetZoom()) / zoom;   // the same size and place the real layout is about to take
        overlay.Bounds = CoverRect(); overlay.Visible = true; overlay.BringToFront(); overlay.Update();
    }

    // The window can be any shape (dragged, snapped, maximized). The contents keep their own proportions: they are as big as fits, in the middle,
    // with empty space at the sides or above and below. While an edge is dragged a preview follows the mouse; the sharp layout draws on release.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0231) { moveLoop = true; sizeDrag = false; boundedAtLoop = ready && WindowPlace.IsSnapped(this); }   // WM_ENTERSIZEMOVE
        if (m.Msg == 0x0214) sizeDrag = true;
        if (m.Msg == 0x0214 && ready && WindowState == FormWindowState.Normal) { if (!dragging) BeginDrag(); }   // WM_SIZING
        // Dragging a snapped window out after the scale changed: it takes the scale's size instead of the one it had before it was snapped.
        if (m.Msg == 0x0046 && moveLoop && !sizeDrag && boundedAtLoop && pendingFree && ready)
        {
            var wp = System.Runtime.InteropServices.Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
            if ((wp.flags & 0x0001) == 0 && (wp.cx != Width || wp.cy != Height))
            {
                var wa = Screen.FromPoint(Cursor.Position).WorkingArea; var f = Frame();
                double z = Bound(UiScale.Value, MaxZoomFor(wa, f.W, f.H));
                if (WindowPlace.ResizeUnsnap(ref m, new Size((int)Math.Round(DesignW * z) + f.W, (int)Math.Round(DesignH * z) + f.H))) { pendingFree = false; fixedZoom = null; }
            }
        }
        if (m.Msg == 0x0046 && ready && !dragging && !inZoom && !switching && WindowState != FormWindowState.Minimized)   // WM_WINDOWPOSCHANGING: about to change size
        {
            var wp = System.Runtime.InteropServices.Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
            if ((wp.flags & 0x0001) == 0 && (wp.cx != Width || wp.cy != Height)) 
            {
                before?.Dispose(); before = GrabClient();
                beforeBody = RectangleToClient(body.RectangleToScreen(body.ClientRectangle)); beforeBar = RectangleToClient(bar.RectangleToScreen(bar.ClientRectangle));
            }
        }
        if (m.Msg == 0x0232)   // WM_EXITSIZEMOVE
        {
            moveLoop = false;
            base.WndProc(ref m);
            if (dragging) EndDrag();
            if (pendingFree && ready && !WindowPlace.Bounded(this)) ApplyScale();
            return;
        }
        base.WndProc(ref m);
    }

    void BeginDrag()
    {
        var full = new Bitmap(Math.Max(1, outer.Width), Math.Max(1, outer.Height));
        outer.DrawToBitmap(full, new Rectangle(0, 0, outer.Width, outer.Height));
        var bodyRect = Rectangle.Intersect(body.Bounds, new Rectangle(0, 0, full.Width, full.Height));
        if (bodyRect.Width < 1 || bodyRect.Height < 1) bodyRect = new Rectangle(0, 0, full.Width, full.Height);
        var bmp = full.Clone(bodyRect, full.PixelFormat); full.Dispose();
        var bfull = new Bitmap(Math.Max(1, bar.Width), Math.Max(1, bar.Height)); bar.DrawToBitmap(bfull, new Rectangle(0, 0, bar.Width, bar.Height));
        var barRect = Rectangle.Intersect(new Rectangle(bodyRect.X, 0, bodyRect.Width, bfull.Height), new Rectangle(0, 0, bfull.Width, bfull.Height));
        var bb = barRect.Width > 0 ? bfull.Clone(barRect, bfull.PixelFormat) : null; bfull.Dispose();
        overlay.Bmp?.Dispose(); overlay.Bmp = bmp; overlay.BarBmp?.Dispose(); overlay.BarBmp = bb; overlay.K = 0; dragging = true; fixedZoom = null; pendingFree = false;
        overlay.Bounds = CoverRect(); overlay.Visible = true; overlay.BringToFront();
    }

    void EndDrag()
    {
        dragging = false;
        if (ready && WindowState == FormWindowState.Normal) Rezoom(FitZoom(), true); else HideCover();
    }

    // Ctrl + / Ctrl - (d = 1 / -1) a step from what this window shows, never past what its screen holds; Ctrl 0 (d = 0) the default size.
    void ZoomStep(int d)
    {
        var f = Frame();
        double most = Math.Max(0.1, MaxZoomFor(ScreenArea(), f.W, f.H));
        UiScale.Set(d == 0 ? UiScale.Default() : Math.Min(most, Math.Max(MinZoom, zoom + 0.1 * d)));
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Delete in the inventory list removes the picked item (asking first if it's equipped), like the Remove button.
        if (keyData == Keys.Delete && invList.Focused && save != null)
        {   // then the highlight moves to the item that took its place
            int at = invList.SelectedIndices.Count > 0 ? invList.SelectedIndices.Min() : -1;
            btnRemove.PerformClick();
            invList.SelectInPlaceOf(at); invList.Focus();
            return true;
        }
        // Enter on a learned spell memorizes it, like a double-click.
        if (keyData == Keys.Enter && spellList.Focused && save != null) { memorizeSelected(); return true; }
        if (keyData == Keys.F1) { ShowShortcuts(); return true; }
        if (keyData == Keys.F11) { ToggleFullScreen(); return true; }
        if (ready && (keyData & Keys.Control) != 0 && (keyData & Keys.Alt) == 0)
        {
            var k = keyData & Keys.KeyCode;
            if (k == Keys.Oemplus || k == Keys.Add) { ZoomStep(1); return true; }
            if (k == Keys.OemMinus || k == Keys.Subtract) { ZoomStep(-1); return true; }
            if (k == Keys.D0 || k == Keys.NumPad0) { ZoomStep(0); return true; }
            if (keyData == (Keys.Control | Keys.S)) { if (save != null) DoSave(); return true; }
            if (keyData == (Keys.Control | Keys.O)) { btnOpen.PerformClick(); return true; }
            if (keyData == (Keys.Control | Keys.Z)) { Restore(true); return true; }
            if (keyData == (Keys.Control | Keys.R) || keyData == (Keys.Control | Keys.Y)) { Restore(false); return true; }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // F11 (View > Full screen): the main window covers the whole screen, taskbar included, with its menu bar still showing. F11 again
    // puts it back as it was (maximized or not). Only the main window does this, not the character select or Thomas's window.
    // It is done as one change behind a still picture of the screen: the frame and size change (no maximize step, whose own animation and
    // restore size get in the way), the contents are laid out once and painted, and then the picture goes, so the switch is one clean cut.
    bool fullScreen, switching; FormWindowState preFull; int preStyle; Rectangle preNormal;
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr rgn, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmFlush();
    static void Flush() { try { DwmFlush(); } catch (Exception) { } }   // wait until what was drawn is on screen

    // A still picture of the screen, shown over it while the window changes underneath: nothing in between is ever seen.
    sealed class Curtain : Form
    {
        public Curtain(Rectangle r)
        {
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Bounds = r;
            var shot = new Bitmap(r.Width, r.Height);
            using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            BackgroundImage = shot; BackgroundImageLayout = ImageLayout.None;
        }
        protected override bool ShowWithoutActivation => true;
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008; return cp; } }   // no-activate, tool window, topmost
        protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.DrawImageUnscaled(BackgroundImage, 0, 0);
        protected override void Dispose(bool disposing) { if (disposing) BackgroundImage?.Dispose(); base.Dispose(disposing); }
    }
    void ToggleFullScreen()
    {
        if (!ready || WindowState == FormWindowState.Minimized || dragging) return;
        const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000;
        const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_FRAMECHANGED = 0x0020;
        Curtain curtain = null;
        try { curtain = new Curtain(Screen.FromControl(this).Bounds); curtain.Show(); curtain.Update(); Flush(); } catch (Exception) { curtain?.Dispose(); curtain = null; }
        switching = true;
        SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);   // WM_SETREDRAW off
        try
        {
            if (!fullScreen)
            {
                preFull = WindowState;
                preNormal = WindowState == FormWindowState.Normal && !WindowPlace.IsSnapped(this) ? Bounds : WindowPlace.NormalBounds(this);
                var s = Screen.FromControl(this).Bounds;
                if (WindowState != FormWindowState.Normal) WindowState = FormWindowState.Normal;
                preStyle = GetWindowLong(Handle, GWL_STYLE);
                SetWindowLong(Handle, GWL_STYLE, preStyle & ~(WS_CAPTION | WS_THICKFRAME));
                SetWindowPos(Handle, IntPtr.Zero, s.X, s.Y, s.Width, s.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                fullScreen = true;
            }
            else
            {
                fullScreen = false;
                SetWindowLong(Handle, GWL_STYLE, preStyle);
                SetWindowPos(Handle, IntPtr.Zero, preNormal.X, preNormal.Y, preNormal.Width, preNormal.Height, SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                if (preFull == FormWindowState.Maximized) WindowState = FormWindowState.Maximized;
            }
        }
        finally
        {
            switching = false;
            before?.Dispose(); before = null; HideCover();
            lastWindow = Size; fixedZoom = null; pendingFree = false;
            menu.Visible = true;
            SetZoom(FitZoom(), true);   // lay out once for the new size
            SendMessage(Handle, 0x000B, (IntPtr)1, IntPtr.Zero);   // WM_SETREDRAW on
            RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0400 | 0x0100);   // everything, frame included, painted now
            Flush();
            curtain?.Close(); curtain?.Dispose();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        tips.Dispose(); statSettle.Dispose();
        UiScale.Changed -= OnScale;
        if (!ready || WindowState == FormWindowState.Minimized) return;
        bool max = fullScreen ? preFull == FormWindowState.Maximized : WindowState == FormWindowState.Maximized;   // full screen is not remembered
        var rb = fullScreen ? preNormal : WindowState == FormWindowState.Normal && !WindowPlace.IsSnapped(this) ? Bounds : WindowPlace.NormalBounds(this);
        var f = fullScreen ? (W: EstFrameW, H: EstFrameH) : Frame();
        string I(int v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        bool keepSize = !pendingFree;   // let out of a snap it would have taken the scale's size: don't remember the old one
        EditorSettings.SetMany(("main.x", I(rb.X)), ("main.y", I(rb.Y)), ("main.w", keepSize ? I(rb.Width - f.W) : null), ("main.h", keepSize ? I(rb.Height - f.H) : null),
            ("main.s", keepSize ? UiScale.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : null), ("main.max", max ? "1" : "0"));
    }

    // ------------------------------------------------------------------ layout
    // Columns are laid out by LayoutCols at their design widths (at 96 dpi) times the zoom.
    readonly List<(DarkSectionPanel P, int W)> cols = new();
    int Px(int v) => (int)Math.Round(v * zoom);   // design pixels -> current pixels
    DarkSectionPanel spellPanel;
    DarkLabel lblMiracleTitle, lblLearnedTitle;
    const int SpellRow = 29;   // one memorized-spell dropdown and its gap, in design pixels
    const int ColH = 780;   // every column is this tall (design pixels); nothing stretches below the content
    readonly Dictionary<DarkSectionPanel, (DarkSectionPanel Below, int TopH)> stacked = new();
    // A second box under an existing column's box: the first is TopH tall, the new one takes the rest of the column.
    DarkSectionPanel StackBelow(DarkSectionPanel above, string header, int topH)
    {
        var p = new DarkSectionPanel { SectionHeader = header, Size = new Size(above.Width, 200) };
        body.Controls.Add(p); stacked[above] = (p, topH); return p;
    }
    DarkSectionPanel Col(string header, int w)
    {
        var p = new DarkSectionPanel { SectionHeader = header, Location = new Point(12, 84), Size = new Size(w, 770) };
        body.Controls.Add(p); cols.Add((p, w)); return p;
    }
    // The columns sit side by side at their design widths (times the zoom); the stage holding them is centred in the window.
    void LayoutCols()
    {
        if (cols.Count == 0 || !IsHandleCreated) return;
        int top = Px(90), gap = Px(12), h = Px(ColH);
        int dw = cols.Sum(c => Px(c.W)) + gap * (cols.Count + 1), sh = top + h + gap;
        // At a fixed zoom bigger than the window (maximized or snapped when the scale went up), the stage scrolls instead of being cut off.
        bool scroll = fixedZoom != null && (dw > outer.Width || sh > outer.Height);
        if (scroll) { if (!outer.AutoScroll) outer.AutoScroll = true; if (outer.AutoScrollMinSize != new Size(dw, sh)) outer.AutoScrollMinSize = new Size(dw, sh); }
        else if (outer.AutoScroll) { outer.AutoScrollMinSize = Size.Empty; outer.AutoScroll = false; }
        var sp = outer.AutoScroll ? outer.AutoScrollPosition : Point.Empty;   // 0 or less: how far it is scrolled
        body.SetBounds(Math.Max(0, (outer.ClientSize.Width - dw) / 2) + sp.X, Math.Max(0, (outer.ClientSize.Height - sh) / 2) + sp.Y, dw, sh);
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
        AlignBar();
    }
    // The bottom bar's buttons line up with the stage (which moves when it is centred or scrolled).
    void AlignBar()
    {
        foreach (Control c in bar.Controls)
            if (c != lblZoom && design.TryGetValue(c, out var d)) c.Left = body.Left + Px(d.B.X);
        PlaceZoomLabel();
    }
    static T At<T>(T c, int x, int y, int w = 0, int h = 0) where T : Control { c.Location = new Point(x, y); if (w > 0) c.Width = w; if (h > 0) c.Height = h; return c; }

    void BuildUi()
    {
        body.Controls.Add(At(new DarkLabel { Text = "Name", AutoSize = true, ForeColor = Colors.DisabledText }, 14, 4));
        body.Controls.Add(At(txtName, 14, 26));
        txtName.TextChanged += (s, e) => { if (loading || save == null) return; save.Name = txtName.Text; UpdateStatus(); };
        body.Controls.Add(At(new DarkLabel { Text = "Starting class", AutoSize = true, ForeColor = Colors.DisabledText }, 290, 4));
        body.Controls.Add(At(clsBox, 290, 26, 180));
        clsBox.SetEntries(DesSave.ClassNames.Select((c, i) => new Entry(c, i)));
        clsBox.Picked += e => { if (loading || save == null) return; save.Cls = (int)e.Tag; ApplyStatMins(); };
        body.Controls.Add(At(chkBelow, 560, 30));
        chkBelow.CheckedChanged += (s, e) => { if (!loading && save != null) ApplyStatMins(); };
        body.Controls.Add(At(lblGender, 490, 32));
        body.Controls.Add(At(lblFile, 16, 62));
        lblFile.ForeColor = Colors.DisabledText;
        body.Controls.Add(At(btnOpen, 1240, 12, 210, 32));
        btnOpen.Click += (s, e) => { WantsSelector = true; Close(); };   // closing asks about unsaved changes; the selector then opens again

        // ---- column 1: stats
        var c1 = Col("CHARACTER", 276);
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
                // The level and soul memory follow at once; the spell slots and the change list once the value stops moving (a scroll of the
                // mouse wheel or a held arrow is many steps, and redoing the spells for each made it lag).
                lblLevel.Text = save.Level.ToString(); UpdateLevelDiff(); UpdateSoulMem();
                if (k == 1 || k == 6) spellStatPending = true;
                statSettle.Stop(); statSettle.Start();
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
        c1.Controls.Add(At(new DarkLabel { Text = "CHAR. TENDENCY", AutoSize = true, ForeColor = GoldColor }, 14, 486));
        c1.Controls.Add(At(tendChar, 192, 482, 70));
        tendChar.ValueChanged += (s, e) => { if (loading) return; save.TendChar = (float)tendChar.Value; UpdateStatus(); };
        c1.Controls.Add(At(new DarkLabel { Text = "WORLD TENDENCY", AutoSize = true, ForeColor = GoldColor }, 14, 528));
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
        var c2 = Col("WEAPONS", 226);
        int yy = 40;
        foreach (var s in HandSlots)
        {
            c2.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = GoldColor }, 14, yy - 3));
            AddSlotBox(c2, s, 14, yy + 20, 198);
            var strip = At(new LevelStrip(), 14, yy + 50, 198);
            slotLevel[s.Index] = strip; c2.Controls.Add(strip);
            int idx = s.Index;
            strip.Changed += () => { RefreshSlotDisplay(idx); RefreshInventory(); UpdateStatus(); };
            yy += 146;
        }
        var c2b = StackBelow(c2, "RINGS", 40 + HandSlots.Length * 146 - 4);
        yy = 40;
        foreach (var s in RingSlots)
        {
            c2b.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = GoldColor }, 14, yy - 3));
            AddSlotBox(c2b, s, 14, yy + 20, 198);
            yy += 56;
        }
        foreach (var box in new[] { c2, c2b })
        {
            var p = box;
            p.Resize += (s, e) => { foreach (Control c in p.Controls) if (c is SearchBox || c is LevelStrip) c.Width = p.Width - Px(28); };
        }

        // ---- column 3: an ARMOR box, and an ITEMS box (the five quick-item slots, each with a count) under it
        var c3 = Col("ARMOR", 262);
        yy = 40;
        foreach (var s in ArmorSlots) { c3.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = GoldColor }, 14, yy - 3)); AddSlotBox(c3, s, 14, yy + 20, 234); yy += 80; }
        c3.Resize += (s, e) => { foreach (Control c in c3.Controls) if (c is SearchBox) c.Width = c3.Width - Px(28); };
        c3.Controls.Add(At(lblEquipLoad, 14, 40 + 3 * 80 + 58));
        var c3b = StackBelow(c3, "ITEMS", 40 + 3 * 80 + 56 + 32);
        yy = 40;
        foreach (var s in ToolSlots)
        {
            c3b.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = GoldColor }, 14, yy - 3));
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
            yy += 74;
        }
        c3b.Resize += (s, e) =>
        {
            foreach (Control c in c3b.Controls) if (c is SearchBox sb) c.Width = c3b.Width - Px(28) - Px(80);
            foreach (var c in toolCount.Values) c.Left = c3b.Width - Px(14) - c.Width;
            foreach (Control c in c3b.Controls) if (c is DarkLabel l && l.Text == "Count") l.Left = c3b.Width - Px(14) - Px(68);
        };

        // ---- column 4: spells. A slot-based builder like the Mugen Monkey planner: each spell you pick uses its slots, and the
        //      number of empty dropdowns is the number of slots still free.
        var c4 = Col("SPELLS AND MIRACLES", 232);
        spellPanel = c4;
        var c4b = StackBelow(c4, "AMMO", ColH - 12 - 148);
        yy = 40;
        foreach (var s in AmmoSlots)
        {
            c4b.Controls.Add(At(new DarkLabel { Text = s.Label, AutoSize = true, ForeColor = GoldColor }, 14, yy - 3));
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
        var gold = GoldColor;
        c4.Controls.Add(At(new DarkLabel { Text = "MAGIC", AutoSize = true, ForeColor = gold, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) }, 14, 34));
        c4.Controls.Add(At(lblMagicFree, 82, 38));
        c4.Controls.Add(At(magicHost, 14, 62, 272, 7 * SpellRow));
        c4.Controls.Add(At(lblMiracleTitle = new DarkLabel { Text = "MIRACLES", AutoSize = true, ForeColor = gold, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) }, 14, 272));
        c4.Controls.Add(At(lblMiracleFree, 100, 276));
        c4.Controls.Add(At(miracleHost, 14, 298, 272, 5 * SpellRow));
        c4.Controls.Add(At(lblLearnedTitle = new DarkLabel { Text = "LEARNED", AutoSize = true, ForeColor = gold, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold) }, 14, 450));
        c4.Controls.Add(At(lblMemNote, 150, 455));
        c4.Controls.Add(At(btnLearnAll, 150, 600, 136, 32)); c4.Controls.Add(At(btnUnlearnAll, 14, 600, 128, 32));   // placed along the bottom by LayoutSpells
        tips.SetToolTip(btnUnlearnAll, "Forget every spell and miracle, memorized ones included");
        btnUnlearnAll.Click += (s, e) =>
        {
            if (save == null) return;
            NewStep();
            foreach (var sp in save.Spells.Where(x => x.Status == 3 || IsMem(x.Id)).ToList())
            {   // as the X on a row does: out of the slots, no longer protected, and a record the game already had stays as "not learned"
                save.MemMagic.Remove(sp.Id); save.MemMiracle.Remove(sp.Id); loadedKnown.Remove(sp.Id);
                if (sp.IsNew) save.Spells.Remove(sp); else { sp.Status = 1; sp.FromPick = false; }
            }
            RefreshSpells(); UpdateStatus();
        };
        tips.SetToolTip(btnLearnAll, "Learn every magic spell and miracle the character doesn't know yet");
        btnLearnAll.Click += (s, e) =>
        {
            if (save == null) return;
            NewStep();
            var known = save.Spells.Where(x => x.Status == 3 || IsMem(x.Id)).Select(x => x.Id).ToHashSet();
            foreach (var id in SpellsOf(false).Concat(SpellsOf(true)).Where(i => !known.Contains(i)).ToList())
            {
                if (!EnsureLearned(id)) break;
                save.Spells.First(x => x.Id == id).FromPick = false;   // learned on purpose, as with Learn
            }
            RefreshSpells(); UpdateStatus();
        };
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
            int w = c4.Width;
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
        // Double-click (or Enter on) a learned spell: memorize it.
        spellList.DoubleClick += (s, e) => { if (!spellList.LastDownWasX) memorizeSelected(); };
        memorizeSelected = () =>
        {
            var sp = SelectedSpell(); if (sp == null || save == null || IsMem(sp.Id)) return;
            bool miracle = sp.Id >= 2000;
            var mem = miracle ? save.MemMiracle : save.MemMagic;
            int free = (int)save.SlotsTotal(miracle) - save.SlotsUsed(miracle);
            int cap = miracle ? DesSave.MemMiracleMax : DesSave.MemMagicMax;
            if (mem.Count >= cap || DesSave.CostOf(sp.Id) > free) return;
            mem.Add(sp.Id);
            RefreshSpells(); UpdateStatus();
        };

        // ---- column 5: inventory (the list takes all the spare height; the add-an-item block sits at the bottom)
        var c5 = Col("INVENTORY", 330);
        invList.ItemHeight = 26; invList.Font = new Font("Segoe UI", 10.5f); invList.HorizontalScroll = false;
        c5.Controls.Add(At(invList, 12, 36, 306, 408));
        invList.SelectedIndicesChanged += (s, e) => OnInvSelect();
        // Right-click an item: Equip to (a slot), Remove.
        invList.MouseUp += (s, e) =>
        {
            if (e.Button != MouseButtons.Right || save == null || invList.LastDownIndex < 0 || SelectedItem() is not Item it) return;
            var m = DarkMenus.New(invList.Font);
            if (EquipMenu(it, "Equip to", false) is ToolStripMenuItem eq) { eq.Font = new Font(m.Font, FontStyle.Bold); m.Items.Add(eq); }
            DarkMenus.AddWeaponLevels(m.Items, it, names, () => { RefreshInventory(keepSel: true); RefreshAllSlotDisplays(); UpdateStatus(); });
            if (m.Items.Count > 0) DarkMenus.Sep(m.Items);
            DarkMenus.Action(m.Items, "Remove", () => btnRemove.PerformClick());
            m.Closed += (o, a) => BeginInvoke(new Action(m.Dispose));
            m.Show(invList, e.Location);
        };
        var lblStack = At(new DarkLabel { Text = "Stack", AutoSize = true }, 14, 458); c5.Controls.Add(lblStack);
        c5.Controls.Add(At(invCount, 60, 454, 70));
        invCount.ValueChanged += (s, e) => { if (loading) return; var it = SelectedItem(); if (it != null) { LimitToBurden(it); it.Count = (uint)invCount.Value; RefreshAllSlotDisplays(); RefreshInventory(keepSel: true); UpdateStatus(); } };
        c5.Controls.Add(At(btnRemove, 210, 452, 108, 28));
        btnRemove.Click += (s, e) =>
        {
            var it = SelectedItem(); if (it == null || save == null) return;
            if (save.Equip.Contains(it))
            {
                if (AskOnce.Show(this, "ask.unequip.remove", $"{names.Name(it)} is equipped.\n\nUnequip it and remove it?", "Unequip item and remove?",
                        DarkMessageBoxIcon.Warning, DarkDialogButton.YesNo, DialogResult.Yes) != DialogResult.Yes) return;
                save.Unequip(it);
            }
            save.Items.Remove(it); RefreshInventory(); RefreshAllSlotDisplays(); UpdateStatus();
        };
        c5.Controls.Add(At(lblBurden, 96, -3, 232, 30));   // in the header, beside the INVENTORY title
        var lblAdd = At(new DarkLabel { Text = "ADD AN ITEM", AutoSize = true, ForeColor = GoldColor }, 14, 564); c5.Controls.Add(lblAdd);
        c5.Controls.Add(At(addCat, 14, 592, 150, 30));
        addCat.Changed += FillAddList;
        c5.Controls.Add(At(addSearch, 14, 626, 302));
        addSearch.Picked += e => { addPick = e; var (pc, pid) = ((uint, uint))e.Tag; addCount.Enabled = pc == 0x40000000 && !DesSave.IsUnique(pc, pid); if (!addCount.Enabled) addCount.Value = 1; };
        var lblCount = At(new DarkLabel { Text = "Count", AutoSize = true }, 14, 666); c5.Controls.Add(lblCount);
        c5.Controls.Add(At(addCount, 66, 662, 70));
        c5.Controls.Add(At(btnAdd, 206, 660, 112, 28));
        btnAdd.Click += (s, e) => AddItem();
        var lblNote = At(new DarkLabel { Text = "Weapons ask for path, level and how many on Add; right-click one later to change it.", AutoSize = false, Size = new Size(302, 34), ForeColor = Colors.DisabledText, Font = new Font("Segoe UI", 8.5f) }, 14, 700); c5.Controls.Add(lblNote);
        btnStock.Text = "Stockpile (Thomas)…"; c5.Controls.Add(At(btnStock, 12, 700, 306, 28));
        var lblLegend = At(new DarkLabel { Text = "Gold = equipped", AutoSize = true, ForeColor = Color.FromArgb(226, 190, 110), Font = new Font("Segoe UI", 8f) }, 14, 540); c5.Controls.Add(lblLegend); lblLegend.BringToFront();
        c5.Resize += (s, e) =>
        {
            int w = c5.Width, h = c5.Height;
            lblLegend.Left = Px(14); lblLegend.Top = h - Px(232);
            // the list takes the room down to the Stack row (a weapon's level and path are in its right-click menu)
            invList.Width = w - Px(24); invList.Height = Math.Max(Px(80), h - Px(36) - Px(278));
            lblStack.Top = h - Px(264); invCount.Top = h - Px(268); btnRemove.Top = h - Px(270); btnRemove.Left = w - Px(12) - btnRemove.Width;
            lblAdd.Top = h - Px(206); addCat.Top = h - Px(178); addSearch.Top = h - Px(144); addSearch.Width = w - Px(28);
            lblCount.Top = h - Px(104); addCount.Top = h - Px(108); btnAdd.Top = h - Px(110); btnAdd.Left = w - Px(14) - btnAdd.Width;
            lblNote.Top = h - Px(77); lblNote.Width = w - Px(28);
            btnStock.Top = h - Px(36); btnStock.Width = w - Px(24);
        };


        // ---- bottom bar
        bar.Controls.Add(At(btnSave, 12, 9, 170, 34));
        bar.Controls.Add(At(btnRevert, 192, 9, 160, 34));
        bar.Controls.Add(At(btnHistory, 362, 9, 170, 34));
        bar.Controls.Add(At(lblStatus, 542, 18));
        btnHistory.Click += (s, e) => DoHistory();
        btnStock.Click += (s, e) => DoStockpile();
        outer.Controls.Add(body); outer.Resize += (s, e) => LayoutCols(); outer.ClientSizeChanged += (s, e) => LayoutCols();
        body.LocationChanged += (s, e) => { if (!inZoom) AlignBar(); }; Controls.Add(outer); Controls.Add(bar); Controls.Add(menu); MainMenuStrip = menu; outer.BringToFront();
        BuildMenu();
        bar.Controls.Add(lblZoom); bar.Resize += (s, e) => PlaceZoomLabel();
        btnSave.Click += (s, e) => DoSave();
        // a disabled button passes its clicks to the bar under it
        bar.MouseDown += (s, e) => { if (!btnSave.Enabled && save != null && btnSave.Bounds.Contains(e.Location)) NothingToSave(); };
        statSettle.Tick += (s, e) => SettleStats();
        btnRevert.Click += (s, e) => { if (save != null && Box(DarkMessageBoxIcon.Warning, "Throw away every change you've made since opening the file?", "Undo all changes", DarkDialogButton.YesNo) == DialogResult.Yes) RevertAll(); };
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
        if (s.Cat == 0x40000000) return QuickSlotItem(id);
        return s.Cat != 0x10000000 || (id / 100000 == (uint)(s.Index - 5) && FitsGender(id));
    }
    // What the game lets you put in an item slot: its goods table's "can be equipped" flag (grasses, spices, throwing items, soul items, the
    // telescope, Nexial Binding, the eye stones). Keys, demon souls, Augite and upgrade materials can't be.
    public static bool QuickSlotItem(uint id) => GameData.QuickItems.Contains(id);

    // Some armor is drawn for one body only: the game's armor table says which (its model gender).
    bool FitsGender(uint id) => save == null || (save.Body == 0 ? !GameData.MaleOnly.Contains(id) : !GameData.FemaleOnly.Contains(id));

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
        slotBase[s.Index] = list;
        if (s.Cat == 0 && s.Index < 4) FillHandList(s); else FillOwnedSlot(s);
    }

    // Armor, ring, ammo and quick-item lists: what is in this slot, then what the character carries, a line, then everything else.
    void FillOwnedSlot(Slot s)
    {
        if (!slotBase.TryGetValue(s.Index, out var all)) return;
        if (save == null) { slotBox[s.Index].SetEntries(all); return; }
        var cur = save.Equip[s.Index];
        var carried = save.Items.Where(x => x.Cat == s.Cat && !IsNoEquipment(x)).Select(x => x.Id).ToHashSet();
        bool here(Entry e) => cur != null && e.Tag is (uint c, uint i) && c == cur.Cat && i == cur.Id;
        var listed = all.Select(e => e.Tag is (uint _, uint i) ? i : uint.MaxValue).ToHashSet();   // what this slot can hold (armor: the character's gender)
        // A quick item that sits in another quick slot says which (picking it moves it here; see PickForSlot).
        string elsewhere(Entry e) => SlotGroup(s) is Slot[] grp && e.Tag is (uint c, uint i)
            ? grp.Where(t => t.Index != s.Index && save.Equip[t.Index] is Item o && o.Cat == c && o.Id == i).Select(t => t.Label).FirstOrDefault() : null;
        slotBox[s.Index].SetEntries(OwnedFirst.Build(all,
            e => here(e) ? "(equipped)" : elsewhere(e) is string w ? $"(in {w})" : e.Tag is (uint _, uint i) && carried.Contains(i) ? "(owned)" : null,
            e => here(e) ? 0 : 1,
            StoredFor(s, x => !carried.Contains(x.Id) && listed.Contains(x.Id))));
    }

    // Below the owned entries: what Thomas keeps that fits this slot. Picking one takes it out of the stockpile and puts it in the slot.
    sealed record StoredPick(Item Stored);
    IEnumerable<Entry> StoredFor(Slot s, Func<Item, bool> keep) =>
        save.Storage.Where(x => x.Cat == s.Cat && !IsNoEquipment(x) && FitsSlot(s, x.Id) && keep(x))
            .GroupBy(x => s.Index < 4 ? (object)x : (x.Cat, x.Id)).Select(g => g.First())   // a hand lists each stored copy (own level and path); other slots one per item
            .Select(x => (Item: x, Name: names.Name(x))).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => new Entry(x.Name + "   (in storage)", new StoredPick(x.Item)));

    // Takes one stored item (a stack: as much as the character may carry) out of the stockpile for a slot, or says why it can't.
    Item TakeFromStorage(Item s)
    {
        if (!save.Storage.Contains(s)) return null;
        string name = names.Name(s);
        uint maxChar = DesSave.StackMax(s.Cat, s.Id, false);
        uint want = maxChar > 1 ? Math.Min(s.Count, maxChar) : DesSave.IsUnique(s.Cat, s.Id) ? s.Count : 1;
        // Full, or too heavy: the message offers Store all, and then it tries again.
        while (save.Items.Count >= DesSave.InvLimit)
            if (!OfferStoreAll($"{save.Name}'s inventory is full, so {name} can't come out of the stockpile.", "No room", "take it")) return null;
        float wt = DesSave.HasWeights ? DesSave.WeightOf(s.Cat, s.Id) : 0;
        while (wt > 0)
        {
            uint fit = (uint)Math.Max(0, Math.Floor((save.MaxBurden - save.Burden() + 0.0005f) / wt));
            if (fit > 0 && (maxChar > 1 || fit >= want)) { want = Math.Min(want, fit); break; }
            if (!OfferStoreAll($"Taking {name} out of the stockpile would put {save.Name} over the item burden ({save.Burden():0.0} + {wt * Math.Max(1, want):0.0}, limit {save.MaxBurden:0.0}).", "Too heavy", "take it"))
                return null;
        }
        var it = DesSave.NewItem(s.Cat, s.Id, want); it.Misc1 = s.Misc1; it.Dur = StockpileDialog.CleanDur(s);
        save.Items.Add(it);
        s.Count -= want; if (s.Count == 0 || maxChar == 1) save.Storage.Remove(s);
        return it;
    }
    // The slots an item can be moved or swapped between.
    static Slot[] SlotGroup(Slot s) => s.Cat == 0x40000000 ? ToolSlots : s.Cat == 0x20000000 ? RingSlots : s.Cat == 0 && s.Index < 4 ? HandSlots : null;
    static readonly Slot[] OtherSlots = AmmoSlots.Concat(ArmorSlots).Concat(RingSlots).Concat(ToolSlots).ToArray();
    void RefreshOwnedLists() { foreach (var h in HandSlots) FillHandList(h); foreach (var s in OtherSlots) FillOwnedSlot(s); SetAddEntries(); }

    // A hand's list: "(none)", then every copy of a weapon the character owns (a copy in another hand says which), each at its own level and path
    // (the one in this hand first), then a line, then every weapon at +0. Picking a copy equips that copy; picking from the full list gives a +0 one.
    readonly Dictionary<int, List<Entry>> slotBase = new();
    static readonly object SlotSep = OwnedFirst.Line;
    void FillHandList(Slot s)
    {
        if (!slotBase.TryGetValue(s.Index, out var all)) return;
        var list = new List<Entry> { all[0] };
        if (save != null)
        {
            var mine = save.Equip[s.Index];
            string held(Item x) => HandSlots.Where(h => h.Index != s.Index && save.Equip[h.Index] == x).Select(h => h.Label).FirstOrDefault();
            var owned = save.Items.Where(x => x.Cat == 0 && !IsNoEquipment(x) && FitsSlot(s, x.Id))
                .Select(x => (Item: x, Name: names.Name(x))).OrderBy(x => x.Item == mine ? 0 : 1).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
            // a copy in another hand says which (picking it swaps the two hands)
            foreach (var x in owned) list.Add(new Entry(x.Name + (x.Item == mine ? "   (in this hand)" : held(x.Item) is string h ? $"   (in {h})" : "   (owned)"), x.Item));
            var stored = StoredFor(s, _ => true).ToList();
            list.AddRange(stored);
            if (owned.Count > 0 || stored.Count > 0) list.Add(OwnedFirst.LineEntry);
        }
        list.AddRange(all.Skip(1));
        slotBox[s.Index].SetEntries(list);
    }
    void RefreshHandLists() { foreach (var h in HandSlots) FillHandList(h); }

    // "No Equipment" can be equipped but is just an empty slot: it never shows in the inventory box.
    static bool IsNoEquipment(Item it) => IsNoEquipment(it.Cat, it.Id);
    static bool IsNoEquipment(uint cat, uint id) => DesSave.IsNoEquipment(cat, id);

    void SetEnabled(bool on) { foreach (Control c in body.Controls.Cast<Control>().Concat(bar.Controls.Cast<Control>())) if (c != btnOpen && c != lblFile && c != lblZoom) c.Enabled = on; }

    // ------------------------------------------------------------------ opening
    bool TryOpen(CharacterSave c)
    {
        try
        {
            var m = DesSave.Parse(File.ReadAllBytes(c.Newest));
            current = c; filePath = c.Newest; Bind(m); RememberFiles(); return true;
        }
        catch (Exception ex)
        {
            if (current == c)   // it failed part way through filling in the window: nothing is loaded now
            {
                CloseStockpile(); save = null; current = null; filePath = null; loading = false; SetEnabled(false); lblFile.Text = "";
            }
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
        if (save != null && e.CloseReason == CloseReason.UserClosing && !closingForUpdate && !ConfirmDiscard()) { e.Cancel = true; WantsSelector = false; }
        // Stockpile Thomas works on this character in memory, so whatever was done there is already part of what is (or isn't) being saved:
        // it closes first, then this window.
        if (!e.Cancel) CloseStockpile();
        base.OnFormClosing(e);
    }

    // ------------------------------------------------------------------ model <-> UI
    static decimal Finite(float f) => float.IsFinite(f) ? (decimal)Math.Clamp(f, -1e6f, 1e6f) : 0;
    // restoreFrom: an undo step being put back. The file's baselines (level, souls and soul memory as loaded) stay as they are, and the
    // spell bookkeeping comes from the step; the history is kept.
    void Bind(DesSave m, bool sameCharacter = false, UndoState restoreFrom = null)
    {
        if (restoreFrom == null) ResetHistory();
        statSettle.Stop(); spellStatPending = false;   // a stat change still settling belonged to the edit being replaced
        // After a save, a revert or "Undo all changes" the stockpile window carries on with the re-read character; another character closes it.
        if (stockpile != null && stockpile.Character != m) { if (sameCharacter && !stockpile.IsDisposed) stockpile.Rebind(m); else CloseStockpile(); }
        droppedMagic.Clear(); droppedMiracle.Clear();
        loading = true; save = m; if (restoreFrom == null) loadedLevel = m.Level; SetEnabled(true);
        txtName.Text = m.Name; clsBox.SetDisplay(m.ClassName); lblGender.Text = m.Body == 0 ? "female" : "male";
        lblFile.Text = (current.IsCoop ? "[Co-op]  " : "") + filePath + (current.Files.Count > 1 ? "  +  " + string.Join("  +  ", current.Files.Take(current.Files.Count - 1).Select(Path.GetFileName)) : "") + "   (stage " + m.World + ")";
        // A character that is already below its class minimum (edited earlier) opens with the switch on, so nothing is changed behind your back.
        chkBelow.Checked = (restoreFrom != null && chkBelow.Checked) || Enumerable.Range(0, 8).Any(i => m.Stats[i] < m.ClassMin(i));
        for (int i = 0; i < 8; i++)
        {
            statBase[i].Text = m.ClassMin(i).ToString();
            stat[i].Minimum = chkBelow.Checked ? 1 : m.ClassMin(i);
            stat[i].Value = Math.Clamp(m.Stats[i], (int)stat[i].Minimum, 99);
        }
        souls.Value = Math.Min(m.Souls, 999999999u);
        if (restoreFrom == null) { loadedMem = m.SoulMem; loadedSouls = m.Souls; }
        soulMem.Enabled = false;
        tendChar.Value = Math.Clamp(Finite(m.TendChar), -200, 200);
        for (int i = 0; i < 6; i++) tendArea[i].Value = Math.Clamp(Finite(m.TendAreas[i]), -200, 200);
        SyncSlots();
        loading = false;
        loadedKnown.Clear();
        if (restoreFrom != null)
        {
            foreach (var id in restoreFrom.Known) loadedKnown.Add(id);
            droppedMagic.AddRange(restoreFrom.DropMagic); droppedMiracle.AddRange(restoreFrom.DropMiracle);
        }
        else foreach (var sp in save.Spells.Where(x => x.Status == 3 || IsMem(x.Id))) loadedKnown.Add(sp.Id);
        foreach (var a in ArmorSlots) FillSlotList(a);   // the choices depend on the character's gender
        RefreshAllSlotDisplays(); RefreshInventory(); RefreshSpells(); UpdateAll();
        var wrong = ArmorSlots.Where(a => save.Equip[a.Index] is Item w && w.Cat == 0x10000000 && !FitsSlot(a, w.Id)).Select(a => $"{names.Name(save.Equip[a.Index])} in the {a.Label} slot ({(FitsGender(save.Equip[a.Index].Id) ? "wrong piece type" : save.Body == 0 ? "male-only armor on a female character" : "female-only armor on a male character")})").ToList();
        if (wrong.Count > 0 && restoreFrom == null) BeginInvoke(() => Box(DarkMessageBoxIcon.Warning, "This save has armor in the wrong slot: " + string.Join(", ", wrong) + ". That can make the character look broken in the game. Pick the right piece for each slot and save.", "Armor in the wrong slot"));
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

    // A stat change waiting to be applied in full (see the stats' ValueChanged): 150 ms after the last step, or straight away before anything reads it.
    readonly System.Windows.Forms.Timer statSettle = new() { Interval = 150 };
    bool spellStatPending;
    void SettleStats()
    {
        statSettle.Stop();
        if (save == null) { spellStatPending = false; return; }
        if (spellStatPending) { spellStatPending = false; SyncSlots(); RefreshSpells(); }
        UpdateAll();
    }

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

    // ------------------------------------------------------------------ menu bar
    void BuildMenu()
    {
        ToolStripMenuItem Item(string text, Action click, string keys = null)
        {
            var it = new ToolStripMenuItem(text) { ShortcutKeyDisplayString = keys, ForeColor = DarkUI.Config.Colors.LightText };
            if (click != null) it.Click += (s, e) => click();
            return it;
        }
        ToolStripMenuItem Top(string text, params ToolStripItem[] items)
        {
            var t = new ToolStripMenuItem(text) { ForeColor = DarkUI.Config.Colors.LightText };
            t.DropDown.BackColor = DarkUI.Config.Colors.LightBackground;
            t.DropDownItems.AddRange(items);
            menu.Items.Add(t);
            return t;
        }
        ToolStripSeparator Sep() => new();

        var mSave = Item("Save…", () => { if (save != null) DoSave(); }, "Ctrl+S");
        var mHistory = Item("Version history…", () => btnHistory.PerformClick());
        var mFolder = Item("Show the save file in Explorer", () => { if (filePath != null) try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + filePath + "\""); } catch (Exception) { } });
        var file = Top("&File",
            Item("Load another character…", () => btnOpen.PerformClick(), "Ctrl+O"), mSave, mHistory, Sep(),
            mFolder,
            Item("Open the backups folder", () =>
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Soulbrandt Save Editor", "Backups");
                try { Directory.CreateDirectory(dir); System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\""); } catch (Exception) { }
            }), Sep(),
            Item("Exit", Close));
        file.DropDownOpening += (s, e) => { mHistory.Enabled = mFolder.Enabled = save != null; mSave.Enabled = save != null && btnSave.Enabled; };

        var mUndo = Item("Undo", () => Restore(true), "Ctrl+Z");
        var mRedo = Item("Redo", () => Restore(false), "Ctrl+R");
        var mRevert = Item("Undo all changes…", () => btnRevert.PerformClick());
        var mLearn = Item("Learn all spells", () => btnLearnAll.PerformClick());
        var mUnlearn = Item("Unlearn all spells", () => btnUnlearnAll.PerformClick());
        var mShowAgain = Item("Show all messages again", () =>
        {
            int n = AskOnce.HiddenCount; AskOnce.ShowAllAgain();
            Box(DarkMessageBoxIcon.Information, n == 0 ? "No messages were hidden: every one still shows." : $"{n} {(n == 1 ? "message is" : "messages are")} back (hidden ones and one-time ones): each shows again next time.", "Messages");
        });
        var edit = Top("&Edit", mUndo, mRedo, Sep(), mRevert, Sep(), mLearn, mUnlearn, Sep(), mShowAgain);
        edit.DropDownOpening += (s, e) =>
        {
            Track();   // a change still in its burst counts
            mUndo.Enabled = CanUndo; mRedo.Enabled = CanRedo;
            mUndo.Text = CanUndo ? $"Undo  ({undo.Count})" : "Undo"; mRedo.Text = CanRedo ? $"Redo  ({redo.Count})" : "Redo";
            mRevert.Enabled = save != null && save.Changes(names.Name).Count > 0;
            mLearn.Enabled = save != null && btnLearnAll.Enabled; mUnlearn.Enabled = save != null && btnUnlearnAll.Enabled;
        };

        var mStock = Item("Stockpile (Thomas)…", () => DoStockpile());
        var view = Top("&View", mStock, Sep(),
            Item("Zoom in", () => ZoomStep(1), "Ctrl +"), Item("Zoom out", () => ZoomStep(-1), "Ctrl -"), Item("Default size", () => ZoomStep(0), "Ctrl 0"), Sep(),
            Item("Full screen", ToggleFullScreen, "F11"));
        view.DropDownOpening += (s, e) => mStock.Enabled = save != null;

        var mAuto = new ToolStripMenuItem("Check for updates when the editor opens") { CheckOnClick = true, Checked = EditorSettings.Get("updates.auto") != "0", ForeColor = DarkUI.Config.Colors.LightText };
        mAuto.CheckedChanged += (s, e) => EditorSettings.Set("updates.auto", mAuto.Checked ? "1" : "0");
        Top("&Help",
            Item("Check for updates…", () => CheckForUpdates(false)), mAuto, Sep(),
            Item("Read me (on GitHub)", () => Updater.OpenPage(Updater.RepoUrl + "#readme")),
            Item("All releases", () => Updater.OpenPage(Updater.RepoUrl + "/releases")),
            Item("Report a bug…", () => BugReportDialog.Show(this, ReportInfo())),
            Item("Request a feature…", () => Updater.OpenPage(Updater.RepoUrl + "/issues/new?title=" + Uri.EscapeDataString("Feature request: "))), Sep(),
            Item("Keyboard shortcuts", ShowShortcuts, "F1"), Sep(),
            Item("Legal notice", () => Box(DarkMessageBoxIcon.Information, LegalNotice, "Legal notice")),
            Item("About the Soulbrandt Save Editor", () => Box(DarkMessageBoxIcon.Information,
                $"Soulbrandt Save Editor {Updater.CurrentText}\n\nA save editor for Demon's Souls characters played with Soulbrandt.\n\nFree and open source (MIT license).\n{Updater.RepoUrl}", "About")));
    }

    // Help > Keyboard shortcuts (also F1).
    void ShowShortcuts()
    {
        string[] lines =
        {
            "MAIN WINDOW",
            "Ctrl+S   Save",
            "Ctrl+O   Load another character",
            "Ctrl+Z   Undo  (up to 50 steps)",
            "Ctrl+R or Ctrl+Y   Redo",
            "Ctrl +  /  Ctrl -   Zoom in / out",
            "Ctrl 0   Default size",
            "F11   Full screen (F11 again to leave it)",
            "F1   Keyboard shortcuts",
            "Delete   Remove the picked inventory item",
            "Right-click an inventory item   Equip to a slot, path and level, or Remove",
            "Double-click or Enter on a learned spell   Memorize it",
            "Mouse wheel on a number   Change it (one burst = one undo step)",
            "",
            "STOCKPILE THOMAS",
            "Double-click or Enter   Move to the other side",
            "Delete   Remove what is picked",
            "Right-click   Store / Take, equip to a slot, path and level, Remove",
            "Right-click Store all or Give all   Open its menu",
            "Ctrl+A   Select all in the list last used",
            "Shift+click / Ctrl+click   Pick a range / several",
            "Ctrl+Z / Ctrl+R   Undo / redo",
            "",
            "PICK-LISTS (slots, add item, learn)",
            "Type   Search",
            "Up / Down, Enter   Choose",
            "Esc   Close the list",
            "",
            "CHARACTER SELECT",
            "Double-click or Enter   Edit the character",
        };
        using var box = new DarkMessageBox(string.Join("\n", lines), "Keyboard shortcuts", DarkMessageBoxIcon.None, DarkDialogButton.Ok) { StartPosition = FormStartPosition.CenterParent };
        box.MaximumWidth = 560;
        box.ShowDialog(this);
    }

    // Help > Legal notice. Keep in step with README.md and THIRD-PARTY-NOTICES.md.
    const string LegalNotice =
        "The Soulbrandt Save Editor is a fan-made tool. It is not affiliated with, or endorsed by, Sony Interactive Entertainment, FromSoftware, Atlus or the author of Soulbrandt. Demon's Souls and its names belong to their owners.\n\n" +
        "No game data comes with the editor. All game-derived information it uses is either:\n" +
        "•  read from your own copy of the game (item and spell names, upgrade levels, durability, weights, class starting stats, item rules, HP and MP growth), and kept on this computer in names.json and gamedata.json; or\n" +
        "•  public wiki information (such as stamina by Endurance, the stat levels that earn spell slots and the effects of rings and catalysts): only the numbers, no wiki text.\n\n" +
        "Please don't share names.json or gamedata.json: they contain the game's text and data.\n\n" +
        "The editor is free and open source (MIT license) and is provided as is, without warranty.";

    // Help > Check for updates (quiet: the check when the editor opens, which says nothing unless there is a new version).
    async void CheckForUpdates(bool quiet)
    {
        Updater.Release r;
        try { r = await Updater.LatestAsync(); }
        catch (Exception ex) { if (!quiet) Box(DarkMessageBoxIcon.Warning, "Couldn't reach GitHub to check for updates: " + ex.Message, "Check for updates"); return; }
        EditorSettings.Set("updates.last", DateTime.UtcNow.ToString("o"));
        if (IsDisposed) return;
        if (r.Version <= Updater.Current)
        {
            if (!quiet) Box(DarkMessageBoxIcon.Information, $"You have the newest version ({Updater.CurrentText}).", "Check for updates");
            return;
        }
        string notes = r.Notes.Trim(); if (notes.Length > 700) notes = notes[..700].TrimEnd() + " …";
        using var ask = new DarkMessageBox($"Version {r.Tag} is out (you have {Updater.CurrentText}).{(notes.Length > 0 ? "\n\n" + notes : "")}\n\nInstall it now? The editor closes, updates itself and opens again. The version you have now is kept in App backups.",
            "Update available", DarkMessageBoxIcon.Information, DarkDialogButton.YesNoCancel) { StartPosition = FormStartPosition.CenterParent };
        ask.Relabel(DialogResult.Yes, "Install now", 110); ask.Relabel(DialogResult.No, "Release page", 110); ask.Relabel(DialogResult.Cancel, "Later", 80);
        ask.MaximumWidth = 560;
        var a = ask.ShowDialog(this);
        if (a == DialogResult.No) { Updater.OpenPage(r.Page); return; }
        if (a != DialogResult.Yes) return;
        if (save != null && save.Changes(names.Name).Count > 0)
        {
            var s = Box(DarkMessageBoxIcon.Warning, $"Save your changes to {save.Name} before updating?", "Update", DarkDialogButton.YesNoCancel);
            if (s == DialogResult.Cancel) return;
            if (s == DialogResult.Yes && !DoSave()) return;
        }
        UseWaitCursor = true;
        string err;
        try { err = await Updater.PrepareInstallAsync(r); }
        catch (Exception ex) { err = "The download didn't work: " + ex.Message; }
        finally { UseWaitCursor = false; }
        if (err != null) { Box(DarkMessageBoxIcon.Error, err + "\n\nNothing was changed.", "Update"); return; }
        closingForUpdate = true; WantsSelector = false;
        Close();
    }

    // ------------------------------------------------------------------ undo history
    // Ctrl+Z undoes, Ctrl+R (or Ctrl+Y) redoes, up to 50 steps, in this window and the stockpile window. A step is the character as it was
    // before a change. Changes that come in a burst (a scroll or a held arrow on a number, typing a name) make one step: a new step starts
    // after a pause. A button that changes a lot at once (Learn all, Give all ...) is always a step of its own.
    const int UndoMax = 50, BurstMs = 700;
    sealed record UndoState(DesSave Save, uint[] Known, uint[] DropMagic, uint[] DropMiracle, byte[] Bytes);
    readonly List<UndoState> undo = new(), redo = new();
    UndoState lastState; DateTime lastChange; bool restoring, stepBreak;

    UndoState CaptureState(byte[] bytes) => new(save.Snapshot(), loadedKnown.ToArray(), droppedMagic.ToArray(), droppedMiracle.ToArray(), bytes);
    void ResetHistory() { undo.Clear(); redo.Clear(); lastState = null; }
    void NewStep() => stepBreak = true;
    public bool CanUndo => undo.Count > 0;
    public bool CanRedo => redo.Count > 0;

    // Called on every change (from UpdateStatus): records the state before it, once per burst.
    void Track()
    {
        if (save == null || restoring) return;
        byte[] now;
        try { now = save.Serialize(); } catch (Exception) { return; }
        if (lastState == null) { lastState = CaptureState(now); return; }
        if (now.AsSpan().SequenceEqual(lastState.Bytes)) return;
        bool burst = !stepBreak && (DateTime.UtcNow - lastChange).TotalMilliseconds < BurstMs;
        if (!burst) { undo.Add(lastState); if (undo.Count > UndoMax) undo.RemoveAt(0); }
        redo.Clear();
        lastState = CaptureState(now);
        lastChange = stepBreak ? DateTime.MinValue : DateTime.UtcNow;   // after a big button the next change starts a new step too
        stepBreak = false;
    }

    void Restore(bool back)
    {
        if (save == null) return;
        if (statSettle.Enabled) SettleStats();
        Track();   // a change still in its burst is part of the history first
        var from = back ? undo : redo; var to = back ? redo : undo;
        if (from.Count == 0) return;
        var target = from[^1]; from.RemoveAt(from.Count - 1);
        to.Add(lastState); if (to.Count > UndoMax) to.RemoveAt(0);
        restoring = true;
        try { Bind(target.Save.Snapshot(), true, target); }
        finally { restoring = false; }
        lastState = target; lastChange = DateTime.MinValue; stepBreak = false;
    }

    // "Undo all changes" is a step too: Ctrl+Z after it brings the changes back.
    void RevertAll()
    {
        Track();
        var keep = undo.ToList(); var before = lastState;
        Bind(DesSave.Parse(save.Orig), true);
        if (before != null) { undo.AddRange(keep); undo.Add(before); while (undo.Count > UndoMax) undo.RemoveAt(0); }
    }

    void UpdateStatus()
    {
        Track();
        ShowBurden();
        QueueStockpileSync();
        int n = save.Changes(names.Name).Count;
        lblStatus.Text = n == 0 ? "No changes" : n + " change" + (n > 1 ? "s" : "") + " not saved";
        lblStatus.ForeColor = n == 0 ? Colors.DisabledText : GoldColor;
        btnSave.Enabled = n > 0;   // greyed out with nothing to save (a click on it still says so: see NothingToSave)
    }

    // Save with nothing changed (the greyed-out button clicked, Ctrl+S, File > Save): a short note by the button instead of a message box.
    void NothingToSave()
    {
        tips.Hide(bar);
        tips.Show("Make changes to save.", bar, btnSave.Left, btnSave.Top - Px(30), 1800);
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
            cnt.Enabled = goods && !DesSave.IsUnique(it.Cat, it.Id); cnt.Value = goods ? Math.Clamp(it.Count, 1, 99) : 1;
            loading = was;
        }
        if (slotLevel.TryGetValue(idx, out var strip)) strip.Bind(it != null && it.Id != NoWeaponId ? it : null, names);
    }

    // ------------------------------------------------------------------ right-click equip
    static IEnumerable<Slot> AllSlots => HandSlots.Concat(AmmoSlots).Concat(ArmorSlots).Concat(RingSlots).Concat(ToolSlots);

    // A submenu of the slots this item can go in, each showing what is there now; picking one equips it there (what was there stays
    // in the inventory). fromStorage: the item is in Thomas's stockpile and comes out first, if it fits the item burden.
    public ToolStripMenuItem EquipMenu(Item it, string text, bool fromStorage)
    {
        if (save == null || it == null || IsNoEquipment(it)) return null;
        var slots = AllSlots.Where(s => s.Cat == it.Cat && FitsSlot(s, it.Id)).ToList();
        if (slots.Count == 0) return null;
        var sub = new ToolStripMenuItem(text) { ForeColor = DarkUI.Config.Colors.LightText };
        sub.DropDown.BackColor = DarkUI.Config.Colors.LightBackground;
        foreach (var s in slots)
        {
            var cur = save.Equip[s.Index];
            bool here = !fromStorage && cur != null && (s.Index < 4 ? cur == it : cur.Cat == it.Cat && cur.Id == it.Id);
            string now = cur == null || IsNoEquipment(cur) ? "empty" : names.Name(cur);
            var slot = s;
            var x = new ToolStripMenuItem($"{s.Label}   ({now})") { ForeColor = DarkUI.Config.Colors.LightText, Checked = here, Enabled = !here };
            x.Click += (o, e) => EquipTo(it, slot, fromStorage);
            sub.DropDownItems.Add(x);
        }
        return sub;
    }

    void EquipTo(Item it, Slot s, bool fromStorage)
    {
        if (save == null) return;
        object tag = fromStorage ? new StoredPick(it) : s.Index < 4 ? it : (s.Cat == it.Cat ? (it.Cat, it.Id) : null);
        if (tag == null) return;
        PickForSlot(s, new Entry(names.Name(it), tag));
    }

    void PickForSlot(Slot s, Entry e)
    {
        if (loading || save == null) return;
        if (e.Tag == SlotSep) { RefreshSlotDisplay(s.Index); return; }   // the line between the owned copies and the full list
        Item item = null;
        if (e.Tag is Item owned)
        {   // one of the character's own copies, from the top of a hand's list
            if (!save.Items.Contains(owned)) { RefreshSlotDisplay(s.Index); RefreshHandLists(); return; }
            item = owned;
        }
        else if (e.Tag is StoredPick sp)
        {   // from Thomas's stockpile: out of storage and into this slot
            if (s.Cat == 0x20000000 && RingSlots.Any(r => r.Index != s.Index && save.Equip[r.Index] is Item o && o.Cat == 0x20000000 && o.Id == sp.Stored.Id))
            {
                RefreshSlotDisplay(s.Index);
                Box(DarkMessageBoxIcon.Information, $"{names.Name(sp.Stored)} is already on the other ring slot: the same ring can't be worn twice.", "Rings");
                return;
            }
            item = TakeFromStorage(sp.Stored);
            if (item == null) { RefreshSlotDisplay(s.Index); RefreshOwnedLists(); return; }
        }
        else if (e.Tag == null) // (none)
        {
            if (s.Cat == 0 && s.Index < 4) item = FindOrAdd(0, NoWeaponId);   // the ammo slots just stay empty
            else if (NoArmorId.TryGetValue(s.Index, out var na)) item = FindOrAdd(0x10000000, na);
        }
        else
        {
            var (cat, id) = ((uint, uint))e.Tag;
            if (!FitsSlot(s, id)) { RefreshSlotDisplay(s.Index); return; }   // e.g. boots are not a head piece
            if (DesSave.IsUnique(cat, id) && !save.Items.Any(x => x.Cat == cat && x.Id == id) && save.Storage.Any(x => x.Cat == cat && x.Id == id))
            {   // a one-of-a-kind item kept in the stockpile: making a carried one too would give the character two
                RefreshSlotDisplay(s.Index);
                Box(DarkMessageBoxIcon.Information, $"{names.Name(cat, id)} is in Thomas's stockpile and a character can only have one. Take it out of the stockpile first.", "One of a kind");
                return;
            }
            int before = save.Items.Count;
            item = cat == 0 && s.Index < 4 ? FindWeapon(id, s.Index) : FindOrAdd(cat, id);
            if (save.Items.Count > before && DesSave.HasWeights)
            {   // a new item has to fit the item burden (one this slot only held from an earlier pick goes away, so it doesn't count)
                var was = save.Equip[s.Index];
                float freed = was != null && was.FromPick && save.Equip.Count(x => x == was) == 1 ? DesSave.StackWeight(was.Cat, was.Id, was.Count) : 0;
                float over = save.Burden() - freed - save.MaxBurden;
                if (over > 0.0005f)
                {
                    save.Items.Remove(item); RefreshSlotDisplay(s.Index);
                    float w = DesSave.StackWeight(item.Cat, item.Id, item.Count);
                    if (OfferStoreAll($"{names.Name(item)} weighs {w:0.#} and there is room for {Math.Max(0, w - over):0.#}: the item burden limit is {save.MaxBurden:0.#} ({BurdenWhy()}).", "Item burden", "equip it"))
                        PickForSlot(s, e);   // try again with the room Store all made
                    return;
                }
            }
        }
        var old = save.Equip[s.Index];
        // Quick items, rings and hands: picking what is already in another slot of the same kind moves it here (a quick item with its
        // count, a weapon with its level and path); whatever was here goes to that slot (a swap), or that slot is left empty.
        bool swapped = false;
        var group = SlotGroup(s);
        if (group != null && item != null && !IsNoEquipment(item))
            foreach (var t in group)
            {
                if (t.Index == s.Index || save.Equip[t.Index] is not Item o) continue;
                if (s.Index < 4 ? o != item : o.Cat != item.Cat || o.Id != item.Id) continue;   // hands: that very copy; the others: the same item
                if (item.FromPick && item != o && !save.Equip.Contains(item)) save.Items.Remove(item);
                item = o;
                save.Equip[t.Index] = old ?? (s.Index < 4 ? FindOrAdd(0, NoWeaponId) : null);
                swapped = true; break;
            }
        save.Equip[s.Index] = item;
        // Clicking through choices must not leave a trail: an item that only exists because an earlier pick made it goes away again.
        if (old != null && old != item && old.FromPick && !save.Equip.Contains(old)) save.Items.Remove(old);
        if (swapped) RefreshAllSlotDisplays(); else RefreshSlotDisplay(s.Index);
        RefreshInventory(); UpdateStatus();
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

    // A weapon picked from a hand's full list (at +0): the copy already in this hand if it is exactly that, else an owned copy of exactly that which
    // no other hand holds, else a new one. (Upgraded copies are picked from the top of the list, where each one the character owns is listed.)
    Item FindWeapon(uint id, int slot)
    {
        var cur = save.Equip[slot];
        if (cur != null && cur.Cat == 0 && cur.Id == id) return cur;
        bool held(Item x) { for (int j = 0; j < 4; j++) if (j != slot && save.Equip[j] == x) return true; return false; }
        var it = save.Items.FirstOrDefault(x => x.Cat == 0 && x.Id == id && !held(x));
        if (it != null) return it;
        it = DesSave.NewItem(0, id, 1); it.FromPick = true;
        save.Items.Add(it);
        return it;
    }

    // ------------------------------------------------------------------ inventory
    List<Item> shownItems = new();
    static readonly Dictionary<uint, string> CatLabels = DesSave.Cats.GroupBy(c => c.Code).ToDictionary(g => g.Key, g => g.First().Label);

    void RefreshInventory(bool keepSel = false)
    {
        var sel = keepSel ? SelectedItem() : null;
        loading = true;
        shownItems = save.Items.Where(i => !IsNoEquipment(i)).ToList();
        var equipped = save.Equip.Where(x => x != null).ToHashSet();
        invList.SetItems(shownItems.Select(it => new DarkListItem($"{names.Name(it)}{(it.Cat == 0x40000000 || IsAmmo(it) ? "  x" + it.Count : "")}   [{(CatLabels.TryGetValue(it.Cat, out var cat) ? cat : "Other")}]")
            { TextColor = equipped.Contains(it) ? Color.FromArgb(226, 190, 110) : Colors.LightText }));
        loading = false;
        if (sel != null && shownItems.Contains(sel)) { loading = true; invList.SelectItem(shownItems.IndexOf(sel)); loading = false; }
        OnInvSelect(); ShowBurden();
        RefreshOwnedLists();   // the pick-lists show what the character owns first
        QueueStockpileSync();
    }

    // Item burden: everything the character carries (equipped too, as the game counts it) against 70 + 2 x Vitality. Adding or enlarging a stack never goes past the limit.
    void ShowBurden()
    {
        if (save == null) return;
        if (!DesSave.HasWeights) { lblBurden.Text = ""; lblEquipLoad.Text = ""; return; }
        float b = save.Burden(), max = save.MaxBurden;
        lblBurden.Text = $"Burden {b:0.0} / {max:0.0}" + (save.BurdenRingBonus > 0 ? $" ({save.BaseBurden} + {save.BurdenRingBonus:0.#} ring)" : "");
        lblBurden.ForeColor = b > max ? Color.FromArgb(220, 100, 100) : b > max * 0.9 ? Color.FromArgb(226, 190, 110) : Colors.LightText;
        float e = save.EquipBurden(), emax = save.MaxEquipBurden;
        lblEquipLoad.Text = $"Equip load  {e:0.0} / {emax:0.0}" + (save.EquipRingBonus > 0 ? $"  ({save.BaseEquipBurden} + {save.EquipRingBonus:0.#} ring)" : "") + (e > emax ? "  (over: no sprint)" : "");
        lblEquipLoad.ForeColor = e > emax ? Color.FromArgb(220, 100, 100) : e > emax * 0.7 ? Color.FromArgb(226, 190, 110) : Colors.LightText;
    }

    // Room left for more weight (a large number when there is no weight table to go by).
    float BurdenRoom() => DesSave.HasWeights ? save.MaxBurden - save.Burden() : float.MaxValue;

    // A stack being enlarged to the number in the box: cut it to what still fits.
    // An item burden (or full inventory) message that can fix it: "Store all, then <verb>" runs Store all with its saved options (an
    // Options button beside it shows them, the same as Store all's menu in Thomas's window) and returns true, so the caller tries again.
    // keep: an item Store all must leave (the stack being grown). False on Cancel, or when Store all had nothing left to store.
    bool OfferStoreAll(string message, string caption, string verb, Item keep = null)
    {
        using var d = new StoreAllPrompt(message + "\n\nStore all can move things into Thomas's stockpile (Options sets what it stores).", caption, "Store all, then " + verb)
            { StartPosition = FormStartPosition.CenterParent, MaximumWidth = 520 };
        if (d.ShowDialog(this) != DialogResult.Yes) return false;
        var (moved, full, _) = StockpileDialog.StoreAll(save, names, keep);
        if (moved == 0)
        {
            Box(DarkMessageBoxIcon.Information, "Store all found nothing to store: everything left is equipped, or kept by its options" + (full > 0 ? ", or the stockpile is full." : "."), caption);
            return false;
        }
        NewStep(); RefreshInventory(keepSel: true); RefreshAllSlotDisplays(); UpdateStatus();
        return true;
    }

    string BurdenWhy() => $"{save.BaseBurden} from Vitality {save.Stats[0]}" + (save.BurdenRingBonus > 0 ? $" + {save.BurdenRingBonus:0.#} from a ring" : "");

    void LimitToBurden(Item it)
    {
        float w = DesSave.WeightOf(it.Cat, it.Id); if (w <= 0 || save.Equip.Contains(it)) return;
        decimal asked = invCount.Value;
        long extra = (long)asked - it.Count; if (extra <= 0) return;
        while (true)
        {
            long fit = (long)Math.Floor((BurdenRoom() + 0.0005f) / w);
            if (extra <= fit) { loading = true; invCount.Value = asked; loading = false; return; }   // (Store all refreshed the box)
            // too heavy: offer Store all (this stack stays), then check again; otherwise cut the number to what fits
            if (OfferStoreAll($"That would take the item burden past {save.MaxBurden:0.#} ({BurdenWhy()}).", "Item burden", "add", it)) continue;
            loading = true; invCount.Value = Math.Max(it.Count, (uint)(it.Count + Math.Max(0, fit))); loading = false;
            return;
        }
    }

    Item SelectedItem() => invList.SelectedIndices.Count > 0 && invList.SelectedIndices[0] < shownItems.Count ? shownItems[invList.SelectedIndices[0]] : null;

    void OnInvSelect()
    {
        var it = SelectedItem();
        bool was = loading; loading = true;
        invCount.Enabled = it != null && (it.Cat == 0x40000000 || IsAmmo(it)) && !DesSave.IsUnique(it.Cat, it.Id);
        invCount.Value = it != null && (it.Cat == 0x40000000 || IsAmmo(it)) ? Math.Clamp(it.Count, 1, 99) : 1;
        btnRemove.Enabled = it != null;
        loading = was;
    }

    // The add list: what the character carries first, then what is in the stockpile, a line, then everything else.
    void SetAddEntries()
    {
        // Every kind the Filter has ticked, in the kinds' order; with more than one kind, each name says its kind.
        var cats = DesSave.Cats.Where(c => addCat.Cats.Contains(c.Code)).ToList();
        var all = cats.SelectMany(c => names.BaseItems(c.Key)
            .Where(kv => !IsNoEquipment(c.Code, kv.Key) && (c.Code != 0x10000000 || (kv.Key / 100000 <= 4 && FitsGender(kv.Key))))
            .Select(kv => new Entry(cats.Count > 1 ? $"{kv.Value}  [{c.Label}]" : kv.Value, (c.Code, kv.Key)))).ToList();
        if (save == null) { addSearch.SetEntries(all); return; }
        var carried = save.Items.Select(x => (x.Cat, x.Id)).ToHashSet();
        var stored = save.Storage.Select(x => (x.Cat, x.Id)).ToHashSet();
        (uint, uint) Key(Entry e) => e.Tag is (uint c, uint i) ? (c, i) : (uint.MaxValue, uint.MaxValue);
        addSearch.SetEntries(OwnedFirst.Build(all, e => carried.Contains(Key(e)) ? "(owned)" : stored.Contains(Key(e)) ? "(in storage)" : null, e => carried.Contains(Key(e)) ? 0 : 1));
    }

    void FillAddList()
    {
        SetAddEntries();
        addSearch.SetDisplay(""); addPick = null; btnAdd.Enabled = true;
        addCount.Enabled = addCat.Cats.Contains(0x40000000u);   // picking something settles it
    }

    void AddItem()
    {
        if (addPick == null) { Box(DarkMessageBoxIcon.Information, "Type in the box and pick an item from the list first.", "Add an item"); return; }
        var (cat, id) = ((uint, uint))addPick.Tag;
        if (DesSave.IsUnique(cat, id) && save.Items.Any(x => x.Cat == cat && x.Id == id && !x.FromPick) || DesSave.IsUnique(cat, id) && save.Storage.Any(x => x.Cat == cat && x.Id == id))
        {
            Box(DarkMessageBoxIcon.Information, $"{names.Name(cat, id)} is one of a kind: a character can only have one, and {save.Name} already has it" +
                (save.Storage.Any(x => x.Cat == cat && x.Id == id) ? " (in Thomas's stockpile)." : "."), "Add an item");
            return;
        }
        // A weapon with more than one upgrade path or level: ask which, and how many copies (each is its own item)
        uint copies = 1;
        if (cat == 0 && WeaponAddDialog.Upgradeable(names, id))
        {
            float each = DesSave.StackWeight(cat, id, 1);
            int room = each > 0 ? (int)Math.Floor((BurdenRoom() + 0.0005f) / each) : 99;
            using var dlg = new WeaponAddDialog(names, id, Consts.ZoomOf(this), Math.Max(1, room)) { Owner = this };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            id = dlg.Id; copies = dlg.Count;
        }
        uint count = cat == 0x40000000 && !DesSave.IsUnique(cat, id) ? (uint)addCount.Value : 1;
        while (true)   // too heavy: the message offers Store all (leaving the stack being added to), then it checks again
        {
            var have = cat == 0x40000000 ? save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id) : null;
            uint added = have != null ? (have.Count >= 99 ? 0 : Math.Min(99, have.Count + count) - have.Count) : count;
            if (have == null && save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id && x.FromPick) != null) added = 0;   // already carried
            float w = DesSave.StackWeight(cat, id, added) * copies;
            if (w <= BurdenRoom() + 0.0005f) break;
            if (OfferStoreAll($"That is {w:0.#} more weight and there is room for {Math.Max(0, BurdenRoom()):0.#}: the item burden limit is {save.MaxBurden:0.#} ({BurdenWhy()}).", "Item burden", "add", have)) continue;
            return;
        }
        Item it;
        if (cat == 0x40000000 && save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id) is Item ex) { ex.Count = Math.Max(ex.Count, Math.Min(99, ex.Count + count)); ex.FromPick = false; it = ex; }
        else if (save.Items.FirstOrDefault(x => x.Cat == cat && x.Id == id && x.FromPick) is Item had) { had.FromPick = false; it = had; }   // already there from a slot pick: now it is kept on purpose
        else { it = DesSave.NewItem(cat, id, count); save.Items.Add(it); }
        for (uint k = 1; k < copies; k++) { it = DesSave.NewItem(cat, id, 1); save.Items.Add(it); }   // the other copies; the last one gets picked
        addPick = null; addSearch.SetDisplay("");
        RefreshInventory();
        int at = shownItems.IndexOf(it);   // the list leaves out No Equipment, so its rows are not save.Items positions
        loading = true; if (at >= 0) { invList.SelectItem(at); invList.EnsureVisible(); } loading = false; OnInvSelect();   // scrolled to it, picked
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
        .OrderBy(i => DesSave.SortOf(i)).ThenBy(i => i);

    // Picking a spell in the builder also makes sure the character has learned it.
    bool EnsureLearned(uint id)
    {
        var sp = save.Spells.FirstOrDefault(x => x.Id == id);
        if (sp != null) { if (sp.Status != 3 && !sp.FromPick) { sp.FromPick = true; sp.OrigStatus = sp.Status; } sp.Status = 3; return true; }
        if (save.Spells.Count >= DesSave.SpellMax) { Box(DarkMessageBoxIcon.Warning, "The spell list is full.", "Spells"); return false; }
        save.Spells.Add(new Spell { Id = id, Status = 3, Sort = DesSave.SortOf(id), IsNew = true, FromPick = true });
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
        // A lower stat can no longer hold everything that is memorized: drop the most recently memorized spells until it fits. They are kept
        // aside, so raising the stat again (one wheel notch down and back up) puts them back in their slots.
        FitMemorized(save.MemMagic, droppedMagic, false, save.SpellSlots);
        FitMemorized(save.MemMiracle, droppedMiracle, true, save.MiracleSlots);
    }

    readonly List<uint> droppedMagic = new(), droppedMiracle = new();   // memorized spells a lower stat pushed out, last dropped at the end
    void FitMemorized(List<uint> mem, List<uint> dropped, bool miracle, uint slots)
    {
        while (save.SlotsUsed(miracle) > slots && mem.Count > 0) { dropped.Add(mem[^1]); mem.RemoveAt(mem.Count - 1); }
        int cap = miracle ? DesSave.MemMiracleMax : DesSave.MemMagicMax;
        while (dropped.Count > 0)
        {
            uint id = dropped[^1];
            if (mem.Contains(id)) { dropped.RemoveAt(dropped.Count - 1); continue; }   // memorized again by hand meanwhile
            if (save.SlotsUsed(miracle) + DesSave.CostOf(id) > slots || mem.Count >= cap) break;
            dropped.RemoveAt(dropped.Count - 1);
            if (EnsureLearned(id)) mem.Add(id);
        }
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
        // Unlearn all and Learn all share a full-width row along the bottom; the list fills the room above it.
        int bw = spellPanel.Width - Px(28), gap = Px(8), bh = Px(32), by = spellPanel.Height - Px(14) - bh;
        btnUnlearnAll.SetBounds(Px(14), by, (bw - gap) / 2, bh);
        btnLearnAll.SetBounds(Px(14) + (bw - gap) / 2 + gap, by, bw - (bw - gap) / 2 - gap, bh);
        spellList.Top = Px(y + 60);
        spellList.Height = Math.Max(Px(60), by - Px(8) - spellList.Top);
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
        // Learned spells first (memorized ones on top), a line, then the ones still to learn.
        learnBox.SetEntries(OwnedFirst.Build(SpellsOf(false).Concat(SpellsOf(true)).Select(i => new Entry(SpellName(i) + (i >= 2000 ? "   (miracle)" : "   (magic)"), i)),
            e => e.Tag is uint i && learnedNow.Contains(i) ? (IsMem(i) ? "(memorized)" : "(learned)") : null, e => e.Tag is uint i && IsMem(i) ? 0 : 1));
        learnPick = null; learnBox.SetDisplay("");
        btnLearnAll.Enabled = SpellsOf(false).Concat(SpellsOf(true)).Any(i => !learnedNow.Contains(i));
        btnUnlearnAll.Enabled = learnedNow.Count > 0;
        RebuildBuilder(magicHost, false, lblMagicFree);
        RebuildBuilder(miracleHost, true, lblMiracleFree);
        // A spell is known when its record says learned (3) or when it is memorized: a class's starting spell (Jenna's Soul Arrow)
        // is memorized while its record still says 1.
        shownSpells = save.Spells.Where(s => s.Status == 3 || IsMem(s.Id)).ToList();
        spellList.SetItems(shownSpells.Select(s => new DarkListItem(SpellName(s.Id) + (IsMem(s.Id) ? "  *" : ""))));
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

    // Any running Soulbrandt counts: a folder opened by hand can be one it writes to as well.
    internal static bool GameOpen() { var ps = Process.GetProcessesByName("Soulbrandt"); foreach (var x in ps) x.Dispose(); return ps.Length > 0; }

    // What each file of this character held when it was opened (or last written by the editor). Saving checks it first, so a save made in the
    // game or by another editor window since then is never written over without asking.
    readonly Dictionary<string, byte[]> onDisk = new(StringComparer.OrdinalIgnoreCase);
    static byte[] ReadShared(string f) { using var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var ms = new MemoryStream(); fs.CopyTo(ms); return ms.ToArray(); }
    void RememberFiles()
    {
        onDisk.Clear();
        if (current == null) return;
        foreach (var f in current.Files) { try { onDisk[f] = SHA256.HashData(ReadShared(f)); } catch (Exception) { } }
    }
    string ChangedOnDisk()
    {
        foreach (var f in current.Files)
        {
            if (!onDisk.TryGetValue(f, out var was)) continue;
            try { if (!SHA256.HashData(ReadShared(f)).SequenceEqual(was)) return Path.GetFileName(f); }
            catch (FileNotFoundException) { return Path.GetFileName(f); }
            catch (Exception) { }
        }
        return null;
    }
    // Returns true when the files are as they were; otherwise asks, and on yes loads the character again from disk.
    bool FilesUnchanged(string doing)
    {
        if (ChangedOnDisk() is not string f) return true;
        if (Box(DarkMessageBoxIcon.Warning, $"{f} has changed since you opened this character (the game or another editor window saved it). {doing} now would write over that.\n\nLoad the character again from disk? Your unsaved edits here will be lost.", "File changed on disk", DarkDialogButton.YesNo) == DialogResult.Yes)
        {
            var keep = current;
            if (!TryOpen(SaveLibrary.ForPath(filePath)) && save != null) current = keep;   // couldn't load it: carry on with what is open
        }
        return false;
    }

    // Write outBytes to every file of this character (both generations). Every file is copied into Backups first (dated, and checked), and only
    // then replaced, oldest first so the newest file stays the newest. Each result is read back and compared. Returns the backups' paths.
    List<string> SafeWriteAll(byte[] outBytes)
    {
        Directory.CreateDirectory(BackupDir);
        var backups = new List<string>();
        foreach (var f in current.Files)
        {
            string backup; var at = DateTime.Now;
            do { backup = Path.Combine(BackupDir, $"{BackupPrefix}{Path.GetFileNameWithoutExtension(f)}_{at.ToString("yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture)}{Path.GetExtension(f)}"); at = at.AddSeconds(1); }
            while (File.Exists(backup));   // two backups in the same second get consecutive stamps
            File.Copy(f, backup, overwrite: false);
            if (!SHA256.HashData(File.ReadAllBytes(backup)).SequenceEqual(SHA256.HashData(File.ReadAllBytes(f)))) throw new IOException("The backup of " + Path.GetFileName(f) + " doesn't match the original, so nothing was changed.");
            backups.Add(backup);
        }
        var files = current.Files.ToList();
        var tmps = new List<string>();
        try
        {
            foreach (var f in files)
            {
                string tmp = f + ".editor-tmp";
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)) { fs.Write(outBytes); fs.Flush(true); }
                tmps.Add(tmp);
            }
        }
        catch (Exception) { foreach (var x in tmps) { try { File.Delete(x); } catch (Exception) { } } throw; }
        int done = 0;
        try
        {
            for (; done < files.Count; done++)
            {
                File.Move(tmps[done], files[done], overwrite: true);
                if (!File.ReadAllBytes(files[done]).SequenceEqual(outBytes)) { done++; throw new IOException("The saved file " + Path.GetFileName(files[done - 1]) + " doesn't match what was written."); }
            }
        }
        catch (Exception ex)
        {
            var stuck = new List<string>();
            for (int i = 0; i < done; i++) { try { File.Copy(backups[i], files[i], overwrite: true); } catch (Exception) { stuck.Add($"{Path.GetFileName(files[i])} from {backups[i]}"); } }
            foreach (var x in tmps) { try { if (File.Exists(x)) File.Delete(x); } catch (Exception) { } }
            throw new IOException(ex.Message + (done == 0 ? " Nothing was changed."
                : stuck.Count == 0 ? " The files already written were put back from their backups, so nothing was changed."
                : " These couldn't be put back, restore them by hand: " + string.Join("; ", stuck)), ex);
        }
        return backups;
    }

    // Backups of this character, newest first. The game rotates a slot's file through several names (02USER, 102USER, 202USER; USER and 2USER
    // for slot 0), so every backup of this slot counts, as long as the character inside has the same name.
    static int SlotOf(string digits) => digits.Length <= 1 ? 0 : int.Parse(digits[^2..]);
    List<BackupVersion> LoadVersions()
    {
        var found = new List<BackupVersion>();
        string who = null;
        try { who = DesSave.Parse(File.ReadAllBytes(filePath)).Name; } catch (Exception) { }
        var mine = System.Text.RegularExpressions.Regex.Match(Path.GetFileNameWithoutExtension(filePath), @"^(\d*)USER$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        int slot = mine.Success ? SlotOf(mine.Groups[1].Value) : -1;
        var stems = current.Files.Select(f => BackupPrefix + Path.GetFileNameWithoutExtension(f)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pattern = new System.Text.RegularExpressions.Regex(@"^" + System.Text.RegularExpressions.Regex.Escape(BackupPrefix) + @"(\d*)USER_(\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in BackupDirs.Where(Directory.Exists).SelectMany(d => Directory.GetFiles(d, BackupPrefix + "*USER_*" + Path.GetExtension(filePath))))
        {
            if (!seen.Add(f)) continue;
            var m = pattern.Match(Path.GetFileNameWithoutExtension(f));
            if (!m.Success) continue;
            string stem = BackupPrefix + m.Groups[1].Value + "USER";
            if (!stems.Contains(stem) && (slot < 0 || SlotOf(m.Groups[1].Value) != slot)) continue;
            if (!DateTime.TryParseExact(m.Groups[2].Value, "yyyy-MM-dd_HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var when)) continue;
            try { var s = DesSave.Parse(File.ReadAllBytes(f)); if (who == null || s.Name == who) found.Add(new BackupVersion(f, when, s)); }
            catch (Exception) { }   // not a character file: leave it out
        }
        return found.OrderByDescending(v => v.When).ToList();
    }

    // What the open character adds to a bug report: its files, unsaved edits (the list and the file as it would be saved) and newest backup.
    internal ReportCharacter ReportInfo()
    {
        if (save == null || current == null) return null;
        IReadOnlyList<string> changes = Array.Empty<string>(); byte[] unsaved = null;
        try { changes = save.Changes(names.Name); if (changes.Count > 0) unsaved = save.Serialize(); } catch (Exception) { }
        BackupVersion last = null;
        try { last = LoadVersions().FirstOrDefault(); } catch (Exception) { }
        string summary = $"{current.ClassName}, level {current.Level}, slot {current.Slot}" + (current.IsCoop ? ", co-op save" : "") + (current.IsPs3 ? ", decrypted PS3 save" : "");
        return new ReportCharacter(save.Name, summary, current.Files.ToList(), unsaved, changes, last?.File, last?.When ?? default);
    }

    void DoHistory()
    {
        if (save == null || filePath == null) return;
        var versions = LoadVersions();
        if (versions.Count == 0) { Box(DarkMessageBoxIcon.Information, "There are no saved versions of this character yet. The editor keeps a dated copy of the file every time you save.", "Version history"); return; }
        byte[] now;
        try { now = File.ReadAllBytes(filePath); }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Can't read the character file: " + ex.Message, "Version history"); return; }
        var diffs = new Dictionary<string, List<string>>();
        List<string> Diff(BackupVersion v)
        {
            if (diffs.TryGetValue(v.File, out var d)) return d;
            var b = DesSave.Parse(File.ReadAllBytes(v.File)); b.Orig = now;
            return diffs[v.File] = b.Changes(names.Name);
        }
        using var dlg = new HistoryDialog(save.Name, versions, Diff);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.Chosen == null) return;
        var pick = dlg.Chosen;
        if (GameOpen()) { Box(DarkMessageBoxIcon.Error, "Soulbrandt is running. Close the game first, or it can overwrite the file.", "Game is open"); return; }
        if (!FilesUnchanged("Reverting")) return;
        string unsaved = save.Changes(names.Name).Count > 0 ? "\n\nYour unsaved changes in the editor will be lost." : "";
        string both = current.Files.Count > 1 ? " Both save files of this character are set to that version." : "";
        if (Box(DarkMessageBoxIcon.Warning, $"Revert {save.Name} to the version from {pick.When:yyyy-MM-dd HH:mm:ss}?{both}\n\nThe files as they are now are backed up first, so you can undo this from Version history.{unsaved}", "Revert to older version", DarkDialogButton.YesNo) != DialogResult.Yes) return;
        try
        {
            var bytes = File.ReadAllBytes(pick.File);
            DesSave.Parse(bytes);   // must still read as a character file
            var backups = SafeWriteAll(bytes);
            Bind(DesSave.Parse(bytes), true);
            RememberFiles();
            lblStatus.Text = $"Reverted to {pick.When:yyyy-MM-dd HH:mm:ss}. Previous file backed up as " + Path.GetFileName(backups[^1]);
            lblStatus.ForeColor = Color.FromArgb(143, 184, 122);
        }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Revert failed: " + ex.Message, "Version history"); }
    }

    // Stockpile Thomas: move things between the character and his box, or add to or remove from the box.
    // It stays open beside this window (not modal): what is done in either one shows in the other at once.
    StockpileDialog stockpile;
    void DoStockpile()
    {
        if (save == null) return;
        if (stockpile != null && !stockpile.IsDisposed)
        {
            if (stockpile.WindowState == FormWindowState.Minimized) stockpile.WindowState = FormWindowState.Normal;
            stockpile.Activate(); return;
        }
        var dlg = stockpile = new StockpileDialog(save, names) { Owner = this, EquipMenu = EquipMenu };
        // Taking things out of the box can add to a stack that a quick-item or ammo slot shows, so the slot boxes are refreshed too.
        // Each action there is a step of its own in the undo history.
        dlg.DataChanged += () => { NewStep(); RefreshInventory(true); RefreshAllSlotDisplays(); UpdateStatus(); };
        dlg.UndoRequested += back => Restore(back);
        dlg.FormClosed += (s, e) => { if (stockpile == dlg) stockpile = null; };
        dlg.Show(this);
    }

    // Several refreshes in one go (inventory, then status) bring the stockpile window up to date once, after they're done.
    bool stockpileSyncQueued;
    void QueueStockpileSync()
    {
        if (stockpile == null || stockpileSyncQueued || !IsHandleCreated) return;
        stockpileSyncQueued = true;
        BeginInvoke(() => { stockpileSyncQueued = false; if (stockpile != null && !stockpile.IsDisposed) stockpile.Sync(); });
    }

    void CloseStockpile() { var d = stockpile; stockpile = null; if (d != null && !d.IsDisposed) d.Close(); }

    // Returns true when the changes were written.
    bool DoSave()
    {
        if (statSettle.Enabled) SettleStats();
        var changes = save.Changes(names.Name);
        if (changes.Count == 0) { NothingToSave(); return false; }
        if (GameOpen())
        {
            Box(DarkMessageBoxIcon.Error, "Soulbrandt is running. Close the game first, or it can overwrite your edit.", "Game is open"); return false;
        }
        if (!FilesUnchanged("Saving")) return false;
        byte[] outBytes;
        try { outBytes = save.Serialize(); DesSave.Parse(outBytes); }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Can't build the file: " + ex.Message, "Save"); return false; }

        string shown = string.Join("\n", changes.Take(8)) + (changes.Count > 8 ? $"\n...and {changes.Count - 8} more" : "");
        string where = current.Files.Count > 1 ? "Write this to both save files of this character?\n" + string.Join("\n", current.Files.AsEnumerable().Reverse()) : "Overwrite this file?\n" + filePath;
        var ask = Box(DarkMessageBoxIcon.Warning, $"{where}\n\n{shown}\n\nA dated copy of each current file goes into:\n{BackupDir}", "Confirm save", DarkDialogButton.YesNo);
        if (ask != DialogResult.Yes) return false;

        try
        {
            var backups = SafeWriteAll(outBytes);
            Bind(DesSave.Parse(outBytes), true);
            RememberFiles();
            lblStatus.Text = (current.Files.Count > 1 ? $"Saved to {current.Files.Count} files. " : "Saved. ") + "Backup: " + Path.GetFileName(backups[^1]);
            lblStatus.ForeColor = Color.FromArgb(143, 184, 122);
            return true;
        }
        catch (Exception ex) { Box(DarkMessageBoxIcon.Error, "Save failed: " + ex.Message, "Save"); return false; }
    }
}
