using Lidgren.Network;

// Fog of war: the floor of a dungeon told to each player step by step (dungeons.json "fogOfWar").
//
// The client draws the minimap from the floor tiles it has been told (MiniRadar: OnCellSet of its territory grid), and the same tiles
// are the floor and the walls it draws in the world. Every ClientReceiveTerrainTiles message is merged into what it already has (the open
// world sends its floor in chunks this way), so the floor of a dungeon can go in pieces.
//   - procedural dungeon: the pieces are the rooms of the layout (`layout.reveal` of the map: a room with the corridor it is entered through,
//     and the corridor of a loop on its own; Shared\Procedural\LayoutReveal.cs). The start room goes with the first floor message, before
//     the plane exists, and when a player reaches a room every piece on the way from the start to it goes too (a /room jump, a respawn at
//     a far checkpoint), so the way back shows on the minimap;
//   - fixed dungeon: the pieces are blocks of 4 x 4 tiles (FloorFog.Chunks), and the first floor is what is near the place the plane starts;
//   - in both, a piece goes when the plane gets within `fogOfWarTiles` of it (a little more than the screen shows, so no floor pops in);
//   - each player has their own pieces: a player that has not been near a place does not have it on their minimap.
// A procedural dungeon restarted with another layout first blanks what the client knew of the old one.

// A piece of the floor: the tiles (in the tiles of the map) and the box around them.
internal sealed class RevealPiece
{
    public string Label = "";       // the room (empty for the corridor of a loop and for a block of a fixed dungeon)
    public string Parent = "";      // the room the way here comes from
    public bool Loop;
    public (int A, int B)[] Tiles = Array.Empty<(int, int)>();
    public int MinA, MaxA, MinB, MaxB;

    public void FitBox()
    {
        if (Tiles.Length == 0) return;
        MinA = Tiles.Min(t => t.A); MaxA = Tiles.Max(t => t.A);
        MinB = Tiles.Min(t => t.B); MaxB = Tiles.Max(t => t.B);
    }
}

// How the floor of a map is cut into pieces, and which piece every tile belongs to.
internal sealed class FloorFog
{
    public bool ByRooms;
    public readonly List<RevealPiece> Pieces = new List<RevealPiece>();
    public readonly Dictionary<string, int> PieceOfLabel = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<(int A, int B), int> PieceOfTile = new Dictionary<(int A, int B), int>();
    public readonly Dictionary<(int A, int B), int> PieceNear = new Dictionary<(int A, int B), int>();   // tiles that are not in a piece: the piece next to them

    public const int ChunkTiles = 4;

    // A fixed dungeon: every tile the map tells the client (floor, decor, collisions, abyss) goes in the block of 4 x 4 tiles it is in.
    public static FloorFog Chunks(Maps.Map map, Ground.FloorPlan plan)
    {
        var fog = new FloorFog { ByRooms = false };
        var all = new List<(int A, int B)>();
        map.WriteFloor(new NetBuffer(), plan, out _, null, all);
        var byChunk = new Dictionary<(int A, int B), List<(int A, int B)>>();
        foreach ((int A, int B) tile in all)
        {
            var key = (FloorDiv(tile.A, ChunkTiles), FloorDiv(tile.B, ChunkTiles));
            if (!byChunk.TryGetValue(key, out List<(int A, int B)>? list)) byChunk[key] = list = new List<(int A, int B)>();
            list.Add(tile);
        }
        foreach (KeyValuePair<(int A, int B), List<(int A, int B)>> pair in byChunk.OrderBy(p => p.Key.B).ThenBy(p => p.Key.A))
        {
            var piece = new RevealPiece { Tiles = pair.Value.ToArray() };
            piece.FitBox();
            int index = fog.Pieces.Count;
            fog.Pieces.Add(piece);
            foreach ((int A, int B) tile in piece.Tiles) fog.PieceOfTile[tile] = index;
        }
        return fog;
    }

    private static int FloorDiv(int value, int by) => (int)Math.Floor(value / (double)by);
}

