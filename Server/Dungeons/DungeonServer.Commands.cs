using System.Globalization;
using System.Net;
using Lidgren.Network;
using Info = MapInfo;

public static partial class DungeonServer
{
    // ================================================================== commands

    // /room N and /boss: what is before the room disappears (counted as cleared), the doors on the way open and the
    // plane goes to the checkpoint of the room.
    private static void SkipTo(Session s, NetConnection who, int index, double now, Action<string, string> log)
    {
        if (!s.Started)
        {
            Chat(s, "Wait for the plane to spawn to jump rooms.");
            return;
        }
        if (s.ByZone && s.Procedural != null)
        {
            SkipToLayout(s, who, index, now, log);
            return;
        }
        Maps.Checkpoint target = s.Map!.Checkpoints[index];
        float targetB = target.RoomB;

        int rooms = 0;
        foreach (RoomState room in s.Rooms)
        {
            if (room.Area.MaxB > targetB + 0.01f || room.Cleared) continue;
            ClearBySkip(s, room, now);
            rooms++;
        }
        int gates = 0;
        foreach (GateState gate in s.Gates)
        {
            if (gate.Open) continue;
            bool before = gate.Side
                ? s.RoomsByName.TryGetValue(gate.Def.Room, out RoomState? sideRoom) && sideRoom.Cleared
                : gate.B < targetB;
            if (!before) continue;
            OpenGate(s, gate, false, now);
            gates++;
        }

        s.Checkpoint = Math.Max(s.Checkpoint, index);
        target.Point.World(out float x, out float y);
        WorldObjects.SendTeleport(s.Server, who, x, y, target.Point.Rotation, 0.2f);   // only who asked: the others stay where they are
        Chat(s, "Going to: " + target.Name + " (" + rooms + " room(s) and " + gates + " gate(s) behind).");
        log("DUNGEON", "[dungeon] jump to '" + target.Name + "': " + rooms + " room(s) and " + gates + " gate(s) released");
    }

    // A room that a jump leaves behind: its units go, it counts as cleared.
    private static void ClearBySkip(Session s, RoomState room, double now)
    {
        foreach (Tracked t in s.Units.Values.Where(u => u.Room == room)) t.Removed = true;
        Enemies.RemoveGroup(s.Connection, room.Group, false, now);
        Enemies.RemoveGroup(s.Connection, room.Extra, false, now);
        foreach (DungeonMapData.PlacedUnits p in DungeonMapData.AllUnits(room.Encounter)) s.DeadTypes.Add(p.Type);
        room.Spawned = room.Awake = room.Cleared = true;
        room.Wave = room.Encounter.Waves?.Count - 1 ?? -1;
        room.WaveAt = -1;
        s.Deferred.RemoveAll(d => d.Room == room);
    }

    // The jump of a procedural dungeon: what is behind is the way from the start to the room (its parents, by the layout of the
    // map), not what lies lower on the map; the rooms of other branches stay as they are. The gates of that way open, the target
    // room's entrance too, and the plane goes to the checkpoint of the room.
    private static void SkipToLayout(Session s, NetConnection who, int index, double now, Action<string, string> log)
    {
        Maps.Checkpoint target = s.Map!.Checkpoints[index];
        ProceduralInfo info = s.Procedural!.Info;
        var before = new List<string>();     // prefixes of the rooms on the way, the target not included
        var way = new List<string>();        // ... and the target's
        string label = target.Label;
        for (int guard = 0; label.Length > 0 && info.Rooms.TryGetValue(label, out (string Prefix, string Parent) room) && guard < 64; guard++)
        {
            way.Add(room.Prefix);
            if (guard > 0) before.Add(room.Prefix);
            label = room.Parent;
        }

        int rooms = 0;
        foreach (RoomState room in s.Rooms)
        {
            if (room.Cleared || !before.Any(p => room.Name.StartsWith(p, StringComparison.Ordinal))) continue;
            ClearBySkip(s, room, now);
            rooms++;
        }
        int gates = 0;
        foreach (GateState gate in s.Gates)
        {
            if (gate.Open || !way.Any(p => gate.Def.Name.StartsWith(p, StringComparison.Ordinal))) continue;
            OpenGate(s, gate, false, now);
            gates++;
        }

        s.Reached[who.RemoteUniqueIdentifier] = index;
        target.Point.World(out float x, out float y);
        WorldObjects.SendTeleport(s.Server, who, x, y, target.Point.Rotation, 0.2f);   // only who asked: the others stay where they are
        Chat(s, "Going to: " + target.Name + " (" + rooms + " room(s) and " + gates + " gate(s) behind).");
        log("DUNGEON", "[dungeon] jump to '" + target.Name + "': " + rooms + " room(s) and " + gates + " gate(s) released");
    }

    // /restart: everything goes, the dungeon starts again from the entrance (the same layout; `newLayout` makes another one).
    private static void Restart(Session s, double now, Action<string, string> log, bool newLayout = false)
    {
        int units = Enemies.RemoveAll(s.Connection, now);
        foreach (NetConnection member in Connected(s))
        {
            foreach ((int id, float x, float y) in s.Objects)
                WorldObjects.SendRemoval(s.Server, member, id, x, y, WorldObjects.ReasonFizzled, now);
        }

        // The same players, the same relay group, a dungeon from scratch.
        Session fresh = NewSession(s.Server, s.Connection, s.Entry, now, log, newLayout, newLayout ? null : s.Procedural);
        fresh.Id = s.Id;
        fresh.Members.Clear();
        fresh.Members.AddRange(s.Members);
        foreach (NetConnection member in fresh.Members)
        {
            sessions[member.RemoteUniqueIdentifier] = fresh;
            fresh.Synced.Add(member.RemoteUniqueIdentifier);   // StartDungeon sends everything to all of them
        }
        log("DUNGEON", "[dungeon] /restart: " + units + " unit(s) and " + s.Objects.Count + " object(s) removed");
        if (fresh.Procedural != null || s.Procedural != null) ResendFloor(s, fresh, newLayout, log);     // another layout: the client's floor must change

        if (fresh.Map != null && fresh.Members.Any(c => Game.GetPlane(c.RemoteUniqueIdentifier, out _, out _, out bool planeAlive, out _) && planeAlive))
        {
            foreach (NetConnection member in Connected(fresh))
            {
                if (!Game.GetPlane(member.RemoteUniqueIdentifier, out _, out _, out bool alive, out _) || !alive) continue;
                SpawnPoint(member, out float x, out float y, out float rotation);
                WorldObjects.SendTeleport(fresh.Server, member, x, y, rotation, 0.2f);
            }
            StartDungeon(fresh, now, log);
        }
    }

}
