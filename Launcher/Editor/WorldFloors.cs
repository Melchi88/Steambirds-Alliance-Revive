using System.Drawing;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Core.GameData;

namespace SteambirdsLauncher.Editor;

// The "world floor" of a map (floor.worldTile): the ground of a tile kind of the open world (lowlands, highlands3, an Iron Lair
// boss zone...) instead of the ground of a dungeon. The game's own list of tile kinds comes from the configBinary
// (GameConfig.WorldTiles); the server gives the floor its look: the pieces by weight and the random scatter (Server\World\WorldFloorLook.cs).
//
// Choosing one sets the floor pieces of that ground. It does not change the territory: walls and the color palette are their own fields.
internal static class WorldFloors
{
    public static IReadOnlyList<GameConfig.WorldTile> Tiles => EditorAssets.WorldTiles;

    // Every territory, including kinds with no floor (the Combat Sim walls).
    public static IReadOnlyList<GameConfig.WorldTile> Looks => EditorAssets.TerritoryTiles;

    // False without the game's data (no configBinary): the editor cannot list the tile kinds.
    public static bool Available => Tiles.Count > 0;

    public static IEnumerable<string> Names() => Tiles.Select(t => t.Name);

    public static GameConfig.WorldTile? Find(string name)
    {
        if (name.Length == 0) return null;
        foreach (GameConfig.WorldTile tile in Tiles)
        {
            if (string.Equals(tile.Name, name, StringComparison.OrdinalIgnoreCase)) return tile;
        }
        return null;
    }

    // The tile kind the map asks for in "floor.worldTile" (null when it asks for none or the name is not known).
    public static GameConfig.WorldTile? Of(JsonObject root) => Find(Json.Str(Json.ObjOrNull(root, "floor"), "worldTile").Trim());

    // First tile kind with this territory id (the wall art and the colors of a map follow its territory).
    public static GameConfig.WorldTile? ForTerritory(int territory) => Looks.FirstOrDefault(t => t.Id == territory);

    // The territory whose walls use this tag. A tag that is also a tile name wins over another tile that only borrowed the tag.
    public static GameConfig.WorldTile? ForWallTag(string tag)
    {
        if (tag.Length == 0) return null;
        GameConfig.WorldTile? named = null;
        GameConfig.WorldTile? any = null;
        foreach (GameConfig.WorldTile tile in Looks)
        {
            if (!tile.WallTag.Equals(tag, StringComparison.OrdinalIgnoreCase)) continue;
            any ??= tile;
            if (tile.Name.Equals(tag, StringComparison.OrdinalIgnoreCase)) named = tile;
        }
        return named ?? any;
    }

    // The floor picture of a world-floor choice (its first center piece).
    public static AssetPicture? FloorPicture(string name)
    {
        GameConfig.WorldTile? tile = Find(name);
        if (tile == null || tile.GroundTag.Length == 0) return null;
        int[] pieces = EditorAssets.Current.CenterPiecesOf(tile.GroundTag);
        return pieces.Length == 0 ? null : EditorAssets.Current.PictureOfGround("", pieces[0]);
    }

    // The wall picture of a ground-asset name (dungeoncombatsim_wall_01 and the rest).
    public static AssetPicture? WallPicture(string assetName) =>
        assetName.Length == 0 ? null : EditorAssets.Current.PictureOfGround(assetName);

    // A strip of the territory's own colors, for the palette field. Kept: the same strip is asked for every row.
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

    public static GameConfig.WorldTile? FindLook(string name)
    {
        if (name.Length == 0) return null;
        foreach (GameConfig.WorldTile tile in Looks)
        {
            if (string.Equals(tile.Name, name, StringComparison.OrdinalIgnoreCase)) return tile;
        }
        return null;
    }

    public static IEnumerable<string> LookNames() => Looks.Select(t => t.Name);

    // The wall asset the wall field shows for the map's territory (the first picture that exists).
    public static string WallAsset(int territory)
    {
        GameConfig.WorldTile? tile = ForTerritory(territory);
        if (tile == null || tile.WallTag.Length == 0) return "";
        EditorAssets assets = EditorAssets.Current;
        foreach (string suffix in new[] { "_wall_01", "_wall_02", "_wall_03" })
        {
            string name = tile.WallTag + suffix;
            foreach (string known in assets.GroundNames.Values)
            {
                if (known.Equals(name, StringComparison.OrdinalIgnoreCase)) return known;
            }
        }
        return "";
    }

    public static string Label(string name) => (Find(name) ?? FindLook(name))?.ToString() ?? name;

    // What a tile kind gives the map, in one line.
    public static string Describe(GameConfig.WorldTile tile)
    {
        EditorAssets assets = EditorAssets.Current;
        int pieces = assets.CenterPiecesOf(tile.GroundTag).Length;
        string scatter = tile.HasScatter
            ? L.F("scatter '{0}' on {1}% of the tiles with no wall", tile.ScatterTag, Math.Round(tile.ScatterChance * 100))
            : L.T("no scatter");
        return L.F("{0}: territory {1}, {2} floor pieces ('{3}'), {4}.", tile, tile.Id, pieces, tile.GroundTag, scatter);
    }

    // A world floor was picked: the map takes that ground's floor pieces. The territory (walls and colors) stays as it is.
    // The scatter fields stay while a world floor is set; they go away when it is cleared.
    public static void Apply(MapDocument document, string name)
    {
        JsonObject floor = document.FloorJson;
        GameConfig.WorldTile? tile = Find(name);
        if (tile == null)
        {
            floor.Remove("scatterChance");
            floor.Remove("scatterSeed");
            return;
        }

        int[] pieces = EditorAssets.Current.CenterPiecesOf(tile.GroundTag);
        if (pieces.Length > 0) floor["drawingPieces"] = Json.IntArray(pieces);
    }
}
