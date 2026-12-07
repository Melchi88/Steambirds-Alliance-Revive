using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.Editor;

// What the canvas adds to the floor and the walls so they are easy to tell apart (View > Floor and wall look): a tint from the fog color
// of the terrain on the floor, more contrast on the walls, the shadow the walls throw, a dark outline and a light edge. All of it is only
// how the editor draws; the game's pictures are not changed and nothing is written to the map.
internal sealed partial class MapCanvas
{
    // One wall cell in view: where it is on the screen and which sub-cell it is.
    private readonly record struct WallCell(Rectangle Rect, int Si, int Sj, int Set);

    public MapLook Look { get; set; } = new MapLook();

    // ------------------------------------------------------------------ pictures

    // The fog color of the map's terrain as a tint for the floor: its hue and strength, at the brightness of the floor itself, so the tint
    // changes the color and does not darken the picture. Null when the terrain has no fog color or the fog is black.
    private Color? FloorTintColor(GameConfig.WorldTile? tile, Color floorAverage)
    {
        if (Look.FloorTint <= 0 || tile == null || tile.Colors.Length < 2) return null;
        Color fog = tile.Colors[1];
        double fogLuma = 0.299 * fog.R + 0.587 * fog.G + 0.114 * fog.B;
        if (fogLuma < 2) return null;
        double floorLuma = Math.Max(40.0, 0.299 * floorAverage.R + 0.587 * floorAverage.G + 0.114 * floorAverage.B);
        double scale = floorLuma / fogLuma;
        return Color.FromArgb(Clamp255(fog.R * scale), Clamp255(fog.G * scale), Clamp255(fog.B * scale));
    }

    private static int Clamp255(double value) => (int)Math.Clamp(Math.Round(value), 0, 255);

    // Color matrix of the floor: a mix with the tint (at most half of it) and the brightness.
    private ColorMatrix FloorMatrix(Color? tint)
    {
        float mix = tint == null ? 0f : Look.FloorTint / 100f * 0.5f;
        float bright = 1f + Look.FloorBrightness / 100f;
        var matrix = new ColorMatrix();
        matrix.Matrix00 = matrix.Matrix11 = matrix.Matrix22 = bright * (1f - mix);
        if (tint != null)
        {
            matrix.Matrix40 = bright * mix * tint.Value.R / 255f;
            matrix.Matrix41 = bright * mix * tint.Value.G / 255f;
            matrix.Matrix42 = bright * mix * tint.Value.B / 255f;
        }
        return matrix;
    }

