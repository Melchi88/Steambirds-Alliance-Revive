using System.Diagnostics;

namespace SteambirdsLauncher.UI;

// "Show me": a pulsing frame around a part of an editor for a moment. A window of its own, so nothing under it is
// repainted or changed, and clicks go through it.
internal sealed class HelpHighlight : Form
{
    private const int Milliseconds = 2800;
    private static readonly Color Hole = Color.FromArgb(1, 2, 3);

    private readonly Stopwatch watch = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 40 };
    private static HelpHighlight? shown;

    private HelpHighlight(Rectangle screen)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Hole;
        TransparencyKey = Hole;
        DoubleBuffered = true;
        int margin = LogicalToDeviceUnits(8);
        Bounds = Rectangle.Inflate(screen, margin, margin);
        timer.Tick += (_, _) =>
        {
            if (watch.ElapsedMilliseconds >= Milliseconds) Close();
            else Invalidate();
        };
    }

    public static void Flash(Rectangle screen, Action? done = null)
    {
        shown?.Close();
        var frame = new HelpHighlight(screen);
        shown = frame;
        frame.FormClosed += (_, _) =>
        {
            if (ReferenceEquals(shown, frame)) shown = null;
            frame.timer.Dispose();
            done?.Invoke();
        };
        frame.Show();
        frame.timer.Start();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int transparent = 0x20, toolWindow = 0x80, layered = 0x80000, noActivate = 0x08000000;
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= transparent | toolWindow | layered | noActivate;
            return parameters;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        double wave = (Math.Sin(watch.ElapsedMilliseconds / 110.0) + 1) / 2;
        int width = LogicalToDeviceUnits(3) + (int)(wave * LogicalToDeviceUnits(4));
        using var pen = new Pen(Theme.P.Accent, width);
        int half = width / 2 + 1;
        e.Graphics.DrawRectangle(pen, half, half, ClientSize.Width - half * 2 - 1, ClientSize.Height - half * 2 - 1);
    }
}