public static partial class DungeonServer
{
    // The fog of this dungeon: null when it is off (the whole floor goes at once).
    private static FloorFog? FogOf(Session s)
    {
        if (!DungeonCatalog.FogOfWar || s.Map == null || s.Plant == null) return null;
        if (s.Procedural != null) return s.Procedural.Info.Fog.Pieces.Count > 0 ? s.Procedural.Info.Fog : null;
        return s.Fog ??= FloorFog.Chunks(s.Map, s.Plant);
    }

    private static HashSet<int> KnownPieces(Session s, long peer)
    {
        if (!s.Revealed.TryGetValue(peer, out HashSet<int>? known)) s.Revealed[peer] = known = new HashSet<int>();
        return known;
    }

    // The piece of the floor a tile goes with: the piece it is part of, or (the decor, collisions and abyss around the floor of a
    // procedural dungeon) the piece of the nearest floor tile.
    private static int PieceOfAnyTile(FloorFog fog, (int A, int B) tile)
    {
        if (fog.PieceOfTile.TryGetValue(tile, out int own)) return own;
        if (fog.PieceNear.TryGetValue(tile, out int cached)) return cached;
        int found = -1;
        for (int ring = 1; ring <= 10 && found < 0; ring++)
        {
            for (int dA = -ring; dA <= ring && found < 0; dA++)
            {
                for (int dB = -ring; dB <= ring && found < 0; dB++)
                {
                    if (Math.Max(Math.Abs(dA), Math.Abs(dB)) != ring) continue;
                    if (fog.PieceOfTile.TryGetValue((tile.A + dA, tile.B + dB), out int piece)) found = piece;
                }
            }
        }
        int result = Math.Max(0, found);
        fog.PieceNear[tile] = result;
        return result;
    }

    private static string PieceName(FloorFog fog, int index) => fog.Pieces[index].Label.Length > 0 ? fog.Pieces[index].Label : (fog.Pieces[index].Loop ? "loop" : "block") + index;

    // Tells one player the floor of these pieces (the ones they do not know yet).
    private static void SendPieces(Session s, NetConnection member, FloorFog fog, IEnumerable<int> pieces, Action<string, string> log)
    {
        HashSet<int> known = KnownPieces(s, member.RemoteUniqueIdentifier);
        var fresh = new HashSet<int>(pieces.Where(known.Add));
        if (fresh.Count == 0) return;

        NetOutgoingMessage m = s.Server.CreateMessage();
        s.Map!.WriteFloor(m, s.Plant, out string summary, tile => fresh.Contains(PieceOfAnyTile(fog, tile)));
        int bytes = m.LengthBytes;
        s.Server.SendMessage(m, member, NetDeliveryMethod.ReliableOrdered, 0);
        log("FLOOR", "[dungeon] floor of " + fresh.Count + " piece(s) (" + string.Join(",", fresh.OrderBy(i => i).Take(6).Select(i => PieceName(fog, i))) + (fresh.Count > 6 ? ",..." : "") +
            ") sent to " + PlayerSessions.NameOf(member) + " (" + bytes + " bytes, " + summary + ")");
    }

    // The first floor of a player: the whole map; or (fog of war) the start room of a procedural dungeon, or what is near the place a
    // plane starts in a fixed one.
    private static void SendFirstFloor(Session s, NetConnection member, Action<string, string> log)
    {
        FloorFog? fog = FogOf(s);
        if (fog == null)
        {
            NetOutgoingMessage m = s.Server.CreateMessage();
            s.Map!.WriteFloor(m, s.Plant, out string summary);
            int bytes = m.LengthBytes;
            s.Server.SendMessage(m, member, NetDeliveryMethod.ReliableOrdered, 0);
            log("FLOOR", "[dungeon] ClientReceiveTerrainTiles sent (" + bytes + " bytes, " + s.Map.Name + ": " + summary + ")");
            return;
        }
        s.Revealed.Remove(member.RemoteUniqueIdentifier);
        if (fog.ByRooms)
        {
            SendPieces(s, member, fog, new[] { fog.PieceOfLabel.TryGetValue("0", out int start) ? start : 0 }, log);
            return;
        }
        Maps.Point spawn = s.Map!.Checkpoints.Count > 0 ? s.Map.Checkpoints[Math.Clamp(s.Checkpoint, 0, s.Map.Checkpoints.Count - 1)].Point : s.Map.Spawn;
        RevealNear(s, member, fog, spawn.A, spawn.B, log);
    }

