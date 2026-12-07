using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// A slider for a whole number between two limits, with the value written at its right end. Drag, click, use the wheel or Left, Right,
// Home and End. ValueChanged runs while the user moves it; Released runs when the mouse button goes up (a good moment to save).
internal sealed class ValueSlider : Control
{
    private int minimum;
    private int maximum = 100;
    private int value;
    private bool dragging;
    private bool hover;

    public ValueSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 26;
    }

    public event Action? ValueChanged;
    public event Action? Released;

    // How the value is written at the right end ("30%", "4.5 u"). Null = the number.
    public Func<int, string>? Format { get; set; }

    // The widest text Format gives, so the track does not move while the value changes.
    public string WidestText { get; set; } = "100%";

    public int Minimum
    {
        get => minimum;
        set { minimum = value; Invalidate(); }
    }

    public int Maximum
    {
        get => maximum;
        set { maximum = Math.Max(value, minimum + 1); Invalidate(); }
    }

    public int Value
    {
        get => value;
        set
        {
            int next = Math.Clamp(value, minimum, maximum);
            if (next == this.value) return;
            this.value = next;
            Invalidate();
        }
    }

    private int TextWidth => TextRenderer.MeasureText(WidestText, Font).Width + Dpi.Px(this, 6);
    private int TrackLeft => Dpi.Px(this, 8);
    private int TrackRight => Math.Max(TrackLeft + 10, Width - TextWidth - Dpi.Px(this, 12));

    private int ValueAt(int x)
    {
        double share = Math.Clamp((x - TrackLeft) / (double)Math.Max(1, TrackRight - TrackLeft), 0, 1);
        return minimum + (int)Math.Round(share * (maximum - minimum));
    }

    private void SetValue(int next)
    {
        next = Math.Clamp(next, minimum, maximum);
        if (next == value) return;
        value = next;
        Invalidate();
        ValueChanged?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Dpi.Smooth(g);
        Color backdrop = Dpi.BackdropOf(this);
        g.Clear(backdrop);

        int left = TrackLeft, right = TrackRight;
        int mid = Height / 2;
        int groove = Dpi.Px(this, 6);
        var track = new Rectangle(left, mid - groove / 2, right - left, groove);
        using (GraphicsPath path = Dpi.Rounded(track, groove / 2))
        using (var brush = new SolidBrush(Theme.Blend(backdrop, p.Border, 0.9f)))
            g.FillPath(brush, path);

        float share = (value - minimum) / (float)(maximum - minimum);
        int knobX = left + (int)Math.Round((right - left) * share);
        if (knobX > left)
        {
            var fill = new Rectangle(left, track.Y, Math.Max(groove, knobX - left), groove);
            using GraphicsPath path = Dpi.Rounded(fill, groove / 2);
            using var brush = new SolidBrush(Enabled ? p.Accent : Theme.Blend(backdrop, p.Accent, 0.4f));
            g.FillPath(brush, path);
        }

        int knob = Dpi.Px(this, hover || dragging || Focused ? 16 : 14);
        var knobBox = new Rectangle(knobX - knob / 2, mid - knob / 2, knob, knob);
        using (var brush = new SolidBrush(p.AccentText))
            g.FillEllipse(brush, knobBox);
        using (var pen = new Pen(backdrop, Dpi.Px(this, 2)))
            g.DrawEllipse(pen, knobBox);

        string text = Format != null ? Format(value) : value.ToString();
        TextRenderer.DrawText(g, text, Font, new Rectangle(Width - TextWidth - Dpi.Px(this, 4), 0, TextWidth, Height), Enabled ? p.Text : p.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        dragging = e.Button == MouseButtons.Left;
        if (dragging) SetValue(ValueAt(e.X));
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging) SetValue(ValueAt(e.X));
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging)
        {
            dragging = false;
            Invalidate();
            Released?.Invoke();
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        SetValue(value + (e.Delta > 0 ? 1 : -1) * Math.Max(1, (maximum - minimum) / 20));
        Released?.Invoke();
        base.OnMouseWheel(e);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int step = Math.Max(1, (maximum - minimum) / 20);
        switch (e.KeyCode)
        {
            case Keys.Left: SetValue(value - step); Released?.Invoke(); break;
            case Keys.Right: SetValue(value + step); Released?.Invoke(); break;
            case Keys.Home: SetValue(minimum); Released?.Invoke(); break;
            case Keys.End: SetValue(maximum); Released?.Invoke(); break;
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
}
