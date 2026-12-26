using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// A small bar chart of a crowd resistance (Settings > Units): one bar for each number of pilots near the unit, as tall as the share of each
// hit the unit takes with that many. Hover a bar to read it. Drawn from the palette, so it follows the dark and light themes.
internal sealed class ResistanceChart : Control, IThemeDrawn
{
    // The most pilots shown (the game's ladder ends at 36).
    public const int Pilots = 40;

    private readonly double[] percent = new double[Pilots + 1];
    private bool hasValues;
    private int hover;

    public ResistanceChart()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Margin = new Padding(3, 4, 3, 6);
        TabStop = false;
        Cursor = Cursors.Default;
    }

    // percentOf(n) is the percent of each hit the unit takes with n pilots near it; null clears the chart.
    public void SetValues(Func<int, double>? percentOf)
    {
        hasValues = percentOf != null;
        if (percentOf != null)
        {
            for (int n = 1; n <= Pilots; n++)
            {
                double value = percentOf(n);
                percent[n] = double.IsNaN(value) ? 100.0 : Math.Clamp(value, 0.0, 500.0);
            }
        }
        hover = 0;
        // What a screen reader says: the pilots where the share changes.
        AccessibleDescription = percentOf == null ? "" : string.Join(", ", Enumerable.Range(1, Pilots).Where(n => n == 1 || percent[n] != percent[n - 1]).Select(n => n + ": " + percent[n].ToString("0.#") + "%"));
        Invalidate();
    }

    private Rectangle Plot()
    {
        int left = Dpi.Px(this, 38), top = Dpi.Px(this, 10), right = Dpi.Px(this, 10), bottom = Dpi.Px(this, 24);
        return new Rectangle(left, top, Math.Max(10, Width - left - right), Math.Max(10, Height - top - bottom));
    }

    private double Ceiling()
    {
        double most = 100.0;
        for (int n = 1; n <= Pilots; n++) most = Math.Max(most, percent[n]);
        return Math.Ceiling(most / 50.0) * 50.0;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Rectangle plot = Plot();
        int at = 0;
        if (hasValues && plot.Contains(e.Location)) at = Math.Clamp((e.X - plot.Left) * Pilots / plot.Width + 1, 1, Pilots);
        if (at == hover) return;
        hover = at;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hover == 0) return;
        hover = 0;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Theme.Palette p = Theme.P;
        Color backdrop = Dpi.BackdropOf(this);
        g.Clear(backdrop);
        Dpi.Smooth(g);

        var plate = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = Dpi.Rounded(plate, Dpi.Px(this, 6)))
        using (var fill = new SolidBrush(p.Input))
        using (var border = new Pen(p.Border))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }
        if (!hasValues) return;

        Rectangle plot = Plot();
        double top = Ceiling();
        Font small = Font;
        TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;

        // Gridlines and the percent at their left.
        using (var grid = new Pen(Theme.Blend(p.Input, p.Border, 0.7f)))
        {
            for (double line = 0; line <= top + 0.01; line += top > 100.0 ? 100.0 : 50.0)
            {
                int y = plot.Bottom - (int)Math.Round(line / top * plot.Height);
                g.DrawLine(grid, plot.Left, y, plot.Right, y);
                TextRenderer.DrawText(g, line.ToString("0") + "%", small, new Rectangle(0, y - Dpi.Px(this, 8), plot.Left - Dpi.Px(this, 4), Dpi.Px(this, 16)), p.Muted,
                    flags | TextFormatFlags.Right);
            }
        }

        // One bar for each number of pilots.
        float barWidth = plot.Width / (float)Pilots;
        Color bar = Theme.Blend(p.Input, p.Accent, 0.78f);
        Color hot = p.Accent;
        using (var barBrush = new SolidBrush(bar))
        using (var hotBrush = new SolidBrush(hot))
        {
            for (int n = 1; n <= Pilots; n++)
            {
                int height = (int)Math.Round(percent[n] / top * plot.Height);
                if (height <= 0) continue;
                float x = plot.Left + (n - 1) * barWidth;
                float gap = barWidth >= 6f ? 1f : 0f;
                g.FillRectangle(n == hover ? hotBrush : barBrush, x + gap / 2f, plot.Bottom - height, Math.Max(1f, barWidth - gap), height);
            }
        }

        // The numbers of pilots under it.
        foreach (int n in new[] { 1, 5, 10, 20, 30, 40 })
        {
            int x = plot.Left + (int)Math.Round((n - 0.5f) * barWidth);
            TextRenderer.DrawText(g, n.ToString(), small, new Rectangle(x - Dpi.Px(this, 14), plot.Bottom + Dpi.Px(this, 2), Dpi.Px(this, 28), Dpi.Px(this, 16)), p.Muted,
                flags | TextFormatFlags.HorizontalCenter);
        }

        // What the bar under the pointer says.
        if (hover > 0)
        {
            string text = Localized.Pilots(hover) + ": " + percent[hover].ToString("0.#") + "%";
            Size size = TextRenderer.MeasureText(g, text, small, new Size(int.MaxValue, int.MaxValue), flags);
            bool onRight = hover <= Pilots / 2;
            var box = new Rectangle(onRight ? plot.Right - size.Width - Dpi.Px(this, 14) : plot.Left + Dpi.Px(this, 4), plot.Top, size.Width + Dpi.Px(this, 10), size.Height + Dpi.Px(this, 4));
            using (GraphicsPath path = Dpi.Rounded(box, Dpi.Px(this, 4)))
            using (var fill = new SolidBrush(p.Surface))
            using (var border = new Pen(p.BorderStrong))
            {
                g.FillPath(fill, path);
                g.DrawPath(border, path);
            }
            TextRenderer.DrawText(g, text, small, box, p.Text, flags | TextFormatFlags.HorizontalCenter);
        }
    }

    // The words of the readout, in the launcher's language.
    private static class Localized
    {
        public static string Pilots(int count) => count == 1 ? L.T("1 pilot") : L.F("{0} pilots", count);
    }
}
