using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using DarkUI.Config;
using DarkUI.Forms;

namespace SaveEditor;

// One scale for every window of the editor (in the main window's units: 1 = its design size at 96 dpi). Ctrl + / Ctrl - in any window steps it from what
// that window shows now, Ctrl 0 sets it back to the default, and every open window follows at once. A window that is free (not maximized or snapped)
// takes the size that scale gives it; a maximized or snapped one keeps its place and shows its contents at the new scale inside it (scroll bars when
// they don't fit), and becomes that size when it is let out. Saved in settings.txt ("scale").
public static class UiScale
{
    public const double Min = 0.6, Max = 4;
    static double? value;
    public static event Action Changed;
    public static double Value => value ??= Load();

    static double Load()
    {
        if (double.TryParse(EditorSettings.Get("scale"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s >= Min && s <= Max) return s;
        return MainForm.SavedZoom() ?? Default();   // before there was a shared scale: the main window's last size
    }

    // The default: the same share of the screen for everyone (MainForm.DefaultShare of the biggest the main window fits on the screen it is on,
    // or the one under the mouse before it has opened).
    public static double Default()
    {
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        var main = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
        var wa = (main != null && main.IsHandleCreated ? Screen.FromControl(main) : Screen.FromPoint(Cursor.Position)).WorkingArea;
        return Math.Clamp(MainForm.DefaultFor(wa, g.DpiX), Min, Max);
    }

    public static void Set(double v)
    {
        value = Math.Clamp(Math.Round(v, 3), Min, Max);
        EditorSettings.SetMany(("scale", value.Value.ToString("0.###", CultureInfo.InvariantCulture)));
        Changed?.Invoke();   // always, so the window the keys were pressed in also snaps back to the scale's own size
    }
}

// Maximized and snapped windows: Windows keeps the size a window goes back to when it is let out ("normal position"). A snapped window is one whose
// state is normal but whose size isn't that normal size.
static class WindowPlace
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct WINDOWPLACEMENT { public int length, flags, showCmd; public Point min, max; public RECT normal; }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref WINDOWPLACEMENT p);
    [StructLayout(LayoutKind.Sequential)] public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy; public uint flags; }

    public static bool IsSnapped(Form f)
    {
        if (!f.IsHandleCreated || f.WindowState != FormWindowState.Normal) return false;
        var p = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(f.Handle, ref p)) return false;
        return p.normal.Right - p.normal.Left != f.Width || p.normal.Bottom - p.normal.Top != f.Height;
    }

    // Where the window goes back to when it is let out (for a free window, where it is).
    public static Rectangle NormalBounds(Form f)
    {
        var p = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!f.IsHandleCreated || !GetWindowPlacement(f.Handle, ref p)) return f.Bounds;
        return Rectangle.FromLTRB(p.normal.Left, p.normal.Top, p.normal.Right, p.normal.Bottom);
    }

    public static bool Bounded(Form f) => f.WindowState == FormWindowState.Maximized || IsSnapped(f);

    // A maximized window: the size it goes back to (by the restore button, a drag or Win+Down), keeping its spot.
    public static void SetRestoreSize(Form f, Size outer)
    {
        if (!f.IsHandleCreated) return;
        var p = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
        if (!GetWindowPlacement(f.Handle, ref p)) return;
        p.normal.Right = p.normal.Left + outer.Width; p.normal.Bottom = p.normal.Top + outer.Height;
        p.flags = 0;
        SetWindowPlacement(f.Handle, ref p);
    }

    // Dragging a snapped window out: Windows is about to give it back its old size. Give it `outer` instead, with the mouse at the same
    // place along the title bar. Returns true when it changed the message.
    public static bool ResizeUnsnap(ref Message m, Size outer)
    {
        var wp = Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
        if ((wp.flags & 0x0001) != 0 || wp.cx <= 0) return false;   // SWP_NOSIZE
        int cur = Cursor.Position.X;
        wp.x = cur - (int)Math.Round((cur - wp.x) * (double)outer.Width / wp.cx);
        wp.cx = outer.Width; wp.cy = outer.Height;
        Marshal.StructureToPtr(wp, m.LParam, false);
        return true;
    }
}

