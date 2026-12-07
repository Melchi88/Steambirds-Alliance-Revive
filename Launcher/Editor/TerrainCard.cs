using System.Drawing.Drawing2D;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// The card at the top of the Map tab's Appearance: the terrain the map has, shown as it will look (its color palette, its floor and its
// walls, with a picture of each) and where the game uses it. It only shows; clicking it opens the terrain picker, which is the one place
// that decides these things.
internal sealed class TerrainCard : Control
{
    private TerrainRow? row;
    private int territory;
    private string[] extraWalls = Array.Empty<string>();
    private bool hover;
    private bool pressed;

    public TerrainCard()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = 132;
    }

    // The user clicked the card (or pressed Enter on it): open the picker.
    public event Action? Activated;

    // What the card shows: the territory row the map's number matches (null: the editor has no such row), the number itself, and the
    // wall sets (their wall tags) the file lists on its own (a mix from an older map: shown, not edited).
    public void Show(TerrainRow? found, int number, string[] customWalls)
    {
        row = found;
        territory = number;
        extraWalls = customWalls;
        Invalidate();
    }

    protected override Size DefaultSize => new Size(300, 132);

    public override Size GetPreferredSize(Size proposedSize) => new Size(Math.Max(240, proposedSize.Width), Dpi.Px(this, 132));

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Palette p = Theme.P;
        Graphics g = e.Graphics;
        Dpi.Smooth(g);
        Color backdrop = Dpi.BackdropOf(this);
        g.Clear(backdrop);

        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        Color border = !Enabled ? Theme.Blend(backdrop, p.Border, 0.3f) : pressed || Focused ? p.Accent : hover ? p.BorderStrong : p.Border;
        using (GraphicsPath path = Dpi.Rounded(bounds, Dpi.Px(this, 6)))
        {
            using (var fill = new SolidBrush(Enabled ? p.Input : Theme.Blend(backdrop, p.Input, 0.25f))) g.FillPath(fill, path);

            // The color palette across the top: the strip of the territory's own colors (minimap, fog, light and ground colors).
            GraphicsState state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            var strip = new Rectangle(0, 0, Width, Dpi.Px(this, 20));
            AssetPicture? palette = row == null ? null : WorldFloors.Palette(row.Name);
            if (palette != null)
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(palette.Image, strip);
            }
            else
            {
                using var none = new SolidBrush(Theme.Blend(backdrop, p.Border, 0.6f));
                g.FillRectangle(none, strip);
            }
            g.Restore(state);
            using var pen = new Pen(border);
            g.DrawPath(pen, path);
        }

        int pad = Dpi.Px(this, 12);
        int top = Dpi.Px(this, 28);
        Color fore = Enabled ? p.Text : Theme.Blend(backdrop, p.Muted, 0.5f);
        Color muted = Enabled ? p.Muted : Theme.Blend(backdrop, p.Muted, 0.5f);

        // "Change terrain" on the right, like a button.
        string change = L.T("Change terrain...");
        Size changeSize = TextRenderer.MeasureText(change, Font);
        var button = new Rectangle(Width - pad - changeSize.Width - Dpi.Px(this, 18), top, changeSize.Width + Dpi.Px(this, 18), Dpi.Px(this, 26));
        using (GraphicsPath path = Dpi.Rounded(button, Dpi.Px(this, 5)))
        using (var fill = new SolidBrush(hover && Enabled ? p.AccentHover : p.Accent))
            g.FillPath(fill, path);
        TextRenderer.DrawText(g, change, Font, button, p.AccentInk, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        // The name.
        string title = row != null ? "#" + row.Number + "   " + row.Name : territory > 0 ? L.F("Territory {0}", territory) : L.T("No terrain picked yet");
        using (var big = new Font(Font.FontFamily, Font.Size + 3f, FontStyle.Bold))
        {
            var titleBox = new Rectangle(pad, top - Dpi.Px(this, 3), Math.Max(10, button.X - pad - Dpi.Px(this, 6)), Dpi.Px(this, 30));
            TextRenderer.DrawText(g, title, big, titleBox, fore, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        string line = row == null
            ? territory > 0 ? L.T("The game data has no terrain with this number.") : L.T("Click to pick the palette, the walls and the floor of the map.")
            : (row.Zone.Length > 0 ? row.Zone + "  ·  " : "") + row.UsedBy;
        TextRenderer.DrawText(g, line, Font, new Rectangle(pad, top + Dpi.Px(this, 28), Width - pad * 2, Dpi.Px(this, 20)), muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // The floor and the walls, each with a picture.
        int chipTop = top + Dpi.Px(this, 56);
        int chipWidth = (Width - pad * 2 - Dpi.Px(this, 10)) / 2;
        int thumb = Dpi.Px(this, 36);
        PaintChip(g, p, backdrop, new Rectangle(pad, chipTop, chipWidth, thumb), L.T("Floor"), row?.FloorTag ?? "", FloorPicture(row), thumb, fore, muted);

        string wallText = extraWalls.Length > 1 ? L.F("{0} wall sets", extraWalls.Length) : extraWalls.Length == 1 ? extraWalls[0] : row?.WallTag ?? "";
        AssetPicture? wall = extraWalls.Length > 0 ? WallPictureOfTag(extraWalls[0]) : WallPicture(row);
        PaintChip(g, p, backdrop, new Rectangle(pad + chipWidth + Dpi.Px(this, 10), chipTop, chipWidth, thumb), L.T("Walls"), wallText, wall, thumb, fore, muted);
    }

    private void PaintChip(Graphics g, Theme.Palette p, Color backdrop, Rectangle area, string caption, string tag, AssetPicture? picture, int thumb, Color fore, Color muted)
    {
        var well = new Rectangle(area.X, area.Y, thumb, thumb);
        using (GraphicsPath path = Dpi.Rounded(well, Dpi.Px(this, 4)))
        using (var brush = new SolidBrush(AssetGrid.Well))
            g.FillPath(brush, path);
        if (picture != null)
        {
            int inner = thumb - Dpi.Px(this, 4);
            g.DrawImage(picture.Thumb(inner), well.X + (thumb - inner) / 2, well.Y + (thumb - inner) / 2, inner, inner);
        }
        else if (tag.Length == 0)
        {
            using var pen = new Pen(Theme.Blend(backdrop, p.Muted, 0.5f), Dpi.Px(this, 2));
            g.DrawLine(pen, well.X + thumb / 4, well.Bottom - thumb / 4, well.Right - thumb / 4, well.Y + thumb / 4);
        }

        int textX = well.Right + Dpi.Px(this, 8);
        int textWidth = Math.Max(10, area.Right - textX);
        TextRenderer.DrawText(g, caption, Font, new Rectangle(textX, area.Y, textWidth, thumb / 2), muted,
            TextFormatFlags.Bottom | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, tag.Length > 0 ? tag : L.T("none"), Font, new Rectangle(textX, area.Y + thumb / 2, textWidth, thumb / 2), fore,
            TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    // The first floor piece of the territory's ground.
    internal static AssetPicture? FloorPicture(TerrainRow? row)
    {
        if (row == null || row.FloorTag.Length == 0) return null;
        int[] pieces = EditorAssets.Current.CenterPiecesOf(row.FloorTag);
        return pieces.Length == 0 ? null : EditorAssets.Current.PictureOfGround("", pieces[0]);
    }

    // The first wall piece of the territory's walls.
    internal static AssetPicture? WallPicture(TerrainRow? row) => row == null ? null : WallPictureOfTag(row.WallTag);

    internal static AssetPicture? WallPictureOfTag(string tag) =>
        tag.Length == 0 ? null : EditorAssets.Current.FirstGroundPicture(tag + "_wall_01", tag + "_wall_02", tag + "_wall_03", tag + "_dwall_01");

    protected override void OnMouseEnter(EventArgs e)
    {
        hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = false;
        pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        pressed = e.Button == MouseButtons.Left;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool click = pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
        pressed = false;
        Invalidate();
        base.OnMouseUp(e);
        if (click && Enabled) Activated?.Invoke();
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space or Keys.F4 or Keys.Down)
        {
            e.Handled = true;
            if (Enabled) Activated?.Invoke();
        }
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
}
