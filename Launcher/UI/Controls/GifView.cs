using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// Plays an animated GIF (the GIF pages of the Client and Server tabs), scaled to fit and centered. Without a picture it shows a short message.
// The GIF is read from memory: the file of a clip is never held open.
internal sealed class GifView : Control
{
    private Image? image;
    private MemoryStream? stream;
    private bool animating;
    private string message = "";

    public GifView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        MinimumSize = new Size(160, 90);
    }

    // Shows a GIF. False when the bytes are not a picture (the message says so).
    public bool Play(byte[] bytes)
    {
        Release();
        try
        {
            stream = new MemoryStream(bytes);
            image = Image.FromStream(stream);
            message = "";
            if (ImageAnimator.CanAnimate(image))
            {
                animating = true;
                ImageAnimator.Animate(image, OnFrameChanged);
            }
            Invalidate();
            return true;
        }
        catch (Exception)
        {
            Release();
            message = L.T("This file is not a picture.");
            Invalidate();
            return false;
        }
    }

    // Takes the picture away and shows the message (empty = nothing).
    public void Clear(string text)
    {
        Release();
        message = text;
        Invalidate();
    }

    // Size of the picture that is showing (0 x 0 without one).
    public Size PictureSize => image?.Size ?? Size.Empty;

    private void Release()
    {
        if (image != null)
        {
            if (animating) ImageAnimator.StopAnimate(image, OnFrameChanged);
            image.Dispose();
        }
        animating = false;
        image = null;
        stream?.Dispose();
        stream = null;
    }

    // From the thread of the animator: Invalidate is one of the calls a control accepts from any thread.
    private void OnFrameChanged(object? sender, EventArgs e)
    {
        if (!IsDisposed && IsHandleCreated) Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Theme.SurfaceFor(this));
        if (image == null)
        {
            if (message.Length == 0) return;
            TextRenderer.DrawText(g, message, Font, ClientRectangle, Theme.P.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }

        if (animating) ImageAnimator.UpdateFrames(image);
        float scale = Math.Min((float)Width / image.Width, (float)Height / image.Height);
        scale = Math.Min(scale, 3f);
        float w = image.Width * scale;
        float h = image.Height * scale;
        g.InterpolationMode = scale < 1f ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(image, new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Release();
        base.Dispose(disposing);
    }
}
