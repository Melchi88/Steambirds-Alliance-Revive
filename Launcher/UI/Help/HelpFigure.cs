using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace SteambirdsLauncher.UI;

// An animated diagram of a help page. It is drawn by the launcher from the colors of the theme, with shapes of its own (no
// picture of the game), on a sheet 720 units wide that is scaled to the page. The diagrams are in UI\Help\Figures.
internal abstract class HelpFigure
{
    public const float Width = 720f;

    // The height of the sheet, in the same units.
    protected virtual float Height => 260f;

    public float Ratio => Height / Width;

    // Seconds of one run of the animation.
    protected virtual double Period => 8;

    public void Draw(Graphics g, Rectangle area, double seconds)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        Theme.Palette p = Theme.P;
        using (var back = new SolidBrush(p.Surface)) g.FillRectangle(back, area);
        g.TranslateTransform(area.X, area.Y);
        float scale = area.Width / Width;
        g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        double t = seconds % Period;
        using var sketch = new Sketch(g, p);
        try
        {
            Paint(sketch, t < 0 ? 0 : t);
        }
        catch (Exception e) when (e is OutOfMemoryException or ArgumentException)
        {
            // GDI+ reports a shape it cannot draw as one of these. The rest of the page still paints.
        }
    }

    protected abstract void Paint(Sketch s, double t);

    // 0 before "from", 1 after "to", eased in between.
    protected static float Phase(double t, double from, double to)
    {
        float x = (float)Math.Clamp((t - from) / Math.Max(0.001, to - from), 0, 1);
        return x * x * (3 - 2 * x);
    }

    protected static float Lerp(float a, float b, float amount) => a + (b - a) * amount;

    protected static PointF Lerp(PointF a, PointF b, float amount) => new PointF(Lerp(a.X, b.X, amount), Lerp(a.Y, b.Y, amount));

    // A point at "radius" from the center; angle in degrees, 0 = right, clockwise.
    protected static PointF Around(float x, float y, double degrees, float radius)
    {
        double a = degrees * Math.PI / 180;
        return new PointF(x + (float)Math.Cos(a) * radius, y + (float)Math.Sin(a) * radius);
    }

    protected static float AngleTo(PointF from, PointF to) => (float)(Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI);
}

// The strokes the diagrams are made of.
internal sealed class Sketch : IDisposable
{
    private readonly Graphics g;
    private readonly Dictionary<(float Size, bool Bold), Font> fonts = new Dictionary<(float, bool), Font>();

    public Sketch(Graphics graphics, Theme.Palette palette)
    {
        g = graphics;
        P = palette;
    }

    public Theme.Palette P { get; }

    // Colors of the roles in the diagrams: the player's plane, the enemies and what is highlighted.
    public Color Player => Theme.Dark ? Color.FromArgb(110, 196, 255) : Color.FromArgb(20, 110, 190);
    public Color Enemy => P.Ember;
    public Color Mark => P.Accent;

    public Color Fade(Color color, float amount) => Color.FromArgb((int)(Math.Clamp(amount, 0f, 1f) * color.A), color);

    public Color Tint(Color color, float amount) => Theme.Blend(P.Surface, color, amount);

    private Font FontOf(float size, bool bold)
    {
        if (!fonts.TryGetValue((size, bold), out Font? font))
        {
            font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
            fonts[(size, bold)] = font;
        }
        return font;
    }

    // Text centered on the point.
    public void Text(string text, float x, float y, Color color, float size = 15f, bool bold = false)
    {
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(text, FontOf(size, bold), brush, new PointF(x, y), format);
    }

    // Text starting at the point, centered on it vertically.
    public void TextLeft(string text, float x, float y, Color color, float size = 15f, bool bold = false)
    {
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { LineAlignment = StringAlignment.Center };
        g.DrawString(text, FontOf(size, bold), brush, new PointF(x, y), format);
    }

    public float Measure(string text, float size = 15f, bool bold = false) => g.MeasureString(text, FontOf(size, bold)).Width;

