using System.Drawing.Drawing2D;

namespace SteambirdsLauncher.UI;

// A picture that can be zoomed (mouse wheel, around the pointer) and moved (drag with the left or the middle button); a double-click
// fits it to the control again. Setting Image fits the new picture. Used by the previews of the dungeons: the pictures are drawn bigger
// than the control, so zooming in keeps them sharp.
internal sealed class ZoomPictureBox : Control
{
    private Image? image;
    private float scale = 1f;
    private PointF offset;
    private bool manual;
    private bool dragging;
    private bool moved;
    private System.Drawing.Point last;

    public ZoomPictureBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
    }

    public Image? Image
    {
        get => image;
        set
        {
            image = value;
            manual = false;
            Invalidate();
        }
    }

    // Fits the picture to the control.
    public void ResetView()
    {
        manual = false;
        Invalidate();
    }

    private void Fit()
    {
        if (image == null || Width < 4 || Height < 4) return;
        scale = Math.Min((float)Width / image.Width, (float)Height / image.Height);
        offset = new PointF((Width - image.Width * scale) / 2f, (Height - image.Height * scale) / 2f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (image == null) return;
        if (!manual) Fit();
        Graphics g = e.Graphics;
        g.InterpolationMode = scale < 1f ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(image, new RectangleF(offset.X, offset.Y, image.Width * scale, image.Height * scale));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (image == null) return;
        if (!manual) Fit();
        float fit = Math.Min((float)Width / image.Width, (float)Height / image.Height);
        float factor = MathF.Pow(1.18f, e.Delta / 120f);
        float next = Math.Clamp(scale * factor, fit * 0.4f, fit * 40f);
        factor = next / scale;
        offset = new PointF(e.X - (e.X - offset.X) * factor, e.Y - (e.Y - offset.Y) * factor);
        scale = next;
        manual = true;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Middle) return;
        dragging = true;
        moved = false;
        last = e.Location;
        Focus();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging || image == null) return;
        int dx = e.X - last.X, dy = e.Y - last.Y;
        if (!moved && Math.Abs(dx) + Math.Abs(dy) < 3) return;
        moved = true;
        if (!manual) Fit();
        offset = new PointF(offset.X + dx, offset.Y + dy);
        last = e.Location;
        manual = true;
        Cursor = Cursors.SizeAll;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        dragging = false;
        Cursor = Cursors.Default;
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        ResetView();
    }
}
