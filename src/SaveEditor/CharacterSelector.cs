using System.Drawing;
using System.Drawing.Drawing2D;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

// The first window: every character found in Soulbrandt's save folders (normal first, then co-op). Double-click one to edit it.
public sealed class CharacterSelector : DarkForm
{
    readonly List<CharacterSave> chars;
    readonly List<CharCard> cards = new();
    readonly Panel host = new() { AutoScroll = true };
    readonly DarkButton btnOpen = new() { Text = "Edit this character", Enabled = false };
    readonly DarkButton btnBrowse = new() { Text = "Browse for a file…" };
    readonly DarkButton btnCancel = new() { Text = "Quit" };
    readonly ToolTip tip = new() { InitialDelay = 500, AutoPopDelay = 12000 };
    readonly DarkButton btnFolder = new() { Text = "Choose folder…" };
    readonly DarkButton btnDefault = new() { Text = "Use Soulbrandt's folders" };
    readonly string customFolder;
    public CharacterSave Chosen { get; private set; }
    public bool Reload { get; private set; }   // the folder was changed: the selector is made again

    public CharacterSelector(string extraFolder = null)
    {
        customFolder = extraFolder ?? EditorSettings.SaveFolder;
        if (customFolder != null && !Directory.Exists(customFolder)) customFolder = null;   // (a folder that is gone: Soulbrandt's own again)
        Text = "Soulbrandt Save Editor  -  Choose a character";
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterScreen; MinimizeBox = true; MaximizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        chars = SaveLibrary.Discover(out var searched, customFolder);
        int listH = chars.Count == 0 ? 300 : Math.Clamp(chars.Count * 96 + 4, 200, 560);   // the window fits its list (it scrolls past 5 or 6)
        ClientSize = new Size(560, listH + 184);
        Controls.Add(new DarkLabel { Text = "Choose a character", AutoSize = true, Font = new Font("Segoe UI", 14f), Location = new Point(16, 12) });
        Controls.Add(new DarkLabel
        {
            Text = chars.Count > 0 ? (customFolder != null ? "Folder: " + (customFolder.Length > 60 ? "…" + customFolder.Substring(customFolder.Length - 59) : customFolder) : "Found in Soulbrandt's save folders. Double-click one to edit it.") : "No characters were found.",
            AutoSize = true, ForeColor = Colors.DisabledText, Location = new Point(18, 46)
        });
        host.SetBounds(16, 76, 528, listH); host.BackColor = Colors.GreyBackground;
        Controls.Add(host);

        if (chars.Count == 0)
        {
            host.Controls.Add(new DarkLabel
            {
                AutoSize = false, Location = new Point(12, 12), Size = new Size(500, 280), ForeColor = Colors.LightText,
                Text = customFolder != null ? NoCharsMessage(customFolder) : "Soulbrandt has no characters saved yet, or its saves are somewhere the editor didn't look. Start the game once and make a character, or use \"Browse for a file…\" to pick a USER.DAT yourself.\n\nWhere I looked:\n"
                       + (searched.Count == 0 ? "(no Soulbrandt data folder was found)" : string.Join("\n", searched))
            });
        }
        else
        {
            int y = 0;
            foreach (var c in chars)
            {
                var card = new CharCard(c) { Location = new Point(0, y), Size = new Size(510, 88) };
                card.Selected += () => Pick(card);
                card.Opened += () => { Pick(card); Open(); };
                tip.SetToolTip(card, c.Folder + "\n" + string.Join("\n", c.Files.Select(Path.GetFileName)) + "  (saved to both)");
                cards.Add(card); host.Controls.Add(card); y += 96;
            }
            host.AutoScrollMinSize = new Size(0, y);
            host.Resize += (s, e) => LayoutCards();
        }

        int by = 76 + listH + 16;
        btnOpen.SetBounds(16, by, 190, 34); btnBrowse.SetBounds(214, by, 170, 34); btnCancel.SetBounds(444, by, 100, 34);
        Controls.Add(btnOpen); Controls.Add(btnBrowse); Controls.Add(btnCancel);
        btnFolder.SetBounds(16, by + 44, 190, 34); btnDefault.SetBounds(214, by + 44, 330, 34); btnDefault.Enabled = customFolder != null;
        Controls.Add(btnFolder); Controls.Add(btnDefault);
        tip.SetToolTip(btnFolder, "Choose the folder of character files this window lists (kept for next time)");
        tip.SetToolTip(btnDefault, "Go back to the folders Soulbrandt keeps its saves in");
        btnFolder.Click += (s, e) => ChooseFolder();
        btnDefault.Click += (s, e) => { EditorSettings.SaveFolder = null; Reload = true; DialogResult = DialogResult.Retry; };
        btnOpen.Click += (s, e) => Open();
        btnBrowse.Click += (s, e) => Browse();
        btnCancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
        AcceptButton = btnOpen; CancelButton = btnCancel;
        if (cards.Count > 0) Pick(cards[0]);
    }

