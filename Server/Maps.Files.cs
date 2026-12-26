using System.Globalization;
using System.Text.Json;
using Lidgren.Network;

// Maps: the classes of the map JSON file (what the map editor saves).
public static partial class Maps
{
    // ================================================================== file (JSON)

    public sealed class MapFile
    {
        public string Format { get; set; } = "";
        public int Version { get; set; }
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Terrain { get; set; } = "";
        public int Territory { get; set; }
        public FloorFile? Floor { get; set; }
        public List<DecorFile>? Decor { get; set; }
        public List<BuildingFile>? Buildings { get; set; }
        public PointFile? Spawn { get; set; }
        public Dictionary<string, PointFile>? Points { get; set; }
        public Dictionary<string, List<PointFile>>? Groups { get; set; }
        public Dictionary<string, AreaFile>? Areas { get; set; }
        public Dictionary<string, float>? Lines { get; set; }
        public Dictionary<string, float>? Values { get; set; }
        public List<CheckpointFile>? Checkpoints { get; set; }
        public List<GateFile>? Gates { get; set; }
        // The gates of the side corridors (a column of sub-cells): DungeonMapData builds them; here only their names are read, so that a script
        // can name them (MapScript.Validate).
        public List<GateFile>? SideGates { get; set; }
        public List<SignFile>? Signs { get; set; }
        // What the client's own event system is told about the map (hints, speech, fireworks, teleport locks): Shared\Maps\ClientInfoFile.cs,
        // docs/map-format.md ("clientInfo").
        public SteambirdsShared.ClientInfoFile? ClientInfo { get; set; }
        // What happens in the map (rules, spawns, jumps): Scripting\MapScript.cs, docs/map-script.md.
        public MapScript.ScriptDef? Script { get; set; }
        // Solid places that were only scenery (the Rebel City props): each rectangle closes the wall sub-cells (3 u) whose
        // center is inside it, so planes cannot fly through. Written as walls on the tiles of the floor message.
        public List<CollisionFile>? Collisions { get; set; }
    }

    public sealed class CollisionFile
    {
        public string Name { get; set; } = "";
        public float MinU { get; set; }
        public float MaxU { get; set; }
        public float MinV { get; set; }
        public float MaxV { get; set; }
        public string Note { get; set; } = "";
    }

    public sealed class FloorFile
    {
        public bool WallsOnEdges { get; set; } = true;
        public int VoidMargin { get; set; }
        public int VoidTerritory { get; set; } = 74;
        public List<int>? DrawingPieces { get; set; }
        // How often each piece of "drawingPieces" comes up: piece id (as text) -> weight. A piece it does not list weighs 1, 0 = never.
        // Without it the pieces repeat on a fixed diagonal (SteambirdsShared.FloorPiecePicker).
        public Dictionary<string, float>? PieceWeights { get; set; }
        public DrawingFile? Drawing { get; set; }
        public List<PieceFile>? Pieces { get; set; }
        // World floor: a tile kind of the game's territoryTiles ("lowlands2", "industrialboss"...). The floor uses the pieces and the
        // scatter of the open world's ground of that kind (WorldFloorLook). "drawingPieces" and "territory" stay as the fallback.
        public string? WorldTile { get; set; }
        // Territory ids whose wall art is mixed across the floor tiles. Empty = every tile uses "territory".
        public List<int>? WallSets { get; set; }
        // Rectangles (u, v) whose tiles take another territory than the map's (floor height, wall art, light, fog, palette), walled or
        // not. A tile follows the last area that holds its center. Wins over "wallSets".
        public List<TerritoryAreaFile>? TerritoryAreas { get; set; }
        // Chance (0..1) that a tile with no wall gets one scatter piece; without it the kind's own probability. 0 = no scatter.
        public float? ScatterChance { get; set; }
        // Changes which pieces land where (the same seed always gives the same floor).
        public int ScatterSeed { get; set; }
    }

    public sealed class TerritoryAreaFile
    {
        public string Name { get; set; } = "";
        public int Territory { get; set; }
        public float MinU { get; set; }
        public float MaxU { get; set; }
        public float MinV { get; set; }
        public float MaxV { get; set; }
        public string Note { get; set; } = "";
    }

    public sealed class DrawingFile
    {
        public int SiStart { get; set; }
        public int SjStart { get; set; }
        public List<string>? Lines { get; set; }
    }

    public sealed class PieceFile
    {
        public int P { get; set; }
        public int Q { get; set; }
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public float? Rot { get; set; }
    }

    public sealed class DecorFile
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public float U { get; set; }
        public float V { get; set; }
        public float Z { get; set; } = 0.5f;
        public float Rot { get; set; }
    }

    public sealed class BuildingFile
    {
        public int Prefab { get; set; }
        public string Name { get; set; } = "";
        public float U { get; set; }
        public float V { get; set; }
        public float Rot { get; set; }
        public string? Store { get; set; }
    }

    public sealed class PointFile
    {
        public float U { get; set; }
        public float V { get; set; }
        public float Rot { get; set; }
    }

    public sealed class AreaFile
    {
        public float MinU { get; set; }
        public float MaxU { get; set; }
        public float MinV { get; set; }
        public float MaxV { get; set; }
    }

    public sealed class CheckpointFile
    {
        public string Name { get; set; } = "";
        public float ActiveAtV { get; set; }
        // When present the checkpoint works once a plane has passed this u instead of ActiveAtV.
        public float? ActiveAtU { get; set; }
        public float U { get; set; }
        public float V { get; set; }
        public float Rot { get; set; }
        // Procedural dungeons: the number of the room ("5", "5b2") and the areas that count as being in it (names of "areas").
        public string? Label { get; set; }
        public List<string>? Area { get; set; }
    }

    public sealed class GateFile
    {
        public string Name { get; set; } = "";
        public string Type { get; set; } = "";
        public int Sj { get; set; }
        public int SiFrom { get; set; }
        public int SiTo { get; set; }
        public bool Damageable { get; set; }
    }

    public sealed class SignFile
    {
        public string Key { get; set; } = "";
        public float U { get; set; }
        public float V { get; set; }
        public float Radius { get; set; } = 14f;
        public float Rot { get; set; }
    }
}