// A dialog laid out once at a fixed "design" size whose contents scale as a whole, like the main window's: every control and font grows and
// shrinks together. The window can be any shape (dragged by an edge, snapped, maximized): the contents keep their own proportions, as big as fits,
// in the middle, with empty space at the sides or above and below. It follows the shared scale (UiScale, times SizeFactor); see there.
// Position, size (with the scale it was at) and, for a window with a maximize button, maximized are kept in settings.txt.
// Each window carries its own zoom (IZoomHost), so windows on two monitors can differ.
public abstract class ZoomForm : DarkForm, IZoomHost
{
    protected abstract string WindowKey { get; }   // "stockpile", "selector": the prefix of this window's settings
    // How big this window is next to the shared scale (1 = its design size at that scale).
    protected virtual double SizeFactor => 1.0;

    const double MinZoom = UiScale.Min;
    Size designClient;
    double zoom = 1;
    bool ready, inZoom, selfSizing;
    double? fixedZoom;    // set when the scale changed while the window was maximized or snapped: the contents show at it (scrolling if need be)
    bool pendingFree;     // ... and when a snapped window is let out it takes the scale's size, not the one it had before
    bool moveLoop, sizeDrag, boundedAtLoop, scaleWhileMin;
    FormWindowState lastState = FormWindowState.Normal;
    FormWindowState beforeMin = FormWindowState.Normal;   // what it was when it was minimized (so closing while minimized still saves "maximized")
    Size nc;              // the frame around the client area, last seen while not minimized (a minimized window has no client area to measure from)
    Size lastClient, lastWindow;
    readonly Dictionary<Control, (Rectangle B, Font F)> design = new();
    readonly Dictionary<(string, FontStyle, int), Font> fontCache = new();

    protected ZoomForm() { AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.Manual; AppIcon.Apply(this); }

    double IZoomHost.ZoomFactor => zoom;
    protected double Zoom => zoom;
    protected int Px(int v) => (int)Math.Round(v * zoom);
    // Called after every change of zoom: resize what the base class can't (list row heights, scroll areas).
    protected virtual void ZoomChanged() { }

    int NcW => Width - ClientSize.Width - (VScroll ? SystemInformation.VerticalScrollBarWidth : 0);
    int NcH => Height - ClientSize.Height - (HScroll ? SystemInformation.HorizontalScrollBarHeight : 0);
    double FitZoom(Rectangle wa) => Math.Min((wa.Width - NcW) / (double)designClient.Width, (wa.Height - NcH) / (double)designClient.Height);
    Size SizeAt(double z) => new((int)Math.Round(designClient.Width * z), (int)Math.Round(designClient.Height * z));
    double Target => UiScale.Value * SizeFactor;
    // The client size the scale gives this window when it is free: never more than its screen holds.
    Size FreeSize(Rectangle wa) => SizeAt(MainForm.Bound(Target, FitZoom(wa)));   // the screen wins over MinZoom

    // Sets the window's size from our own code (not the user's doing) and keeps it on its screen.
    void SetClient(Size cs)
    {
        if (WindowState != FormWindowState.Normal || !IsHandleCreated || ClientSize == cs) return;
        var wa = Screen.FromControl(this).WorkingArea;
        selfSizing = true;
        try
        {
            ClientSize = cs;
            var b = Bounds;
            int x = Math.Max(wa.Left, Math.Min(b.X, wa.Right - b.Width)), y = Math.Max(wa.Top, Math.Min(b.Y, wa.Bottom - b.Height));
            if (x != b.X || y != b.Y) Location = new Point(x, y);
        }
        finally { selfSizing = false; }
    }

