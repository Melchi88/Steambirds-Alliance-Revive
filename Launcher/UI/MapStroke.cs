using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// A short sample of a line drawn on the open-world map, so a field and its circle use the same color and dash.
// The colors match WorldMapView.
internal sealed class MapStroke : Control
{
    private readonly Color line;
    private readonly DashStyle dash;
    private readonly bool filled;
    private readonly bool dot;

    private MapStroke(Color line, DashStyle dash, bool filled, bool dot)
    {
        this.line = line;
        this.dash = dash;
        this.filled = filled;
        this.dot = dot;
        Size = new Size(34, 16);
        Margin = new Padding(0, 6, 0, 0);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    public static MapStroke SafeZone() => new MapStroke(Color.FromArgb(255, 90, 90), DashStyle.Dash, filled: true, dot: false);
    public static MapStroke Spawn() => new MapStroke(Color.FromArgb(90, 170, 255), DashStyle.Solid, filled: true, dot: false);
    public static MapStroke Wake() => new MapStroke(Color.FromArgb(255, 150, 40), DashStyle.Dash, filled: false, dot: false);
    public static MapStroke MinSpawn() => new MapStroke(Color.FromArgb(190, 140, 255), DashStyle.Dash, filled: false, dot: false);
    public static MapStroke QuestMin() => new MapStroke(Color.FromArgb(255, 120, 150), DashStyle.Dash, filled: false, dot: false);
    public static MapStroke Freeze() => new MapStroke(Color.FromArgb(120, 225, 235), DashStyle.DashDot, filled: false, dot: false);
    public static MapStroke View() => new MapStroke(Color.FromArgb(70, 220, 120), DashStyle.Dot, filled: false, dot: false);
    public static MapStroke Despawn() => new MapStroke(Color.FromArgb(210, 210, 210), DashStyle.Dot, filled: false, dot: false);
    public static MapStroke Sites() => new MapStroke(Color.FromArgb(255, 255, 255), DashStyle.Solid, filled: false, dot: true);
    public static MapStroke Edge() => new MapStroke(Color.FromArgb(255, 120, 40), DashStyle.Dash, filled: false, dot: false);
    public static MapStroke NexusEdge() => new MapStroke(Color.FromArgb(255, 80, 60), DashStyle.Solid, filled: false, dot: false);
    public static MapStroke ArenaSafe() => new MapStroke(Color.FromArgb(255, 90, 200), DashStyle.Dash, filled: true, dot: false);
    public static MapStroke Carriers() => new MapStroke(Color.FromArgb(255, 170, 30), DashStyle.Dash, filled: false, dot: false);

    // The world-settings key that draws this stroke, or null when the key is not a circle on the map.
    public static MapStroke? ForSetting(string key)
    {
        if (key.Equals("edgeMode", StringComparison.OrdinalIgnoreCase) || key.Equals("edgeMargin", StringComparison.OrdinalIgnoreCase))
            return Edge();
        if (key.Equals("edgeNexusDistance", StringComparison.OrdinalIgnoreCase))
            return NexusEdge();
        if (key.Equals("bossArenaSafeZone", StringComparison.OrdinalIgnoreCase))
            return ArenaSafe();
        return null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var chip = new Rectangle(0, 2, Width - 2, Height - 4);
        using (var back = new SolidBrush(Color.FromArgb(70, 76, 90)))
            g.FillRectangle(back, chip);
        if (dot)
        {
            using var fill = new SolidBrush(line);
            using var outline = new Pen(Color.FromArgb(200, 0, 0, 0));
            float d = 7f;
            g.FillEllipse(fill, chip.X + chip.Width / 2f - d / 2f, chip.Y + chip.Height / 2f - d / 2f, d, d);
            g.DrawEllipse(outline, chip.X + chip.Width / 2f - d / 2f, chip.Y + chip.Height / 2f - d / 2f, d, d);
            return;
        }
        if (filled)
        {
            using var wash = new SolidBrush(Color.FromArgb(70, line));
            g.FillRectangle(wash, chip.X + 1, chip.Y + 1, chip.Width - 2, chip.Height - 2);
        }
        using var pen = new Pen(line, 2f) { DashStyle = dash };
        float y = chip.Y + chip.Height / 2f;
        g.DrawLine(pen, chip.X + 4, y, chip.Right - 4, y);
    }
}
