namespace DarkUI.Config
{
    public interface IZoomHost { double ZoomFactor { get; } }

    public sealed class Consts
    {
        public static int Padding = 10;

        // Window zoom (1.0 = the 96 dpi design), the fallback for a control that isn't in a window that scales itself (see ZoomOf).
        public static double Zoom = 1;

        // Windows that scale themselves (the editor's main window and its dialogs) say what their zoom is, so two of them can be open at different zooms
        // (on two monitors). A control asks the window it sits in; anything else falls back to the global Zoom above.
        public static double ZoomOf(System.Windows.Forms.Control c)
        {
            for (int n = 0; c != null && n < 30; n++)
            {
                if (c is IZoomHost h && h.ZoomFactor > 0) return h.ZoomFactor;
                c = c.Parent ?? (c as System.Windows.Forms.Form)?.Owner;
            }
            return Zoom;
        }
        public static int PxOf(System.Windows.Forms.Control c, int v) { return (int)System.Math.Round(v * ZoomOf(c)); }
        public static int ScrollSize(System.Windows.Forms.Control c) { return System.Math.Max(10, PxOf(c, 15)); }
        public static int ArrowSize(System.Windows.Forms.Control c) { return ScrollSize(c); }
        public static int ThumbMin(System.Windows.Forms.Control c) { return PxOf(c, 11); }
        public static int CheckSize(System.Windows.Forms.Control c) { return PxOf(c, 12); }
        public static int HeaderSize(System.Windows.Forms.Control c) { return PxOf(c, 25); }
    }
}
