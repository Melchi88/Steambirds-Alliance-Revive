using System.Text.Json;

namespace SteambirdsLauncher.Core;

// The values of world.json that the World map page draws on the picture: the safe zone around the spawn, how far a plane reaches the
// enemies, the edge of the world and where dungeon carriers appear. Read again when the file changes, so the circles follow what the
// host types in the World settings tab at once, with the server running or not. The defaults are the ones of the server
// (Server\World\WorldSettings.cs) for a file that is missing or lacks a key.
public sealed class WorldOverlaySettings
{
    public float SpawnX { get; private set; }
    public float SpawnY { get; private set; } = 8.5f;
    public float SafeZoneRadius { get; private set; } = 30f;
    public bool EnemiesEnabled { get; private set; } = true;
    public float SpawnRadius { get; private set; } = 150f;
    public float DespawnRadius { get; private set; } = 260f;
    public float ViewRadius { get; private set; } = 90f;
    public float WakeRadius { get; private set; } = 75f;
    public float SiteSpacingTiles { get; private set; } = 4f;
    public string EdgeMode { get; private set; } = "wall";
    public float EdgeMargin { get; private set; } = 24f;
    public float EdgeNexusDistance { get; private set; } = 20f;
    public bool CarriersEnabled { get; private set; } = true;
    public float CarrierMinDistance { get; private set; } = 120f;
    public float CarrierMaxDistance { get; private set; } = 900f;

    public static string FilePath => LauncherPaths.ServerFile("world.json");

    public static DateTime Stamp() => File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath) : DateTime.MinValue;

    // The settings of world.json, or the defaults when the file is missing or cannot be read.
    public static WorldOverlaySettings Load()
    {
        var result = new WorldOverlaySettings();
        try
        {
            if (!File.Exists(FilePath)) return result;
            using JsonDocument document = JsonDocument.Parse(TextFiles.ReadShared(FilePath), JsoncFile.ParseOptions);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return result;

            if (root.TryGetProperty("spawn", out JsonElement spawn) && spawn.ValueKind == JsonValueKind.Object)
            {
                result.SpawnX = Number(spawn, "x", result.SpawnX);
                result.SpawnY = Number(spawn, "y", result.SpawnY);
                result.SafeZoneRadius = Math.Max(0f, Number(spawn, "safeZoneRadius", result.SafeZoneRadius));
            }
            if (root.TryGetProperty("enemies", out JsonElement enemies) && enemies.ValueKind == JsonValueKind.Object)
            {
                result.EnemiesEnabled = Flag(enemies, "enabled", result.EnemiesEnabled);
                result.SpawnRadius = Math.Max(0f, Number(enemies, "spawnRadius", result.SpawnRadius));
                result.DespawnRadius = Math.Max(0f, Number(enemies, "despawnRadius", result.DespawnRadius));
                result.ViewRadius = Math.Max(0f, Number(enemies, "viewRadius", result.ViewRadius));
                result.WakeRadius = Math.Max(0f, Number(enemies, "wakeRadius", result.WakeRadius));
                result.SiteSpacingTiles = Math.Max(1f, Number(enemies, "siteSpacingTiles", result.SiteSpacingTiles));
            }
            if (root.TryGetProperty("edgeMode", out JsonElement mode) && mode.ValueKind == JsonValueKind.String)
                result.EdgeMode = (mode.GetString() ?? "wall").Trim().ToLowerInvariant();
            else if (root.TryGetProperty("edgeWall", out JsonElement oldWall) && oldWall.ValueKind == JsonValueKind.False)
                result.EdgeMode = "none"; // a world.json from before the edgeMode key
            result.EdgeMargin = Math.Max(0f, Number(root, "edgeMargin", result.EdgeMargin));
            result.EdgeNexusDistance = Math.Max(0f, Number(root, "edgeNexusDistance", result.EdgeNexusDistance));
            if (root.TryGetProperty("carriers", out JsonElement carriers) && carriers.ValueKind == JsonValueKind.Object)
            {
                result.CarriersEnabled = Flag(carriers, "enabled", result.CarriersEnabled);
                result.CarrierMinDistance = Math.Max(0f, Number(carriers, "minDistance", result.CarrierMinDistance));
                result.CarrierMaxDistance = Math.Max(result.CarrierMinDistance, Number(carriers, "maxDistance", result.CarrierMaxDistance));
            }
        }
        catch (Exception)
        {
            // An unreadable file: the picture uses the defaults until it is fixed (the settings page says what is wrong).
        }
        return result;
    }

    private static float Number(JsonElement parent, string name, float fallback) =>
        parent.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out float number) ? number : fallback;

    private static bool Flag(JsonElement parent, string name, bool fallback) =>
        parent.TryGetProperty(name, out JsonElement value) && (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False)
            ? value.GetBoolean() : fallback;
}
