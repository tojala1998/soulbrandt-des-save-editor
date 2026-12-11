namespace DarkUI.Config
{
    public sealed class Consts
    {
        public static int Padding = 10;

        // Window zoom (1.0 = the 96 dpi design). The editor sets this and the sizes below whenever its window is resized.
        public static double Zoom = 1;
        public static int HeaderHeight = 25;
        public static int Px(int v) { return (int)System.Math.Round(v * Zoom); }

        public static int ScrollBarSize = 15;
        public static int ArrowButtonSize = 15;
        public static int MinimumThumbSize = 11;

        public static int CheckBoxSize = 12;
        public static int RadioButtonSize = 12;

        public const int ToolWindowHeaderSize = 25;
        public const int DocumentTabAreaSize = 24;
        public const int ToolWindowTabAreaSize = 21;
    }
}
