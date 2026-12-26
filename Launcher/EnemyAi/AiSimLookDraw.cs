using System.Drawing.Imaging;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.EnemyAi;

// How the simulator draws the look of a state (AiLookState): the unit's picture multiplied by its tint and opacity, at its size, and the radar
// name under it. The size is applied by the caller (a scale of the drawing). The game paints them with the Steambirds Quieter plugin 1.44.0
// (QuieterPlugin\EntityLook.cs): the same multiply, but with the game's own lit see-through materials, so the shading differs a little.
internal static class AiSimLookDraw
{
    // The unit's picture with the tint and the opacity the state asks for.
    public static void DrawPicture(Graphics g, Image image, float half, AiLookState look)
    {
        if (look.Alpha >= 0.999f && look.Red >= 0.999f && look.Green >= 0.999f && look.Blue >= 0.999f)
        {
            g.DrawImage(image, -half, -half, half * 2, half * 2);
            return;
        }
        var matrix = new ColorMatrix(new[]
        {
            new[] { look.Red, 0f, 0f, 0f, 0f },
            new[] { 0f, look.Green, 0f, 0f, 0f },
            new[] { 0f, 0f, look.Blue, 0f, 0f },
            new[] { 0f, 0f, 0f, look.Alpha, 0f },
            new[] { 0f, 0f, 0f, 0f, 1f }
        });
        using var attributes = new ImageAttributes();
        attributes.SetColorMatrix(matrix);
        var target = new Rectangle((int)-half, (int)-half, (int)(half * 2), (int)(half * 2));
        g.DrawImage(image, target, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
    }

    // The colour of the stand-in drawing (a unit with no picture) with the tint and the opacity.
    public static Color Tinted(Color color, AiLookState look)
    {
        int Channel(int value, float factor) => Math.Clamp((int)Math.Round(value * factor), 0, 255);
        return Color.FromArgb(Channel(color.A, look.Alpha), Channel(color.R, look.Red), Channel(color.G, look.Green), Channel(color.B, look.Blue));
    }

    // The radar name under the unit, as the game's radar would label its marker.
    public static void DrawName(Graphics g, Theme.Palette p, Font font, AiSimUnit unit, PointF at, float radius)
    {
        string name = unit.Look.Name;
        if (name.Length == 0) return;
        using var small = new Font(font.FontFamily, 7.5f, FontStyle.Italic);
        Size size = TextMeasure.Measure(name, small);
        TextRenderer.DrawText(g, name, small, new Point((int)(at.X - size.Width / 2f), (int)(at.Y + radius + 4f)), p.AccentText);
    }
}
