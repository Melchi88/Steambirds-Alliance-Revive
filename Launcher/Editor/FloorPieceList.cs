using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The Floor pieces list of the Map tab: one line per piece with its picture, a bar that says how often it comes up and the share of the
// floor that makes. Drag the bar (or use the wheel or the arrow keys) to change it; the share of every other piece follows, because
// the weights are relative. A bar at the left end switches the piece off.
internal sealed class FloorPieceList : Control
{
    private const int RowHeight = 40;
    private const int HeaderHeight = 22;

    private List<FloorPieceRow> rows = new List<FloorPieceRow>();
    private int hot = -1;
    private int selected = -1;
    private int dragging = -1;
    private readonly ToolTip tip = new ToolTip { AutoPopDelay = 12000 };
    private int tipRow = -1;

    public FloorPieceList()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Height = HeaderHeight + RowHeight;
    }

    // The user is about to change a weight: make the undo point. Raised once for a drag, and once for each step of the wheel or the keys.
    public event Action? EditStarted;

    // A weight changed (many times during a drag).
    public event Action? Edited;

    public IReadOnlyList<FloorPieceRow> Rows => rows;

    // The file has no weights: the pieces repeat on a fixed pattern, which gives each one the same share.
    public bool PatternOnly { get; set; }

    public void SetRows(List<FloorPieceRow> value)
    {
        rows = value;
        if (selected >= rows.Count) selected = -1;
        Height = PreferredHeight;
        Invalidate();
    }

    public int PreferredHeight => Dpi.Px(this, HeaderHeight) + Dpi.Px(this, RowHeight) * Math.Max(1, rows.Count) + Dpi.Px(this, 4);

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }

    // ------------------------------------------------------------------ layout

    private int Row => Dpi.Px(this, RowHeight);
    private int Header => Dpi.Px(this, HeaderHeight);
    private int Thumb => Dpi.Px(this, 30);
    private int Pad => Dpi.Px(this, 8);
    private int PercentWidth => Dpi.Px(this, 46);

    private int NameRight => Math.Max(Pad + Thumb + Dpi.Px(this, 70), (int)(Width * 0.36f));
    private int TrackLeft => NameRight + Dpi.Px(this, 10);
    private int TrackRight => Width - PercentWidth - Pad - Dpi.Px(this, 4);

    private Rectangle RowRect(int index) => new Rectangle(0, Header + index * Row, Width, Row);

    // "ruins_center_01" -> ("ruins", "center 01"). A name without the ground in front of it is returned whole, with no tag.
    private static (string Tag, string Piece) SplitName(string name)
    {
        int cut = name.IndexOf("_center", StringComparison.OrdinalIgnoreCase);
        if (cut <= 0) cut = name.IndexOf(" center", StringComparison.OrdinalIgnoreCase);
        if (cut <= 0) return ("", name);
        return (name.Substring(0, cut), name.Substring(cut + 1).Replace('_', ' '));
    }

    private float Total => rows.Sum(r => Math.Max(0f, r.Weight));

    private float WeightAt(int x)
    {
        int left = TrackLeft;
        int right = TrackRight;
        if (right <= left) return 0f;
        float raw = (x - left) / (float)(right - left) * FloorPieceSettings.MaxWeight;
        float snapped = (float)Math.Round(raw / FloorPieceSettings.Step) * FloorPieceSettings.Step;
        return Math.Clamp(snapped, 0f, FloorPieceSettings.MaxWeight);
    }

    private int IndexAt(int y)
    {
        if (y < Header) return -1;
        int index = (y - Header) / Row;
        return index >= 0 && index < rows.Count ? index : -1;
    }

    // ------------------------------------------------------------------ painting

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Dpi.Smooth(g);
        Color backdrop = Dpi.BackdropOf(this);
        g.Clear(backdrop);

        using (var small = new Font(Font.FontFamily, Font.Size - 1f))
        {
            Color muted = Enabled ? p.Muted : Theme.Blend(backdrop, p.Muted, 0.5f);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, L.T("Piece"), small, new Rectangle(Pad, 0, NameRight - Pad, Header), muted, flags);
            TextRenderer.DrawText(g, L.T("How often it comes up"), small, new Rectangle(TrackLeft, 0, Math.Max(10, TrackRight - TrackLeft), Header), muted, flags);
            TextRenderer.DrawText(g, L.T("Share"), small, new Rectangle(Width - PercentWidth - Pad, 0, PercentWidth, Header), muted, flags | TextFormatFlags.Right);
        }

        if (rows.Count == 0)
        {
            TextRenderer.DrawText(g, L.T("This terrain has no floor pieces. Pick another terrain, or use \"Add or remove pieces\"."), Font,
                new Rectangle(Pad, Header, Width - Pad * 2, Row), p.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }

        float total = Total;
        for (int i = 0; i < rows.Count; i++) PaintRow(g, p, backdrop, i, total);
    }

    private void PaintRow(Graphics g, Theme.Palette p, Color backdrop, int index, float total)
    {
        FloorPieceRow row = rows[index];
        bool on = row.Weight > 0f;
        Rectangle area = RowRect(index);
        bool active = index == hot || index == dragging;

        if (active || (index == selected && Focused))
        {
            using var back = new SolidBrush(Theme.Blend(backdrop, p.SurfaceAlt, active ? 0.9f : 0.5f));
            using GraphicsPath path = Dpi.Rounded(Rectangle.Inflate(area, -2, -1), Dpi.Px(this, 5));
            g.FillPath(back, path);
        }

        // The picture.
        int thumb = Thumb;
        var box = new Rectangle(Pad, area.Y + (area.Height - thumb) / 2, thumb, thumb);
        using (GraphicsPath path = Dpi.Rounded(box, Dpi.Px(this, 4)))
        using (var well = new SolidBrush(AssetGrid.Well))
            g.FillPath(well, path);
        AssetPicture? picture = EditorAssets.Current.PictureOfGround(row.Name);
        int inner = thumb - Dpi.Px(this, 4);
        g.DrawImage(picture != null ? picture.Thumb(inner) : AssetPicture.Placeholder(inner), box.X + (thumb - inner) / 2, box.Y + (thumb - inner) / 2, inner, inner);
        if (!on)
        {
            using var veil = new SolidBrush(Color.FromArgb(170, backdrop));
            g.FillRectangle(veil, box);
        }

        // The name.
        var nameBox = new Rectangle(box.Right + Dpi.Px(this, 8), area.Y, NameRight - box.Right - Dpi.Px(this, 8), area.Height);
        Color nameColor = on ? p.Text : Theme.Blend(backdrop, p.Muted, 0.7f);
        var nameFlags = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        (string tag, string piece) = SplitName(row.Name);
        if (tag.Length == 0)
        {
            TextRenderer.DrawText(g, piece, Font, nameBox, nameColor, nameFlags | TextFormatFlags.VerticalCenter);
        }
        else
        {
            // The ground on a small line under the piece's own name: the part that tells the pieces apart stays in view.
            int line = Font.Height;
            var top = new Rectangle(nameBox.X, nameBox.Y + (nameBox.Height - line * 2) / 2, nameBox.Width, line);
            TextRenderer.DrawText(g, piece, Font, top, nameColor, nameFlags | TextFormatFlags.VerticalCenter);
            using var small = new Font(Font.FontFamily, Font.Size - 1f);
            TextRenderer.DrawText(g, tag, small, new Rectangle(top.X, top.Bottom, top.Width, line), Theme.Blend(backdrop, p.Muted, on ? 1f : 0.7f),
                nameFlags | TextFormatFlags.VerticalCenter);
        }

        // The bar.
        int left = TrackLeft;
        int right = Math.Max(left + 10, TrackRight);
        int mid = area.Y + area.Height / 2;
        int groove = Dpi.Px(this, 6);
        var track = new Rectangle(left, mid - groove / 2, right - left, groove);
        using (GraphicsPath path = Dpi.Rounded(track, groove / 2))
        using (var brush = new SolidBrush(Theme.Blend(backdrop, p.Border, 0.9f)))
            g.FillPath(brush, path);

        float fraction = Math.Clamp(row.Weight / FloorPieceSettings.MaxWeight, 0f, 1f);
        int knobX = left + (int)Math.Round((right - left) * fraction);
        if (on)
        {
            var fill = new Rectangle(left, track.Y, Math.Max(groove, knobX - left), groove);
            using GraphicsPath path = Dpi.Rounded(fill, groove / 2);
            using var brush = new SolidBrush(Enabled ? p.Accent : Theme.Blend(backdrop, p.Accent, 0.4f));
            g.FillPath(brush, path);
        }

        // A tick where the game's usual frequency is (weight 1).
        int tickX = left + (int)Math.Round((right - left) * (FloorPieceSettings.NormalWeight / FloorPieceSettings.MaxWeight));
        using (var pen = new Pen(Theme.Blend(backdrop, p.Muted, 0.55f)))
            g.DrawLine(pen, tickX, mid - groove, tickX, mid + groove);

        int knob = Dpi.Px(this, 14);
        var knobBox = new Rectangle(knobX - knob / 2, mid - knob / 2, knob, knob);
        using (var brush = new SolidBrush(on ? p.AccentText : Theme.Blend(backdrop, p.Muted, 0.6f)))
            g.FillEllipse(brush, knobBox);
        using (var pen = new Pen(backdrop, Dpi.Px(this, 2)))
            g.DrawEllipse(pen, knobBox);

        // The share.
        string share = !on ? L.T("off") : total <= 0f ? "" : Math.Round(row.Weight / total * 100f).ToString("0") + "%";
        TextRenderer.DrawText(g, share, Font, new Rectangle(Width - PercentWidth - Pad, area.Y, PercentWidth, area.Height),
            on ? p.Text : Theme.Blend(backdrop, p.Muted, 0.7f),
            TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    // ------------------------------------------------------------------ mouse and keys

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
        int index = IndexAt(e.Y);
        if (e.Button != MouseButtons.Left || index < 0 || !Enabled) return;
        selected = index;
        // A click on the picture or the name (left of the bar) toggles the piece: off, or back to the usual frequency.
        if (e.X < TrackLeft - Dpi.Px(this, 6))
        {
            EditStarted?.Invoke();
            Set(index, rows[index].Weight > 0f ? 0f : FloorPieceSettings.NormalWeight);
            return;
        }
        if (e.X > TrackRight + Dpi.Px(this, 8)) return;
        dragging = index;
        Capture = true;
        EditStarted?.Invoke();
        Set(index, WeightAt(e.X));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = IndexAt(e.Y);
        if (dragging >= 0)
        {
            Set(dragging, WeightAt(e.X));
            return;
        }
        if (index != hot)
        {
            hot = index;
            Invalidate();
        }
        if (index != tipRow)
        {
            tipRow = index;
            tip.SetToolTip(this, index < 0 ? "" : L.F("{0}  (piece {1})", rows[index].Name, rows[index].Id) + "\n" +
                L.T("Drag the bar to set how often it comes up. Click the picture to switch it off or on."));
        }
        Cursor = index >= 0 && e.X >= TrackLeft - Dpi.Px(this, 6) && e.X <= TrackRight + Dpi.Px(this, 8) ? Cursors.SizeWE : index >= 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (dragging < 0) return;
        dragging = -1;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (dragging >= 0) return;
        hot = -1;
        tipRow = -1;
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        int index = IndexAt(e.Y);
        if (index < 0 || !Enabled)
        {
            base.OnMouseWheel(e);
            return;
        }
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        Nudge(index, e.Delta > 0 ? FloorPieceSettings.Step : -FloorPieceSettings.Step);
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (rows.Count == 0) return;
        switch (e.KeyCode)
        {
            case Keys.Down:
                selected = Math.Min(rows.Count - 1, selected + 1);
                e.Handled = true;
                Invalidate();
                break;
            case Keys.Up:
                selected = Math.Max(0, selected - 1);
                e.Handled = true;
                Invalidate();
                break;
            case Keys.Left when selected >= 0:
                Nudge(selected, -FloorPieceSettings.Step);
                e.Handled = true;
                break;
            case Keys.Right when selected >= 0:
                Nudge(selected, FloorPieceSettings.Step);
                e.Handled = true;
                break;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        if (selected < 0 && rows.Count > 0) selected = 0;
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    private void Nudge(int index, float delta)
    {
        float next = Math.Clamp((float)Math.Round((rows[index].Weight + delta) / FloorPieceSettings.Step) * FloorPieceSettings.Step, 0f, FloorPieceSettings.MaxWeight);
        if (Math.Abs(next - rows[index].Weight) < 0.0001f) return;
        EditStarted?.Invoke();
        Set(index, next);
    }

    // Sets the weight of a piece. The last piece that is on cannot be switched off: a floor needs at least one.
    private void Set(int index, float weight)
    {
        float others = 0f;
        for (int i = 0; i < rows.Count; i++)
            if (i != index) others += Math.Max(0f, rows[i].Weight);
        if (weight <= 0f && others <= 0f) weight = FloorPieceSettings.Step;
        if (Math.Abs(rows[index].Weight - weight) < 0.0001f) return;
        rows[index].Weight = weight;
        PatternOnly = false;
        Invalidate();
        Edited?.Invoke();
    }
}
