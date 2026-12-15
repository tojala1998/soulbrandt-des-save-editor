using System.Drawing;
using DarkUI.Config;

namespace SaveEditor;

// Menus (the main window's menu bar, the stockpile's Give all list) drawn in the editor's dark colours.
sealed class DarkMenuColors : ProfessionalColorTable
{
    public override Color MenuStripGradientBegin => Colors.GreyBackground;
    public override Color MenuStripGradientEnd => Colors.GreyBackground;
    public override Color MenuItemSelected => Colors.GreySelection;
    public override Color MenuItemSelectedGradientBegin => Colors.GreySelection;
    public override Color MenuItemSelectedGradientEnd => Colors.GreySelection;
    public override Color MenuItemPressedGradientBegin => Colors.LightBackground;
    public override Color MenuItemPressedGradientMiddle => Colors.LightBackground;
    public override Color MenuItemPressedGradientEnd => Colors.LightBackground;
    public override Color MenuItemBorder => Colors.LightBorder;
    public override Color MenuBorder => Colors.LightBorder;
    public override Color ToolStripDropDownBackground => Colors.LightBackground;
    public override Color ImageMarginGradientBegin => Colors.LightBackground;
    public override Color ImageMarginGradientMiddle => Colors.LightBackground;
    public override Color ImageMarginGradientEnd => Colors.LightBackground;
    public override Color SeparatorDark => Colors.LightBorder;
    public override Color SeparatorLight => Colors.LightBackground;
    public override Color CheckBackground => Colors.BlueSelection;
    public override Color CheckSelectedBackground => Colors.BlueHighlight;
    public override Color CheckPressedBackground => Colors.BlueHighlight;
    public override Color ButtonSelectedBorder => Colors.LightBorder;
}

// Right-click and button menus in the Store all / Give all style: a bold first action, grey section labels, separators.
static class DarkMenus
{
    public static ContextMenuStrip New(Font font) => new() { Renderer = new DarkMenuRenderer(), BackColor = Colors.LightBackground, Font = font };
    public static ToolStripMenuItem Action(ToolStripItemCollection into, string text, Action click, bool bold = false, Font font = null, bool enabled = true)
    {
        var it = new ToolStripMenuItem(text) { ForeColor = Colors.LightText, Enabled = enabled };
        if (bold && font != null) it.Font = new Font(font, FontStyle.Bold);
        if (click != null) it.Click += (s, e) => click();
        into.Add(it); return it;
    }
    public static void Label(ToolStripItemCollection into, string text) => into.Add(new ToolStripLabel(text) { ForeColor = Colors.DisabledText });
    public static void Sep(ToolStripItemCollection into) => into.Add(new ToolStripSeparator());

    // A submenu in the same dark style.
    public static ToolStripMenuItem Sub(string text)
    {
        var it = new ToolStripMenuItem(text) { ForeColor = Colors.LightText };
        it.DropDown.Renderer = new DarkMenuRenderer(); it.DropDown.BackColor = Colors.LightBackground;
        return it;
    }

    // For a weapon: "Upgrade path" (when it has more than one) and "Level" (when it has more than one), each ticking the current one.
    // changed runs after the weapon's id changed. Same rules as the level buttons under the hand slots.
    public static void AddWeaponLevels(ToolStripItemCollection into, Item it, Names names, Action changed)
    {
        if (it == null || it.Cat != 0 || !names.Table("weapons").ContainsKey(it.Id)) return;
        uint fam = it.Id / 100; var paths = names.PathsOf(fam);
        int off = (int)(it.Id % 100), cp = Names.PathOf(fam, off), lv = Names.LevelOf(fam, off);
        if (paths.Count > 1)
        {
            var sub = Sub("Upgrade path");
            foreach (var p in paths)
            {
                int path = p;
                var x = new ToolStripMenuItem(names.PathLabel(fam, p)) { ForeColor = Colors.LightText, Checked = p == cp };
                x.Click += (s, e) => { if (LevelStrip.ApplyPath(it, names, path)) changed(); };
                sub.DropDownItems.Add(x);
            }
            into.Add(sub);
        }
        var levels = Enumerable.Range(0, 11).Where(l => LevelStrip.Fits(names, fam, cp, l)).ToList();
        if (levels.Count > 1)
        {
            var sub = Sub("Level");
            foreach (var l in levels)
            {
                int level = l;
                var x = new ToolStripMenuItem("+" + l) { ForeColor = Colors.LightText, Checked = l == lv };
                x.Click += (s, e) => { if (LevelStrip.ApplyLevel(it, names, level)) changed(); };
                sub.DropDownItems.Add(x);
            }
            into.Add(sub);
        }
    }

    // A button that opens a menu (left or right click) and closes it when clicked a second time. The click on the button first closes the
    // menu on its own (a click outside it), so a press that lands on the button just after that is the "second time" and doesn't reopen it.
    // place: sets up the menu (font) and says where it opens, relative to the button.
    public static void Attach(Control button, ContextMenuStrip menu, Func<Point> place)
    {
        long closedAt = -1000;
        bool closedByThisButton = false;
        menu.Closed += (s, e) =>
        {
            closedAt = Environment.TickCount64;
            closedByThisButton = e.CloseReason == ToolStripDropDownCloseReason.AppClicked && button.ClientRectangle.Contains(button.PointToClient(Cursor.Position));
        };
        void Toggle()
        {
            if (menu.Visible) { menu.Close(); return; }
            if (closedByThisButton && Environment.TickCount64 - closedAt < 400) { closedByThisButton = false; return; }   // the second click
            menu.Show(button, place());
        }
        button.Click += (s, e) => Toggle();   // left click, Space or Enter
        button.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) Toggle(); };
    }
}

sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkMenuColors()) { RoundedEdges = false; }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Colors.LightText : Colors.DisabledText;
        base.OnRenderItemText(e);
    }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Colors.LightText;
        base.OnRenderArrow(e);
    }
}