    public void Fill(float x, float y, float width, float height, Color color)
    {
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, x, y, width, height);
    }

    public void Box(float x, float y, float width, float height, Color fill, Color edge, float thickness = 2f, float radius = 8f)
    {
        using var path = Rounded(x, y, width, height, radius);
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        using var pen = new Pen(edge, thickness);
        g.DrawPath(pen, path);
    }

    private static GraphicsPath Rounded(float x, float y, float width, float height, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Max(0.1f, Math.Min(radius * 2, Math.Min(width, height)));
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    // Keeps what is drawn until Unclip inside this area.
    public void Clip(float x, float y, float width, float height) => g.SetClip(new RectangleF(x, y, width, height));

    public void Unclip() => g.ResetClip();

    // Text centered on the point, moved sideways as much as it takes to stay between left and right (translations are longer).
    public void TextInside(string text, float x, float y, float left, float right, Color color, float size = 15f, bool bold = false)
    {
        float half = Measure(text, size, bold) / 2;
        Text(text, Math.Max(left + half, Math.Min(x, right - half)), y, color, size, bold);
    }

    // A box with a word in it, lit when it is the one in use. A word too long for the box is written smaller.
    public void Chip(string text, float x, float y, float width, float height, bool lit, float size = 15f)
    {
        while (size > 10f && Measure(text, size, lit) > width - 4) size -= 0.5f;
        Box(x, y, width, height, lit ? Tint(Mark, 0.35f) : Tint(P.Text, 0.06f), lit ? Mark : P.BorderStrong, lit ? 3f : 1.5f);
        Text(text, x + width / 2, y + height / 2, P.Text, size, lit);
    }

    public void Line(float x1, float y1, float x2, float y2, Color color, float thickness = 2f, bool dashed = false)
    {
        using var pen = new Pen(color, thickness);
        if (dashed) pen.DashStyle = DashStyle.Dash;
        g.DrawLine(pen, x1, y1, x2, y2);
    }

    public void Arrow(PointF from, PointF to, Color color, float thickness = 2f)
    {
        using var pen = new Pen(color, thickness);
        using var cap = new AdjustableArrowCap(4f, 5f, true);
        pen.CustomEndCap = cap;
        g.DrawLine(pen, from, to);
    }

    public void Path(IReadOnlyList<PointF> points, Color color, float thickness = 2f, bool dashed = false)
    {
        if (points.Count < 2) return;
        using var pen = new Pen(color, thickness) { LineJoin = LineJoin.Round };
        if (dashed) pen.DashStyle = DashStyle.Dash;
        g.DrawLines(pen, points.ToArray());
    }

    // GDI+ throws OutOfMemoryException (or ArgumentException) for a circle smaller than this once the sheet is scaled,
    // including a dashed ring. A circle of radius 1 on the 720-wide sheet is still about a pixel.
    private const float MinRadius = 1f;

    private static bool CanDrawCircle(float radius) =>
        radius >= MinRadius && !float.IsNaN(radius) && !float.IsInfinity(radius);

    public void Dot(float x, float y, float radius, Color color)
    {
        if (!CanDrawCircle(radius)) return;
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, x - radius, y - radius, radius * 2, radius * 2);
    }

    public void Ring(float x, float y, float radius, Color color, float thickness = 2f, bool dashed = false)
    {
        if (!CanDrawCircle(radius) || thickness <= 0f || float.IsNaN(thickness) || float.IsInfinity(thickness)) return;
        using var pen = new Pen(color, thickness);
        if (dashed) pen.DashStyle = DashStyle.Dash;
        g.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2);
    }

    public void Sector(float x, float y, float radius, float from, float sweep, Color color)
    {
        if (!CanDrawCircle(radius) || sweep == 0f || float.IsNaN(sweep) || float.IsInfinity(sweep)) return;
        using var brush = new SolidBrush(color);
        g.FillPie(brush, x - radius, y - radius, radius * 2, radius * 2, from, sweep);
    }

    // A plane seen from above: an arrow head with two wings, turned to "degrees" (0 = right, clockwise).
    public void Plane(float x, float y, float degrees, Color color, float size = 16f)
    {
        GraphicsState state = g.Save();
        g.TranslateTransform(x, y);
        g.RotateTransform(degrees);
        var shape = new[]
        {
            new PointF(size, 0), new PointF(size * 0.1f, size * 0.28f), new PointF(-size * 0.05f, size * 0.95f),
            new PointF(-size * 0.45f, size * 0.95f), new PointF(-size * 0.4f, size * 0.22f), new PointF(-size * 0.85f, size * 0.45f),
            new PointF(-size * 0.85f, -size * 0.45f), new PointF(-size * 0.4f, -size * 0.22f), new PointF(-size * 0.45f, -size * 0.95f),
            new PointF(-size * 0.05f, -size * 0.95f), new PointF(size * 0.1f, -size * 0.28f)
        };
        using (var brush = new SolidBrush(color)) g.FillPolygon(brush, shape);
        g.Restore(state);
    }

    // The mouse, for the gestures: "left" and "right" light the button held.
    public void Mouse(float x, float y, bool left, bool right)
    {
        Box(x, y, 26, 38, P.Input, P.Text, 1.5f, 13);
        if (left) Fill(x + 3, y + 4, 9, 12, Mark);
        if (right) Fill(x + 14, y + 4, 9, 12, Mark);
        Line(x + 13, y + 1, x + 13, y + 18, P.Text, 1.5f);
        Line(x + 1, y + 18, x + 25, y + 18, P.Text, 1.5f);
    }

    // The arrow of the pointer with its tip on the point.
    public void Pointer(float x, float y)
    {
        var shape = new[]
        {
            new PointF(x, y), new PointF(x, y + 20), new PointF(x + 5, y + 15.5f), new PointF(x + 8.5f, y + 23),
            new PointF(x + 12.5f, y + 21), new PointF(x + 9, y + 14), new PointF(x + 15, y + 14)
        };
        using (var fill = new SolidBrush(P.Text)) g.FillPolygon(fill, shape);
        using var edge = new Pen(P.Surface, 1.2f);
        g.DrawPolygon(edge, shape);
    }

    public void Dispose()
    {
        foreach (Font font in fonts.Values) font.Dispose();
    }
}
