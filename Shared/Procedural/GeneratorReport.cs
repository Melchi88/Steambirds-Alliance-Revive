using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SteambirdsProcedural;

// What a room is in the layout: on the main route (RouteIndex 0 = start ... last = boss) or in a branch that hangs on a route room.
public sealed class RoomRole
{
    public int RoomIndex { get; init; }
    public RoomType Type { get; init; }
    public int RouteIndex { get; init; } = -1;   // position on the main route; -1 for a branch room
    public int BranchAt { get; init; } = -1;     // route index of the room the branch hangs on (branch rooms only)
    public int BranchStep { get; init; }         // 1, 2, ... along the branch (0 on the route)
    public int Parent { get; init; } = -1;       // room index this room was attached to
}

public sealed class GeneratedLayout
{
    public LayoutBuilder Builder { get; init; } = null!;
    public IReadOnlyList<RoomRole> Roles { get; init; } = Array.Empty<RoomRole>();
    public ulong Seed { get; init; }
    public int RouteLength { get; init; }

    // The side the route was steered towards (the one the seed picked when the setting is "random"); null = not steered.
    public Side? Direction { get; init; }

    // For each room: does its entrance (the connection to the room it hangs on) get a gate? The start has none.
    public IReadOnlyList<bool> Gated { get; init; } = Array.Empty<bool>();

    // The number of each room (`5`, `5b2`) and the order of the checkpoints.
    public RoomLabels Labels => labels ??= RoomLabels.Build(this);
    private RoomLabels? labels;

    public PlacedRoom Start => Builder.Rooms[0];
    public PlacedRoom Boss => Builder.Rooms[RouteLength - 1];

    // Where the dungeon begins: always the middle of the start room (a cell of the whole layout).
    public (int Si, int Sj) SpawnCell
    {
        get
        {
            (int si, int sj) = Start.Room.CenterCell();
            return (si + 4 * Start.OffA, sj + 4 * Start.OffB);
        }
    }

    // The layout as text: the same seed, folder and settings always give the same text.
    public string Signature()
    {
        var sb = new StringBuilder();
        foreach (PlacedRoom r in Builder.Rooms)
            sb.Append(r.Room.Id).Append('@').Append(r.Rot).Append(':').Append(r.OffA).Append(',').Append(r.OffB).Append(';');
        sb.Append('|');
        foreach (PlacedConnection c in Builder.Connections)
        {
            sb.Append(c.From.Owner.Index).Append('.').Append(c.From.Index).Append('-').Append(c.To.Owner.Index).Append('.').Append(c.To.Index)
              .Append(':').Append(c.Connector.Tiles.Length).Append(c.IsLoop ? 'L' : 'T').Append(';');
        }
        return sb.ToString();
    }
}

public sealed class GeneratorReport
{
    public ulong Seed { get; set; }
    public int Trials { get; set; }
    public int Restarts { get; set; }
    public double Millis { get; set; }
    public int Rooms { get; set; }
    public int Corridors { get; set; }
    public int LoopsTouching { get; set; }
    public int LoopsCorridor { get; set; }
    public int Branches { get; set; }
    public int LootPlanned { get; set; }
    public int LootFallbacks { get; set; }      // loot rooms that went on a route room outside the window, or as a branch of the loot room alone
    public string Direction { get; set; } = "";  // "east", "west", "north", "south" or "" (not steered)
    public int GatedRooms { get; set; }
    public int ExtentA { get; set; }
    public int ExtentB { get; set; }
    public Dictionary<RoomType, int> RoomsByType { get; } = new Dictionary<RoomType, int>();
    public List<string> Warnings { get; } = new List<string>();

    public string Summary()
    {
        string types = string.Join(", ", Enum.GetValues(typeof(RoomType)).Cast<RoomType>()
            .Where(t => RoomsByType.TryGetValue(t, out int n) && n > 0).Select(t => RoomsByType[t] + " " + ProceduralRules.FolderName(t)));
        return "seed " + Seed + ": " + Rooms + " rooms (" + types + "), " + Branches + " branches, " + Corridors + " corridors, " +
            (Direction.Length > 0 ? "heading " + Direction + ", " : "") + "loops " +
            LoopsTouching + " touching + " + LoopsCorridor + " corridor, " + ExtentA + " x " + ExtentB + " tiles; " + Trials + " trials, " +
            Restarts + " restarts, " + Millis.ToString("F1") + " ms" + (Warnings.Count > 0 ? "; " + Warnings.Count + " warnings" : "");
    }
}

public sealed class GeneratorResult
{
    public bool Ok => Layout != null;
    public GeneratedLayout? Layout { get; init; }
    public string Failure { get; init; } = "";
    public GeneratorReport Report { get; init; } = new GeneratorReport();
}