    // The shared scale changed (or the window was just let out of a snap): free, take its size; maximized or snapped, show the contents at it in place.
    void ApplyScale()
    {
        if (IsDisposed || !ready) return;
        if (WindowState == FormWindowState.Minimized) { scaleWhileMin = true; return; }
        var wa = Screen.FromControl(this).WorkingArea;
        if (!WindowPlace.Bounded(this))
        {
            fixedZoom = null; pendingFree = false;
            SetClient(FreeSize(wa));
            SetZoom(TargetZoom(), true);
            return;
        }
        fixedZoom = Math.Max(MinZoom, Target);
        if (WindowState == FormWindowState.Maximized) { pendingFree = false; WindowPlace.SetRestoreSize(this, FreeSize(wa) + nc); }
        else pendingFree = true;
        SetZoom(fixedZoom.Value, true);
    }

    void OnScale() { if (!IsDisposed) ApplyScale(); }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (ready && (keyData & Keys.Control) != 0 && (keyData & Keys.Alt) == 0)   // Shift allowed, like the main window (Ctrl Shift = is Ctrl + on many keyboards)
        {
            var k = keyData & Keys.KeyCode;
            var wa = Screen.FromControl(this).WorkingArea;
            double most = Math.Max(0.1, FitZoom(wa)) / SizeFactor;   // a step from what this window shows, never past what its screen holds
            if (k == Keys.Oemplus || k == Keys.Add) { UiScale.Set(Math.Min(most, (zoom + 0.1) / SizeFactor)); return true; }
            if (k == Keys.OemMinus || k == Keys.Subtract) { UiScale.Set(Math.Min(most, Math.Max(MinZoom, zoom - 0.1) / SizeFactor)); return true; }
            if (k == Keys.D0 || k == Keys.NumPad0) { UiScale.Set(UiScale.Default()); return true; }
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        designClient = ClientSize;   // the subclass laid everything out at its design size
        CaptureDesign(this);

        // Where it goes: the saved spot when that is still on a screen, else centred over its owner (or the screen).
        var saved = SavedLocation();
        var wa = (saved != null ? Screen.FromPoint(saved.Value) : Owner != null ? Screen.FromControl(Owner) : Screen.FromPoint(Cursor.Position)).WorkingArea;
        Size cs;
        // The size it was left at, if the scale is still the one it was left at; otherwise the scale's size.
        if (EditorSettings.GetInt(WindowKey + ".w") is int w && EditorSettings.GetInt(WindowKey + ".h") is int h
            && w >= designClient.Width * MinZoom && h >= designClient.Height * MinZoom
            && double.TryParse(EditorSettings.Get(WindowKey + ".s"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && Math.Abs(s - UiScale.Value) < 0.002)
            cs = new Size(Math.Min(w, wa.Width - NcW), Math.Min(h, wa.Height - NcH));
        else cs = FreeSize(wa);
        MinimumSize = new Size(NcW + (int)(designClient.Width * MinZoom), NcH + (int)(designClient.Height * MinZoom));
        selfSizing = true;
        ClientSize = cs;
        Point at;
        if (saved != null) at = saved.Value;
        else if (Owner != null) at = new Point(Owner.Left + (Owner.Width - Width) / 2, Owner.Top + (Owner.Height - Height) / 2);
        else at = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
        at.X = Math.Max(wa.Left, Math.Min(at.X, wa.Right - Width)); at.Y = Math.Max(wa.Top, Math.Min(at.Y, wa.Bottom - Height));
        Location = at;
        nc = new Size(NcW, NcH);
        selfSizing = false;
        ready = true;
        lastWindow = Size;
        SetZoom(TargetZoom(), true);
        UiScale.Changed += OnScale;
        if (MaximizeBox && EditorSettings.GetInt(WindowKey + ".max") == 1) { selfSizing = true; try { WindowState = FormWindowState.Maximized; } finally { selfSizing = false; } }
    }

    // Walk everything that is placed by position (panels' children too; controls that lay out their own insides are left alone).
    void CaptureDesign(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            design[c] = (c.Bounds, c.Font);
            if (c is SearchBox) continue;
            if (c is Panel) CaptureDesign(c);
        }
    }

    Font Scaled(Font f, double k)
    {
        float pt = (float)Math.Round(f.SizeInPoints * k, 1);
        var key = (f.FontFamily.Name, f.Style, (int)Math.Round(pt * 10));
        if (fontCache.Count > 200) fontCache.Clear();
        if (!fontCache.TryGetValue(key, out var r)) fontCache[key] = r = new Font(f.FontFamily, pt, f.Style);
        return r;
    }

    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    // The biggest zoom at which the whole design picture fits the window as it is now.
    double ContentZoom()
    {
        int cw = ClientSize.Width + (VScroll ? SystemInformation.VerticalScrollBarWidth : 0), ch = ClientSize.Height + (HScroll ? SystemInformation.HorizontalScrollBarHeight : 0);
        return Math.Max(MinZoom, Math.Min(cw / (double)designClient.Width, ch / (double)designClient.Height));
    }
    double TargetZoom() => fixedZoom ?? ContentZoom();

    // The design picture at zoom z, centred in the window (empty space at the sides, or above and below, when the window is another shape).
    // At a fixed zoom bigger than the window, the window scrolls instead.
    void SetZoom(double z, bool force = false)
    {
        if (design.Count == 0 || inZoom) return;
        z = Math.Max(MinZoom, Math.Round(z, 3));
        if (!force && Math.Abs(z - zoom) < 0.002 && ClientSize == lastClient) return;
        inZoom = true;
        if (IsHandleCreated) SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);   // no repainting until everything is rearranged
        try
        {
            zoom = z;
            // Scroll bars first (they take room from the client area), only when the contents are bigger than the whole window.
            var full = SizeAt(z);
            int cw = ClientSize.Width + (VScroll ? SystemInformation.VerticalScrollBarWidth : 0), ch = ClientSize.Height + (HScroll ? SystemInformation.HorizontalScrollBarHeight : 0);
            bool scroll = fixedZoom != null && (full.Width > cw || full.Height > ch);
            if (scroll) { AutoScroll = true; AutoScrollMinSize = full; }
            else if (AutoScroll) { AutoScrollMinSize = Size.Empty; AutoScroll = false; }
            PerformLayout();
            lastClient = ClientSize;
            SuspendLayout();
            var sp = AutoScroll ? AutoScrollPosition : Point.Empty;   // 0 or less: how far it is scrolled
            int ox = Math.Max(0, (ClientSize.Width - full.Width) / 2) + sp.X, oy = Math.Max(0, (ClientSize.Height - full.Height) / 2) + sp.Y;
            double fk = z * 96.0 / DeviceDpi;   // points -> pixels at this zoom
            foreach (var kv in design) kv.Key.Font = Scaled(kv.Value.F, fk);
            foreach (var kv in design)
            {
                var c = kv.Key;
                var b = kv.Value.B;
                int dx = c.Parent == this ? ox : 0, dy = c.Parent == this ? oy : 0;
                if (c.AutoSize && c is not TextBoxBase) c.SetBounds(Px(b.X) + dx, Px(b.Y) + dy, 0, 0, BoundsSpecified.Location);   // labels size themselves from their text (a text box only picks its own height)
                else c.SetBounds(Px(b.X) + dx, Px(b.Y) + dy, Px(b.Width), Px(b.Height));
            }
            ZoomChanged();
            ResumeLayout(true);
        }
        finally
        {
            if (IsHandleCreated) SendMessage(Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
            Invalidate(true);
            inZoom = false;
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!ready) return;
        if (WindowState == FormWindowState.Minimized)
        {   // remembered, so coming back from the taskbar isn't taken for a resize by the user
            if (lastState != FormWindowState.Minimized) { beforeMin = lastState; lastState = FormWindowState.Minimized; }
            return;
        }
        if (WindowState == FormWindowState.Normal && !HScroll && !VScroll) nc = new Size(NcW, NcH);
        if (ClientSize.Width < 100 || ClientSize.Height < 100) return;
        lastState = WindowState;
        if (scaleWhileMin) { scaleWhileMin = false; ApplyScale(); return; }
        // A snapped window let out by other means than a drag (Win+Down, a double click on the title bar): the scale's size now.
        if (pendingFree && !moveLoop && !WindowPlace.Bounded(this)) { ApplyScale(); return; }
        if (Size != lastWindow) { lastWindow = Size; if (!selfSizing) fixedZoom = null; }   // resized, snapped or maximized: as big as fits again
        SetZoom(TargetZoom());
    }

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(true); }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x0231: moveLoop = true; sizeDrag = false; boundedAtLoop = ready && WindowPlace.IsSnapped(this); break;   // WM_ENTERSIZEMOVE
            case 0x0214: sizeDrag = true; break;   // WM_SIZING
            case 0x0046:   // WM_WINDOWPOSCHANGING
                if (moveLoop && !sizeDrag && boundedAtLoop && pendingFree && ready)
                {
                    var wp = Marshal.PtrToStructure<WindowPlace.WINDOWPOS>(m.LParam);
                    if ((wp.flags & 0x0001) == 0 && (wp.cx != Width || wp.cy != Height))
                    {
                        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                        if (WindowPlace.ResizeUnsnap(ref m, FreeSize(wa) + nc)) { pendingFree = false; fixedZoom = null; }
                    }
                }
                break;
            case 0x0232:   // WM_EXITSIZEMOVE
                moveLoop = false;
                base.WndProc(ref m);
                if (pendingFree && ready && !WindowPlace.Bounded(this)) ApplyScale();
                return;
        }
        base.WndProc(ref m);
    }

    // ---- remembering
    protected Point? SavedLocation()
    {
        if (EditorSettings.GetInt(WindowKey + ".x") is not int x || EditorSettings.GetInt(WindowKey + ".y") is not int y) return null;
        var spot = new Rectangle(x, y, 120, 60);   // some of the title bar must be on a screen
        return Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(spot)) ? new Point(x, y) : null;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        UiScale.Changed -= OnScale;
        if (!ready) return;   // never laid out: nothing worth remembering
        // Maximized or minimized: the normal-state bounds it goes back to (a minimized window counts as maximized if it was when it was minimized).
        var state = WindowState == FormWindowState.Minimized ? beforeMin : WindowState;
        bool max = state == FormWindowState.Maximized;
        var rb = WindowState == FormWindowState.Normal && !WindowPlace.IsSnapped(this) ? Bounds : WindowPlace.NormalBounds(this);
        if (rb.Width <= 0 || rb.Height <= 0) return;
        static string N(int v) => v.ToString(CultureInfo.InvariantCulture);
        bool keepSize = !pendingFree;   // let out of a snap it would have taken the scale's size: don't remember the old one
        var pairs = new List<(string Key, string Value)>
        {
            (WindowKey + ".x", N(rb.X)), (WindowKey + ".y", N(rb.Y)),
            (WindowKey + ".w", keepSize ? N(rb.Width - nc.Width) : null),
            (WindowKey + ".h", keepSize ? N(rb.Height - nc.Height) : null),
            (WindowKey + ".s", keepSize ? UiScale.Value.ToString("0.###", CultureInfo.InvariantCulture) : null),
        };
        if (MaximizeBox) pairs.Add((WindowKey + ".max", max ? "1" : "0"));
        if (EditorSettings.Get(WindowKey + ".zoom") != null) pairs.Add((WindowKey + ".zoom", null));   // (an older build's setting)
        EditorSettings.SetMany(pairs.ToArray());   // one read and one write of settings.txt
    }
}