    // Color matrix of the walls: a little more color, then contrast around the middle gray and a lift in brightness.
    private ColorMatrix WallMatrix()
    {
        float k = Look.WallContrast / 100f;
        float contrast = 1f + 0.9f * k;
        float saturation = 1f + 0.25f * k;
        float lift = 0.5f * (1f - contrast) + 0.06f * k;
        const float wr = 0.3086f, wg = 0.6094f, wb = 0.0820f;
        float[] weight = { wr, wg, wb };
        var matrix = new ColorMatrix();
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                float entry = (1f - saturation) * weight[row] + (row == column ? saturation : 0f);
                matrix[row, column] = entry * contrast;
            }
        }
        matrix.Matrix40 = matrix.Matrix41 = matrix.Matrix42 = lift;
        return matrix;
    }

    // A copy of the picture with the colors changed (the game's picture is shared and stays as it is).
    private static AssetPicture Recolor(AssetPicture source, ColorMatrix matrix, List<Bitmap> owned)
    {
        int width = source.Image.Width, height = source.Image.Height;
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        using (var attributes = new ImageAttributes())
        {
            attributes.SetColorMatrix(matrix);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(source.Image, new Rectangle(0, 0, width, height), 0, 0, width, height, GraphicsUnit.Pixel, attributes);
        }
        owned.Add(bitmap);
        return new AssetPicture(bitmap, source.Half);
    }

    // The same change for a flat color (a floor with no pictures).
    private static Color Recolor(Color color, ColorMatrix matrix)
    {
        float r = color.R / 255f, g = color.G / 255f, b = color.B / 255f;
        float nr = r * matrix.Matrix00 + g * matrix.Matrix10 + b * matrix.Matrix20 + matrix.Matrix40;
        float ng = r * matrix.Matrix01 + g * matrix.Matrix11 + b * matrix.Matrix21 + matrix.Matrix41;
        float nb = r * matrix.Matrix02 + g * matrix.Matrix12 + b * matrix.Matrix22 + matrix.Matrix42;
        return Color.FromArgb(Clamp255(nr * 255), Clamp255(ng * 255), Clamp255(nb * 255));
    }

    // Changes the pictures and colors of a style that was just built, as the look says.
    private void ApplyLook(FloorStyle fresh, GameConfig.WorldTile? tile)
    {
        // Floor.
        AssetPicture?[] withPicture = fresh.Pieces.Where(x => x != null).ToArray();
        Color average = withPicture.Length > 0 ? Average(withPicture.Select(x => x!.Average)) : fresh.FloorColor;
        Color? tint = FloorTintColor(tile, average);
        if (tint != null || Look.FloorBrightness != 0)
        {
            ColorMatrix matrix = FloorMatrix(tint);
            for (int i = 0; i < fresh.Pieces.Length; i++)
            {
                if (fresh.Pieces[i] is AssetPicture piece) fresh.Pieces[i] = Recolor(piece, matrix, fresh.Owned);
            }
            fresh.FloorColor = Recolor(fresh.FloorColor, matrix);
        }

        // Walls: a picture shared by several sets is changed once.
        if (Look.WallContrast > 0)
        {
            ColorMatrix matrix = WallMatrix();
            var done = new Dictionary<AssetPicture, AssetPicture>();
            AssetPicture? Change(AssetPicture? picture)
            {
                if (picture == null) return null;
                if (!done.TryGetValue(picture, out AssetPicture? changed)) done[picture] = changed = Recolor(picture, matrix, fresh.Owned);
                return changed;
            }
            fresh.Wall = Change(fresh.Wall);
            for (int i = 0; i < fresh.SetPictures.Length; i++) fresh.SetPictures[i] = Change(fresh.SetPictures[i]);
            fresh.WallColor = Recolor(fresh.WallColor, matrix);
            for (int i = 0; i < fresh.SetColors.Length; i++) fresh.SetColors[i] = Recolor(fresh.SetColors[i], matrix);
        }
    }

    // ------------------------------------------------------------------ shadows, outline and light

    // The shadow of the walls on the floor: the walls' shape moved away from the light in a few steps, each a little see-through, so it
    // is darkest where it touches the wall and fades out. Only the floor is shaded (the clip is the floor tiles) and the walls are drawn
    // over it afterwards.
    private void DrawWallShadows(Graphics g, List<WallCell> cells, int a0, int a1, int b0, int b1)
    {
        if (Look.ShadowStrength <= 0 || cells.Count == 0) return;
        double length = Look.ShadowLength * 1.5 * scale;
        if (length < 1.5) return;
        (int dx, int dy) = Look.ShadowFall;
        float norm = dx != 0 && dy != 0 ? 0.70710678f : 1f;
        int layers = (int)Math.Clamp(Math.Ceiling(length / 3.0), 1, 8);
        float stepX = (float)(dx * norm * length / layers);
        float stepY = (float)(dy * norm * length / layers);

        using var walls = new GraphicsPath(FillMode.Winding);
        foreach (WallCell cell in cells) walls.AddRectangle(cell.Rect);
        using var floorTiles = new GraphicsPath(FillMode.Winding);
        FloorGrid floor = Doc.Floor;
        for (int a = a0; a <= a1; a++)
        {
            for (int b = b0; b <= b1; b++)
            {
                if (floor.HasTile(a, b)) floorTiles.AddRectangle(CellRect(a * MapCoords.Tile, b * MapCoords.Tile, MapCoords.Tile));
            }
        }

        double darkest = 0.65 * Look.ShadowStrength / 100.0;
        int alpha = (int)Math.Clamp(Math.Round(255 * (1 - Math.Pow(1 - darkest, 1.0 / layers))), 1, 255);
        using var brush = new SolidBrush(Color.FromArgb(alpha, 6, 6, 14));
        GraphicsState state = g.Save();
        g.SetClip(floorTiles, CombineMode.Intersect);
        for (int layer = 1; layer <= layers; layer++)
        {
            g.ResetTransform();
            g.TranslateTransform(stepX * layer, stepY * layer);
            g.FillPath(brush, walls);
        }
        g.Restore(state);
    }

    // The dark line along the edges of the walls that face open floor, and the light line on the ones that face the light.
    private void DrawWallEdges(Graphics g, List<WallCell> cells)
    {
        int width = Look.Outline;
        int light = Look.EdgeLight;
        if ((width <= 0 && light <= 0) || cells.Count == 0 || MapCoords.Sub * scale < 4) return;

        FloorGrid floor = Doc.Floor;
        (int fx, int fy) = Look.ShadowFall;
        using var dark = new Pen(Color.FromArgb(220, 8, 8, 14), Math.Max(1, width)) { Alignment = PenAlignment.Center };
        using var glow = new Pen(Color.FromArgb((int)Math.Round(40 + 150 * light / 100.0), 255, 246, 226), 1f);
        float inset = width / 2f + 1f;
        foreach (WallCell cell in cells)
        {
            Rectangle r = cell.Rect;
            // On the screen the row above has the larger sj.
            bool top = !floor.IsWall(cell.Si, cell.Sj + 1);
            bool bottom = !floor.IsWall(cell.Si, cell.Sj - 1);
            bool left = !floor.IsWall(cell.Si - 1, cell.Sj);
            bool right = !floor.IsWall(cell.Si + 1, cell.Sj);
            if (width > 0)
            {
                if (top) g.DrawLine(dark, r.Left, r.Top, r.Right, r.Top);
                if (bottom) g.DrawLine(dark, r.Left, r.Bottom, r.Right, r.Bottom);
                if (left) g.DrawLine(dark, r.Left, r.Top, r.Left, r.Bottom);
                if (right) g.DrawLine(dark, r.Right, r.Top, r.Right, r.Bottom);
            }
            if (light > 0)
            {
                // An edge faces the light when the shadow falls away from it.
                if (top && fy > 0) g.DrawLine(glow, r.Left + inset, r.Top + inset, r.Right - inset, r.Top + inset);
                if (bottom && fy < 0) g.DrawLine(glow, r.Left + inset, r.Bottom - inset, r.Right - inset, r.Bottom - inset);
                if (left && fx > 0) g.DrawLine(glow, r.Left + inset, r.Top + inset, r.Left + inset, r.Bottom - inset);
                if (right && fx < 0) g.DrawLine(glow, r.Right - inset, r.Top + inset, r.Right - inset, r.Bottom - inset);
            }
        }
    }
}
