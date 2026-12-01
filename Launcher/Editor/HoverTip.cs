using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The small window the map canvas shows beside the cursor while Alt is held: the text (one line under the other) in the
// palette of the theme, like the other tooltips of the launcher. It never takes the focus and the mouse goes through it, so
// it changes nothing about what is under the cursor, and it is an owned window, so it follows the launcher and stays off the taskbar.
internal sealed class HoverTip : Form
{
    private const int PadX = 10;
    private const int PadY = 6;
    private const int WsExToolWindow = 0x80;
    private const int WsExNoActivate = 0x08000000;
    private const int WmNcHitTest = 0x84;
    private const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding;

    private readonly Font tipFont;
    private string text = "";

    public HoverTip()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        tipFont = new Font(DefaultFont.FontFamily, DefaultFont.SizeInPoints + 1f);
        Font = tipFont;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WsExToolWindow | WsExNoActivate;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        // HTTRANSPARENT: the window under this one gets the mouse (and the cursor does not "leave" the canvas).
        if (m.Msg == WmNcHitTest)
        {
            m.Result = (IntPtr)(-1);
            return;
        }
        base.WndProc(ref m);
    }

    // Shows the text beside the cursor (a point of the screen): to its lower right, or the other side of it when the text would
    // go off the screen.
    public void ShowAt(Form? owner, string newText, Point cursor)
    {
        if (newText != text)
        {
            text = newText;
            Size size = TextRenderer.MeasureText(text, tipFont, new Size(int.MaxValue, int.MaxValue), Flags);
            ClientSize = new Size(size.Width + 2 * PadX, size.Height + 2 * PadY);
            Invalidate();
        }

        int gap = (int)(22 * DeviceDpi / 96.0);
        Rectangle area = Screen.FromPoint(cursor).WorkingArea;
        int x = cursor.X + gap;
        int y = cursor.Y + gap;
        if (x + Width > area.Right) x = cursor.X - gap - Width;
        if (y + Height > area.Bottom) y = cursor.Y - gap - Height;
        x = Math.Max(area.Left, x);
        y = Math.Max(area.Top, y);
        if (Location != new Point(x, y)) Location = new Point(x, y);

        if (!Visible) Show(owner);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        e.Graphics.Clear(Theme.Blend(p.Surface, p.SurfaceAlt, 0.5f));
        using (var border = new Pen(Theme.Blend(p.Border, p.Accent, 0.35f))) e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        TextRenderer.DrawText(e.Graphics, text, tipFont, new Point(PadX, PadY), p.Text, Flags);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) tipFont.Dispose();
    }
}