    void LayoutCards() { foreach (var c in cards) c.Width = host.ClientSize.Width - 2; }

    protected override void OnShown(EventArgs e) { base.OnShown(e); LayoutCards(); }

    CharCard picked;
    void Pick(CharCard c)
    {
        picked = c;
        foreach (var k in cards) k.IsPicked = k == c;
        btnOpen.Enabled = c != null;
        if (c != null) host.ScrollControlIntoView(c);
    }

    void Open() { if (picked == null) return; Chosen = picked.Character; DialogResult = DialogResult.OK; }

    static string NoCharsMessage(string folder)
    {
        bool hasDat = false; try { hasDat = Directory.GetFiles(folder, "*USER.DAT").Length > 0; } catch (Exception) { }
        return "No Demon's Souls characters were found in:\n" + folder + "\n\n" + (hasDat
            ? "The folder has *USER.DAT files, but none of them could be read as a character. A save copied from a real PS3 is encrypted (it comes with a PARAM.PFD file), and the editor can only read decrypted saves for now. Decrypt it first, then choose the folder again."
            : "A character folder holds files such as USER.DAT and 02USER.DAT. Choose the folder that contains them, or use \"Browse for a file\" to open one file.");
    }

    void ChooseFolder()
    {
        using var dlg = new FolderBrowserDialog { Description = "Choose the folder that holds the character files (USER.DAT, 02USER.DAT ...). The editor lists it from now on.", UseDescriptionForTitle = true, InitialDirectory = customFolder ?? (chars.Count > 0 ? chars[0].Folder : "") };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        EditorSettings.SaveFolder = dlg.SelectedPath; Reload = true; DialogResult = DialogResult.Retry;
    }

    void Browse()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Open a character file (for example 02USER.DAT)", Filter = "Demon's Souls character (*USER.DAT)|*USER.DAT|All files|*.*",
            InitialDirectory = chars.Count > 0 ? chars[0].Folder : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        Chosen = SaveLibrary.ForPath(dlg.FileName); DialogResult = DialogResult.OK;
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

    // One character: its portrait on the left, then three rows: name (with a Co-op tag), soul level, and when it was last saved.
    sealed class CharCard : Control
    {
        public readonly CharacterSave Character;
        public bool IsPicked { get => picked; set { picked = value; Invalidate(); } }
        public event Action Selected, Opened;
        bool picked, hot;
        Bitmap portrait;

        public CharCard(CharacterSave c)
        {
            Character = c;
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
            using (var pen = new Pen(picked ? Color.FromArgb(214, 178, 100) : Color.FromArgb(60, 60, 60), picked ? 2 * k : 1))
                g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);

            int box = (int)(64 * k), px = (int)(12 * k), py = (Height - box) / 2;
            if (portrait == null || portrait.Width != box) { portrait?.Dispose(); portrait = Portrait(Character, box); }
            g.DrawImage(portrait, px, py, box, box);

            int tx = px + box + (int)(16 * k);
            using var nameFont = new Font("Segoe UI", 13f * k, FontStyle.Bold);
            using var textFont = new Font("Segoe UI", 10f * k);
            using var gold = new SolidBrush(Color.FromArgb(226, 190, 110));
            using var light = new SolidBrush(Colors.LightText);
            using var dim = new SolidBrush(Colors.DisabledText);
            float y = 10 * k;
            g.DrawString(Character.Name, nameFont, gold, tx, y);
            if (Character.IsCoop)
            {
                float w = g.MeasureString(Character.Name, nameFont, int.MaxValue, StringFormat.GenericTypographic).Width;
                using var tag = new SolidBrush(Color.FromArgb(120, 170, 220));
                g.DrawString("[Co-op]", textFont, tag, tx + w + 8 * k, y + 3 * k);
            }
            else if (Character.IsPs3)
            {
                float w = g.MeasureString(Character.Name, nameFont, int.MaxValue, StringFormat.GenericTypographic).Width;
                using var tag = new SolidBrush(Color.FromArgb(150, 200, 130));
                g.DrawString("[PS3 save]", textFont, tag, tx + w + 8 * k, y + 3 * k);
            }
            g.DrawString("Soul Level " + Character.Level, textFont, light, tx, y + 30 * k);
            g.DrawString("Last saved " + Character.Saved.ToString("g"), textFont, dim, tx, y + 52 * k);
        }

        // The game draws a character's face from its appearance data; the save holds no picture, so each character gets a crest in its class colour.
        static Bitmap Portrait(CharacterSave c, int size)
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
                using var pen = new Pen(Color.FromArgb(214, 178, 100), Math.Max(2, size / 28f)); g.DrawPath(pen, path);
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

        protected override void Dispose(bool disposing) { if (disposing) portrait?.Dispose(); base.Dispose(disposing); }
    }
}
