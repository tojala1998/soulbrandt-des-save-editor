using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Draws icon 2 (sword and quill in a ring) at each Windows icon size and writes a PNG-compressed .ico, plus a preview strip.
string outDir = args[0];
int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
Color bg = Color.FromArgb(30, 30, 30), edge = Color.FromArgb(58, 58, 58), gold = Color.FromArgb(212, 169, 78), dim = Color.FromArgb(138, 116, 64), steel = Color.FromArgb(216, 216, 216);
var pngs = new List<byte[]>();
foreach (int s in sizes)
{
    using var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(bmp))
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.Clear(Color.Transparent);
        float k = s / 120f; g.ScaleTransform(k, k);
        float boost = s <= 24 ? 2.2f : s <= 48 ? 1.5f : 1f;   // thin lines would vanish at small sizes
        using (var p = Rounded(1, 1, 118, 118, 22)) { using var b = new SolidBrush(bg); g.FillPath(b, p); if (s >= 32) { using var pe = new Pen(edge, 2); g.DrawPath(pe, p); } }
        using (var pe = new Pen(dim, 3 * boost)) g.DrawEllipse(pe, 16, 16, 88, 88);
        // quill
        using (var q = new GraphicsPath())
        {
            q.AddBezier(88, 92, 70, 78, 44, 52, 32, 26); q.AddBezier(32, 26, 52, 38, 76, 60, 92, 86); q.CloseFigure();
            using var b = new SolidBrush(gold); g.FillPath(b, q);
        }
        using (var pe = new Pen(gold, 3 * boost) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pe, 92, 86, 98, 98);
        if (s >= 48) using (var pe = new Pen(bg, 1.5f)) g.DrawLine(pe, 40, 34, 70, 66);
        // sword: blade, guard, grip
        using (var blade = new GraphicsPath())
        {
            blade.AddPolygon(new PointF[] { new(30 - boost, 92), new(82, 30), new(90, 26), new(88, 35), new(36 + boost, 96) });
            using var b = new SolidBrush(steel); g.FillPath(b, blade);
        }
        var st = g.Save();
        g.TranslateTransform(35, 86); g.RotateTransform(-50);
        using (var b = new SolidBrush(gold)) g.FillRectangle(b, -9 - boost, -2.5f - boost / 2, 18 + 2 * boost, 5 + boost);
        g.Restore(st);
        using (var pe = new Pen(gold, 4 * Math.Min(boost, 1.5f)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pe, 31, 93, 24, 101);
    }
    using var ms = new MemoryStream(); bmp.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray());
    File.WriteAllBytes(Path.Combine(outDir, $"icon-{s}.png"), ms.ToArray());
}
// .ico: header, directory, then the PNGs
using (var f = new BinaryWriter(File.Create(Path.Combine(outDir, "app.ico"))))
{
    f.Write((short)0); f.Write((short)1); f.Write((short)sizes.Length);
    int offset = 6 + 16 * sizes.Length;
    for (int i = 0; i < sizes.Length; i++)
    {
        f.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); f.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); f.Write((byte)0); f.Write((byte)0);
        f.Write((short)1); f.Write((short)32); f.Write(pngs[i].Length); f.Write(offset); offset += pngs[i].Length;
    }
    foreach (var p in pngs) f.Write(p);
}
// preview: each size at 1:1 on a dark and a light strip, and the 256 one
using (var prev = new Bitmap(760, 300))
using (var g = Graphics.FromImage(prev))
{
    g.Clear(Color.FromArgb(32, 32, 32));
    using (var lb = new SolidBrush(Color.FromArgb(238, 238, 238))) g.FillRectangle(lb, 0, 150, 760, 150);
    int x = 10;
    foreach (int s in sizes.Where(z => z <= 128))
    {
        using var im = Image.FromFile(Path.Combine(outDir, $"icon-{s}.png"));
        g.DrawImage(im, x, 75 - s / 2, s, s); g.DrawImage(im, x, 225 - s / 2, s, s); x += s + 14;
    }
    using var big = Image.FromFile(Path.Combine(outDir, "icon-256.png"));
    g.DrawImage(big, 490, 10, 256, 256);
    prev.Save(Path.Combine(outDir, "preview.png"));
}
Console.WriteLine("ok");

static GraphicsPath Rounded(float x, float y, float w, float h, float r)
{
    var p = new GraphicsPath(); float d = 2 * r;
    p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90); p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90); p.CloseFigure();
    return p;
}
