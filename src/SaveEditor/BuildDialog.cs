using System.Drawing;
using System.Drawing.Drawing2D;
using DarkUI.Config;
using DarkUI.Controls;
using DarkUI.Forms;

namespace SaveEditor;

// "Building editor from your game files": the first-run step that reads the user's own copy of the game (and the one after an update that reads
// more from it), with a progress bar. The steps run one after another off the window's thread; each has a share of the bar and can say how far
// through it is. The window stays up a moment even when the work is quick, so it reads as a step and not a flicker.
public sealed class BuildDialog : DarkForm
{
    // Work gets a callback: (what it is doing now or null, how far through this step 0..1).
    public sealed record Step(string Label, double Share, Action<Action<string, double>> Work);

    readonly IReadOnlyList<Step> steps;
    readonly DarkLabel lblStep = new() { AutoSize = false };
    readonly DarkLabel lblPct = new() { AutoSize = false, TextAlign = ContentAlignment.TopRight };
    readonly Bar bar = new();
    readonly System.Windows.Forms.Timer tick = new() { Interval = 15 };
    double target, shown, creepTo;   // parts of the whole bar, 0..1
    readonly List<(double At, string Label)> marks = new();   // what was being done where on the bar: the text follows the bar, not the work
    bool done;
    Exception error;

    // Runs the steps with the window up. False (and the error) if a step failed.
    // title and footer: the bold heading and the grey line under the bar (the first-run build's, unless given).
    public static bool Run(IWin32Window owner, IReadOnlyList<Step> steps, out Exception error, string title = null, string footer = null)
    {
        using var d = new BuildDialog(steps, title ?? "Building editor from your game files", footer ?? "This is done once. Nothing from the game comes with the editor.");
        if (owner == null || owner is Form { Visible: false }) { d.StartPosition = FormStartPosition.CenterScreen; owner = null; }
        var result = d.ShowDialog(owner);
        error = d.error ?? (result == DialogResult.OK ? null : new OperationCanceledException("The window was closed before it finished."));
        return error == null;
    }

    BuildDialog(IReadOnlyList<Step> steps, string title, string footer)
    {
        this.steps = steps; AppIcon.Apply(this);
        Text = "Soulbrandt Save Editor";
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96f, 96f);
        Font = new Font("Segoe UI", 9.5f);
        StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false; MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = true;
        ClientSize = new Size(500, 150);

        Controls.Add(new DarkLabel { Text = title, AutoSize = true, Location = new Point(22, 18), Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = MainForm.GoldColor });
        lblStep.SetBounds(22, 58, 390, 22); Controls.Add(lblStep);
        lblPct.SetBounds(412, 58, 66, 22); Controls.Add(lblPct);
        bar.SetBounds(22, 84, 456, 12); Controls.Add(bar);
        Controls.Add(new DarkLabel { Text = footer, AutoSize = true, Location = new Point(22, 112), ForeColor = Colors.DisabledText, Font = new Font("Segoe UI", 8.5f) });
        tick.Tick += (s, e) => Animate();
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Refresh();   // drawn before any work starts
        tick.Start();
        var started = DateTime.UtcNow;
        double total = steps.Sum(s => s.Share), at = 0;
        try
        {
            foreach (var st in steps)
            {
                double from = at / total, span = st.Share / total;
                Report(st.Label, from, from + span * 0.85);
                void Progress(string label, double frac)
                {
                    frac = Math.Clamp(frac, 0, 1);
                    try { BeginInvoke((Action)(() => Report(label ?? st.Label, from + span * frac, from + span * Math.Max(0.85, frac + 0.1)))); } catch (Exception) { }
                }
                await Task.Run(() => st.Work(Progress));
                at += st.Share;
                target = Math.Max(target, at / total);
            }
            target = creepTo = 1;
            while (shown < 1) await Task.Delay(15);   // let the bar fill
            done = true; lblStep.Text = "Done";
            var left = TimeSpan.FromMilliseconds(1200) - (DateTime.UtcNow - started);
            await Task.Delay(left > TimeSpan.FromMilliseconds(300) ? left : TimeSpan.FromMilliseconds(300));
        }
        catch (Exception ex) { error = ex; }
        tick.Stop();
        DialogResult = error == null ? DialogResult.OK : DialogResult.Abort;
    }

    // Alt+F4 or Close on the taskbar button can't close the window while the steps run: the work would carry on unseen and count as done.
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && DialogResult == DialogResult.None) e.Cancel = true;
        base.OnFormClosing(e);
    }

    void Report(string label, double reached, double creep)
    {
        marks.Add((Math.Min(1, reached), label));
        target = Math.Max(target, Math.Min(1, reached));
        creepTo = Math.Max(creepTo, Math.Min(1, Math.Max(reached, creep)));
    }

    // The bar eases toward where the work has got to (never faster than about a full bar a second, so a quick build still reads as one), and while a
    // step runs it creeps on slowly within that step's part.
    void Animate()
    {
        if (target < creepTo) target += (creepTo - target) * 0.02;
        double d = target - shown;
        shown = d < 0.002 ? Math.Max(shown, target) : shown + Math.Min(d * 0.15, 0.014);
        bar.Value = shown; bar.Invalidate();
        lblPct.Text = (int)Math.Floor(shown * 100) + "%";
        if (!done && marks.LastOrDefault(m => m.At <= shown + 0.001).Label is string now && lblStep.Text != now + "…") lblStep.Text = now + "…";
    }

    sealed class Bar : Control
    {
        public double Value;
        public Bar() => SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Colors.GreyBackground);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var track = Pill(r)) using (var b = new SolidBrush(Color.FromArgb(52, 54, 57))) g.FillPath(b, track);
            float w = (float)(r.Width * Math.Clamp(Value, 0, 1));
            if (w < 1) return;
            var f = new RectangleF(r.X, r.Y, Math.Max(w, r.Height), r.Height);
            using var fill = Pill(f);
            using var grad = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.FromArgb(150, 116, 52), MainForm.GoldColor, LinearGradientMode.Horizontal);
            g.FillPath(grad, fill);
        }

        static GraphicsPath Pill(RectangleF r)
        {
            float d = r.Height;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }
    }
}
