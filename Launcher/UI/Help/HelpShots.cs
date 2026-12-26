using System.Drawing.Imaging;

namespace SteambirdsLauncher.UI;

// A picture of an editor as it is now, with the parts a help page points at.
internal sealed class HelpShotImage : IDisposable
{
    public HelpShotImage(Bitmap image) => Image = image;

    public Bitmap Image { get; }

    // Where each part is in the picture, and its number.
    public List<(Rectangle Part, int Number)> Marks { get; } = new List<(Rectangle Part, int Number)>();

    public void Dispose() => Image.Dispose();
}

// The pictures of the help are taken when the page is opened, from the editor itself: they are in the language and the
// theme of the launcher and never go out of date, and no picture file ships.
internal static class HelpShots
{
    // "parts" is the list of ids of a {shot:a,b,c}: they are numbered in that order.
    public static HelpShotImage? Take(IHelpHost? host, string parts)
    {
        if (host == null) return null;
        Control root = host.HelpRoot;
        if (root.IsDisposed || !root.IsHandleCreated || !root.Visible || root.Width < 100 || root.Height < 100) return null;

        // The "New here?" line is not a part of the editor. Nothing is repainted on the screen between hiding and showing it.
        Action? restore = (host as IHelpShotSetup)?.PrepareShot(parts);
        List<HelpBanner> banners = root.Controls.OfType<HelpBanner>().Where(b => b.Visible).ToList();
        banners.ForEach(b => b.Visible = false);
        try
        {
            return Compose(host, root, parts);
        }
        finally
        {
            banners.ForEach(b => b.Visible = true);
            restore?.Invoke();
        }
    }

    private static HelpShotImage? Compose(IHelpHost host, Control root, string parts)
    {
        Bitmap? image = Photograph(root);
        if (image == null) return null;

        var shot = new HelpShotImage(image);
        Rectangle whole = root.RectangleToScreen(root.ClientRectangle);
        int number = 0;
        foreach (string id in parts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            number++;
            Rectangle? bounds = host.FindHelpAnchor(id)?.ScreenBounds;
            if (bounds == null) continue;
            Rectangle part = bounds.Value;
            part.Offset(-whole.X, -whole.Y);
            shot.Marks.Add((part, number));
        }
        return shot;
    }

    // The editor as it is on the screen. DrawToBitmap paints controls that overlap in the reverse order (a box docked over
    // another one would be hidden), so those are painted again, from the back to the front.
    private static Bitmap? Photograph(Control root)
    {
        var image = new Bitmap(root.Width, root.Height, PixelFormat.Format32bppPArgb);
        try
        {
            root.DrawToBitmap(image, new Rectangle(0, 0, root.Width, root.Height));
            using Graphics g = Graphics.FromImage(image);
            // Where the picture starts on the screen (a window's picture has its title bar too).
            Point corner = root.Parent?.RectangleToScreen(root.Bounds).Location ?? root.Location;
            PaintOverlaps(g, root, corner, new Rectangle(Point.Empty, image.Size));
            return image;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
        {
            image.Dispose();
            return null;
        }
    }

    // "seen": the part of the picture the parent shows.
    private static void PaintOverlaps(Graphics g, Control parent, Point corner, Rectangle seen)
    {
        // The first child is the front one.
        for (int i = parent.Controls.Count - 1; i >= 0; i--)
        {
            Control child = parent.Controls[i];
            if (!child.Visible || child.Width <= 0 || child.Height <= 0) continue;
            Rectangle place = parent.RectangleToScreen(child.Bounds);
            place.Offset(-corner.X, -corner.Y);
            Rectangle shown = Rectangle.Intersect(place, seen);
            if (shown.IsEmpty) continue;
            bool covers = false;
            for (int behind = i + 1; behind < parent.Controls.Count && !covers; behind++)
                covers = parent.Controls[behind].Visible && parent.Controls[behind].Bounds.IntersectsWith(child.Bounds);
            if (covers)
            {
                using var one = new Bitmap(child.Width, child.Height, PixelFormat.Format32bppPArgb);
                child.DrawToBitmap(one, new Rectangle(0, 0, child.Width, child.Height));
                g.SetClip(shown);
                g.DrawImageUnscaled(one, place.Location);
                g.ResetClip();
            }
            PaintOverlaps(g, child, corner, shown);
        }
    }
}
