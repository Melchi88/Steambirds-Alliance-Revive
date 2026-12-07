using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// How the map editor draws the floor and the walls so the two are easy to tell apart. These are view settings of the editor only: they
// never reach a map file and the game draws its own look. View > Floor and walls changes them; they are kept in
// map-editor-look.json in the launcher's data folder.
internal sealed class MapLook
{
    public const int MaxShadowLength = 8;

    // The floor takes a little of the fog color of the map's terrain (0 = none, 100 = the most the editor allows, half the color).
    public int FloorTint { get; set; } = 30;

    // Lighter or darker floor, -50..50 percent.
    public int FloorBrightness { get; set; }

    // Walls get more contrast, a bit more color and a lift in brightness (0 = the game's picture as it is).
    public int WallContrast { get; set; } = 50;

    // The shadow the walls throw on the floor: how dark it is where it starts (0 = none), how far it reaches (in steps of half a wall
    // cell, 1.5 u) and where the light comes from.
    public int ShadowStrength { get; set; } = 55;
    public int ShadowLength { get; set; } = 3;
    public int LightFrom { get; set; }

    // A dark line, in pixels, along every wall edge that faces open floor (0 = none), and a light line on the edges that face the light.
    public int Outline { get; set; } = 1;
    public int EdgeLight { get; set; } = 40;

    private static readonly string[] LightNames =
    {
        "Light from the top left", "Light from the top", "Light from the top right", "Light from the left",
        "Light from the right", "Light from the bottom left", "Light from the bottom", "Light from the bottom right"
    };

    // Where the shadow falls on the screen (x to the right, y down) for each "light from": away from the light.
    private static readonly (int X, int Y)[] Falls =
    {
        (1, 1), (0, 1), (-1, 1), (1, 0), (-1, 0), (1, -1), (0, -1), (-1, -1)
    };

    public static int LightCount => Falls.Length;

    public static string LightName(int index) => L.T(LightNames[Math.Clamp(index, 0, LightNames.Length - 1)]);

    public (int X, int Y) ShadowFall => Falls[Math.Clamp(LightFrom, 0, Falls.Length - 1)];

    // Changes that need the pictures of the floor and walls made again (the other settings are drawn on top of them).
    public string PictureKey => FloorTint + "/" + FloorBrightness + "/" + WallContrast;

    public MapLook Clone() => (MapLook)MemberwiseClone();

    // The look the editor starts with.
    public static MapLook Defaults() => new MapLook();

    // The game's own pictures and colors, with nothing added.
    public static MapLook Plain() => new MapLook
    {
        FloorTint = 0, FloorBrightness = 0, WallContrast = 0, ShadowStrength = 0, Outline = 0, EdgeLight = 0
    };

    private static string FilePath => Path.Combine(LauncherPaths.DataFolder, "map-editor-look.json");

    public static MapLook Load()
    {
        var look = new MapLook();
        try
        {
            if (!File.Exists(FilePath)) return look;
            if (JsonNode.Parse(File.ReadAllText(FilePath)) is not JsonObject root) return look;
            look.FloorTint = Read(root, "floorTint", look.FloorTint, 0, 100);
            look.FloorBrightness = Read(root, "floorBrightness", look.FloorBrightness, -50, 50);
            look.WallContrast = Read(root, "wallContrast", look.WallContrast, 0, 100);
            look.ShadowStrength = Read(root, "shadowStrength", look.ShadowStrength, 0, 100);
            look.ShadowLength = Read(root, "shadowLength", look.ShadowLength, 1, MaxShadowLength);
            look.LightFrom = Read(root, "lightFrom", look.LightFrom, 0, Falls.Length - 1);
            look.Outline = Read(root, "outline", look.Outline, 0, 3);
            look.EdgeLight = Read(root, "edgeLight", look.EdgeLight, 0, 100);
        }
        catch (Exception)
        {
            // A file nobody can read is a file with the defaults.
            return new MapLook();
        }
        return look;
    }

    public void Save()
    {
        try
        {
            var root = new JsonObject
            {
                ["floorTint"] = FloorTint,
                ["floorBrightness"] = FloorBrightness,
                ["wallContrast"] = WallContrast,
                ["shadowStrength"] = ShadowStrength,
                ["shadowLength"] = ShadowLength,
                ["lightFrom"] = LightFrom,
                ["outline"] = Outline,
                ["edgeLight"] = EdgeLight
            };
            TextFiles.WriteAtomic(FilePath, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }), withBom: false);
        }
        catch (Exception)
        {
            // The look is a convenience: a folder that cannot be written only means it is not remembered.
        }
    }

    private static int Read(JsonObject root, string key, int fallback, int min, int max)
    {
        if (root[key] is not JsonValue value || !value.TryGetValue(out int number)) return fallback;
        return Math.Clamp(number, min, max);
    }
}