    // Each tick: the pieces the plane has come near.
    private static void UpdateReveal(Session s, NetConnection member, float pa, float pb, Action<string, string> log)
    {
        FloorFog? fog = FogOf(s);
        if (fog != null) RevealNear(s, member, fog, pa, pb, log);
    }

    private static void RevealNear(Session s, NetConnection member, FloorFog fog, float pa, float pb, Action<string, string> log)
    {
        HashSet<int> known = KnownPieces(s, member.RemoteUniqueIdentifier);
        if (known.Count == fog.Pieces.Count) return;
        float reach = DungeonCatalog.FogOfWarTiles;
        List<int>? near = null;
        for (int i = 0; i < fog.Pieces.Count; i++)
        {
            if (known.Contains(i)) continue;
            RevealPiece piece = fog.Pieces[i];
            if (TileDistance(pa, pb, piece.MinA, piece.MinB, piece.MaxA, piece.MaxB) > reach) continue;       // the box is too far: so are the tiles
            bool inReach = false;
            foreach ((int a, int b) in piece.Tiles)
            {
                if (TileDistance(pa, pb, a, b, a, b) > reach) continue;
                inReach = true;
                break;
            }
            if (inReach) (near ??= new List<int>()).Add(i);
        }
        if (near != null) SendPieces(s, member, fog, near, log);
    }

    // Distance (tiles) from a point to the box of tiles minA..maxA, minB..maxB (each tile covers a..a+1).
    private static float TileDistance(float pa, float pb, int minA, int minB, int maxA, int maxB)
    {
        float dA = Math.Max(0f, Math.Max(minA - pa, pa - (maxA + 1)));
        float dB = Math.Max(0f, Math.Max(minB - pb, pb - (maxB + 1)));
        return MathF.Sqrt(dA * dA + dB * dB);
    }

    // A player reached a room of a procedural dungeon: the whole way from the start to it is theirs now.
    private static void RevealWay(Session s, NetConnection member, string label, Action<string, string> log)
    {
        FloorFog? fog = FogOf(s);
        if (fog == null || !fog.ByRooms) return;
        var way = new List<int>();
        for (int guard = 0; label.Length > 0 && fog.PieceOfLabel.TryGetValue(label, out int piece) && guard < 64; guard++)
        {
            way.Add(piece);
            label = fog.Pieces[piece].Parent;
        }
        SendPieces(s, member, fog, way, log);
    }

    // Every tile a map tells the client (the floor and the abyss around it).
    private static HashSet<(int A, int B)> TilesOf(Session s)
    {
        var list = new List<(int A, int B)>();
        s.Map!.WriteFloor(new NetBuffer(), s.Plant, out _, null, list);
        return new HashSet<(int A, int B)>(list);
    }

    // A dungeon restarted: with another layout the client first forgets the floor of the old one (what the new one does not cover), then
    // the players get their first floor again. The same layout: the client keeps what it knows, and the new session sends again from the start.
    private static void ResendFloor(Session old, Session fresh, bool newLayout, Action<string, string> log)
    {
        if (fresh.Map == null || fresh.Plant == null) return;
        HashSet<(int A, int B)>? blank = null;
        if (newLayout && old.Map != null && old.Plant != null)
        {
            HashSet<(int A, int B)> keep = TilesOf(fresh);
            blank = TilesOf(old);
            blank.ExceptWith(keep);
        }
        foreach (NetConnection member in Connected(fresh))
        {
            if (blank != null && blank.Count > 0)
            {
                NetOutgoingMessage m = fresh.Server.CreateMessage();
                fresh.Map.WriteBlank(m, blank);
                fresh.Server.SendMessage(m, member, NetDeliveryMethod.ReliableOrdered, 0);
                log("FLOOR", "[dungeon] " + blank.Count + " tile(s) of the old layout blanked for " + PlayerSessions.NameOf(member));
            }
            // a restart with the same layout without fog needs nothing: the client has the whole floor
            if (newLayout || FogOf(fresh) != null) SendFirstFloor(fresh, member, log);
        }
    }
}
