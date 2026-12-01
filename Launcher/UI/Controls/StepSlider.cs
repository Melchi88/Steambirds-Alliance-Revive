using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// A slider with a few named stops (a choice that has an order, such as none / bosses / random / all): a track with a dot per stop, the
// name of each stop under it, a click or a drag picks the nearest one, and Left / Right move it. The value is the id of the stop.
internal sealed class StepSlider : Control
{
    private readonly List<(string Id, string Text)> steps = new List<(string, string)>();
    private int index = -1;
    private bool dragging;

    public StepSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 56;
        MinimumSize = new Size(200, 48);
    }

    // The value changed by the user (not by setting Value).
    public event Action? ValueChanged;

    public void SetSteps(IEnumerable<(string Id, string Text)> items)
    {
        steps.Clear();
        steps.AddRange(items);
        if (index >= steps.Count) index = steps.Count - 1;
        Invalidate();
    }

    public string Value
    {
        get => index >= 0 && index < steps.Count ? steps[index].Id : "";
        set
        {
            int found = steps.FindIndex(s => s.Id.Equals(value, StringComparison.OrdinalIgnoreCase));
            if (found == index) return;
            index = found;
            Invalidate();
        }
    }

    private int PickAt(int x)
    {
        if (steps.Count == 0) return -1;
        int left = Margin.Left + Dpi.Px(this, 28), right = Width - Dpi.Px(this, 28);
        if (steps.Count == 1) return 0;
        double share = Math.Clamp((x - left) / (double)Math.Max(1, right - left), 0, 1);
        return (int)Math.Round(share * (steps.Count - 1));
    }

    private void Pick(int next)
    {
        if (next < 0 || next >= steps.Count || next == index) return;
        index = next;
        Invalidate();
        ValueChanged?.Invoke();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        dragging = e.Button == MouseButtons.Left;
        if (dragging) Pick(PickAt(e.X));
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging) Pick(PickAt(e.X));
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        dragging = false;
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left: Pick(Math.Max(0, index - 1)); break;
            case Keys.Right: Pick(Math.Min(steps.Count - 1, index + 1)); break;
            case Keys.Home: Pick(0); break;
            case Keys.End: Pick(steps.Count - 1); break;
        }
        base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        g.Clear(Dpi.BackdropOf(this));
        Dpi.Smooth(g);
        if (steps.Count == 0) return;

        bool live = Enabled;
        int left = Margin.Left + Dpi.Px(this, 28), right = Width - Dpi.Px(this, 28);
        int trackY = Dpi.Px(this, 14);
        Color line = live ? p.BorderStrong : p.Border;
        using (var track = new Pen(line, Dpi.Px(this, 3)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(track, left, trackY, right, trackY);

        int radius = Dpi.Px(this, 7);
        using var bold = new Font(Font, FontStyle.Bold);
        for (int i = 0; i < steps.Count; i++)
        {
            int x = steps.Count == 1 ? (left + right) / 2 : left + (int)Math.Round((right - left) * i / (double)(steps.Count - 1));
            bool chosen = i == index;
            bool passed = index >= 0 && i <= index;
            Color fill = !live ? p.Border : chosen ? p.Accent : passed ? p.AccentText : p.SurfaceAlt;
            Rectangle dot = new Rectangle(x - radius, trackY - radius, radius * 2, radius * 2);
            using (var fillBrush = new SolidBrush(fill)) g.FillEllipse(fillBrush, dot);
            using (var edge = new Pen(chosen && live ? p.AccentText : line, chosen ? 2f : 1.2f)) g.DrawEllipse(edge, dot);

            string text = steps[i].Text;
            Color ink = !live ? p.Muted : chosen ? p.Text : p.Muted;
            Size size = TextRenderer.MeasureText(g, text, Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            var at = new Point(Math.Clamp(x - size.Width / 2, 0, Math.Max(0, Width - size.Width)), trackY + radius + Dpi.Px(this, 6));
            TextRenderer.DrawText(g, text, chosen ? bold : Font, at, ink, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        if (Focused && live)
        {
            using var ring = new Pen(p.AccentText, 1.2f) { DashStyle = DashStyle.Dot };
            g.DrawRectangle(ring, 1, 1, Width - 3, Height - 3);
        }
    }
}
