using System.Drawing;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.Editor;

// The territories of the game's ground (GameConfig.TerritoryTiles) as the editor looks them up: by name, by number, and the strip of
// colors of each one. What a map's terrain is made of (TerrainCatalog) and what the map editor draws (the walls and the colors of the
// preview) read from here.
//
// A map can still name a "world floor" (floor.worldTile: the open-world ground the server takes its pieces and scatter from). The editor
// no longer offers it (the terrain gives the pieces and their frequencies), but it keeps checking the name a file has.
internal static class WorldFloors
{
    // Tile kinds that have floor pieces.
    public static IReadOnlyList<GameConfig.WorldTile> Tiles => EditorAssets.WorldTiles;

    // Every territory, including kinds with no floor (the Combat Sim walls).
    public static IReadOnlyList<GameConfig.WorldTile> Looks => EditorAssets.TerritoryTiles;

    // False without the game's data (no configBinary): the editor cannot list the tile kinds.
    public static bool Available => Tiles.Count > 0;

    public static GameConfig.WorldTile? Find(string name)
    {
        if (name.Length == 0) return null;
        foreach (GameConfig.WorldTile tile in Tiles)
        {
            if (string.Equals(tile.Name, name, StringComparison.OrdinalIgnoreCase)) return tile;
        }
        return null;
    }

    // First territory with this number (the wall art and the colors of a map follow its territory).
    public static GameConfig.WorldTile? ForTerritory(int territory) => Looks.FirstOrDefault(t => t.Id == territory);

    public static GameConfig.WorldTile? FindLook(string name)
    {
        if (name.Length == 0) return null;
        foreach (GameConfig.WorldTile tile in Looks)
        {
            if (string.Equals(tile.Name, name, StringComparison.OrdinalIgnoreCase)) return tile;
        }
        return null;
    }

    // A strip of the territory's own colors (minimap, fog, light and ground colors). Kept: the same strip is asked for every row.
    public static AssetPicture? Palette(string name)
    {
        GameConfig.WorldTile? tile = FindLook(name);
        if (tile == null) return null;
        if (swatches.TryGetValue(tile.Name, out AssetPicture? ready)) return ready;
        Color[] colors = tile.Colors.Length > 0 ? tile.Colors : new[] { Color.DimGray };
        int stripe = 48;
        var image = new Bitmap(Math.Max(1, colors.Length) * stripe, stripe, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(image))
        {
            for (int i = 0; i < colors.Length; i++)
            {
                using var brush = new SolidBrush(colors[i]);
                g.FillRectangle(brush, i * stripe, 0, stripe, stripe);
            }
        }
        ready = new AssetPicture(image, 1);
        swatches[tile.Name] = ready;
        return ready;
    }

    private static readonly Dictionary<string, AssetPicture> swatches = new Dictionary<string, AssetPicture>(StringComparer.OrdinalIgnoreCase);
}
