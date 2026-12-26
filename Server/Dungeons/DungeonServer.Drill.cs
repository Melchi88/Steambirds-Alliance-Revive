using Lidgren.Network;

// The Dig: the tunneling drill (docs/the-dig.md, phase 1).
//
// The drill is a unit of the map with "behavior": "drill" (Enemies.Think.cs and Enemies.Flight.cs fly it at its top speed to the point this file gives
// it, or holds it still). The route it follows is the type's "route" (the path in the map's "routes"). Every tick this file:
//   - waits until a pilot is close to it (and a few seconds have passed), then starts it;
//   - stops it in front of a closed gate on the route. A gate that falls together is waited out until it opens.
//     A gate that breaks apart (the stone walls) stops the drill only while a rock is still on the route. The drill
//     chews an area in front of the head: the middle rock takes the full dig, the side rocks take a little, and once
//     the middle is gone the drill drives through and finishes the side rocks as it passes. The next wall is a row
//     further on, so it is not in that area. A piece still lasts drillDigSeconds divided by 8 at full dig;
//   - stops it while the boss or miniboss of a room that wakes with "drill" is alive (the milestones);
//   - wakes the rooms with "wakes": "drill" when the drill comes into their area;
//   - stops it at the end of the route.
//   - a repair drone (a type whose "target" is the drill) stays put until a pilot comes within drillHealCallRadius,
//     then flies up to the drill and shoots it. The shots are what heal it. Each point restored costs the drone health,
//     so it dies when that health is spent. When the drill is full, the drone flies to the start of the route and vanishes;
//   - when it dies, the mission is lost: the death unit appears, and the players go back to the Nexus after 18 seconds.
// What hurts it is in the map and the AI files: a type that "attacks" the drill and its "targetDamage" (Enemies.Target.cs).
// Settings are numbers in the map's "values": drillDigSeconds (30), drillStartRadius (24, world units), drillStartDelay (5, seconds),
// drillHealPerSecond (25) while its shots are hitting, drillHealCallRadius (4, the green circle detectionZoneFriendly_1),
// drillHealRadius (the closest it may stand; it stops farther out, just inside the gun, so it does not ram the hull), drillHealCost (1 drone health per point restored).
// Reconstruction: the original drill speed, dig time and stops are not in the game data; the speed is the unit's speed in the
// game's config (1 unit per second), the rest are the numbers above.
public static partial class DungeonServer
{
    private const float DrillArrival = 2.5f;         // how close to a waypoint counts as being there (world units)
    private const float DrillGateGap = 4f;           // the drill stops this far before a closed gate
    private const float DrillNose = 1.7f;            // how far the head reaches in front of the unit's center
    private const float DrillBlockHalf = 1.6f;       // a rock this close to the route, across it, stops the drill
    private const float DrillDefaultHeadReach = 6f;  // from the nose; every rock inside takes the same damage
    private const float DrillDefaultSameWall = 3.2f; // along the route; the next wall sits about 3 ahead
    private const float DrillDigDamageScale = 8f;    // times the old rate, which emptied one piece in drillDigSeconds
    private const float DrillDefaultDigSeconds = 30f;
    private const float DrillDefaultStartRadius = 24f;
    private const float DrillDefaultStartDelay = 5f;
    private const float DrillDefaultHealPerSecond = 25f;
    // detectionZoneFriendly_1, the smaller green circle (the effect picture reaches about 4 world units).
    private const float DrillAuraRadius = 4f;
    private const float DrillDefaultHealRadius = DrillAuraRadius;
    private const float DrillDefaultHealCallRadius = DrillAuraRadius;
    private const double DrillFailDelay = 18.0;

    private sealed class DrillState
    {
        public int Id;
        public string Type = "";
        public List<(float X, float Y)> Route = new List<(float X, float Y)>();
        public float[] Cum = Array.Empty<float>();   // distance along the route to each waypoint
        public int Index;                            // the waypoint it is flying to
        public bool Started;
        public bool Arrived;
        public bool Dead;
        public bool Failed;                          // the mission-lost message and the return home already happened
        public float LastFraction = 1f;
        public bool ToldAttack;
        public bool ToldHalf;
        public bool Healing;
        public bool ToldBehind;                      // said once that the drill waits behind a unit it follows
        public readonly HashSet<int> CalledDrones = new HashSet<int>();
        public float LastX;
        public float LastY;
        public string State = "";                    // what it is doing now (for the log and the chat)
        public double LastTick = -1;
        public readonly Dictionary<GateState, float> GateAlong = new Dictionary<GateState, float>();
    }

    // "name" is the key in the map's values. "previous" is the older key, still read so a map saved before the rename works.
    private static float DrillValue(Session s, string name, string previous, float fallback)
    {
        if (s.Data?.File.Values == null) return fallback;
        if (s.Data.File.Values.TryGetValue(name, out float value) && value > 0f) return value;
        if (previous.Length > 0 && s.Data.File.Values.TryGetValue(previous, out float older) && older > 0f) return older;
        return fallback;
    }

    // Makes the drill at the point "drill" of the map (the start of its route when the map has no such point).
    private static void SpawnDrill(Session s, double now, Action<string, string> log)
    {
        if (s.Data == null || s.Map == null) return;
        string typeName = "";
        Enemies.EnemyType? type = null;
        foreach (KeyValuePair<string, Enemies.EnemyType> pair in s.Data.Types)
        {
            if (!string.Equals(Enemies.TypeFlight(pair.Value), "drill", StringComparison.OrdinalIgnoreCase)) continue;
            typeName = pair.Key;
            type = pair.Value;
            break;
        }
        if (type == null) return;
        if (type.RoutePoints is not { Count: > 1 } route)
        {
            log("DUNGEON", "[dungeon] drill: the type '" + typeName + "' has no route with 2 points or more: no drill");
            return;
        }

        float x;
        float y;
        float rot = float.NaN;
        if (s.Map.Points.TryGetValue("drill", out Maps.Point point))
        {
            point.World(out x, out y);
            rot = point.Rotation;
        }
        else
        {
            x = route[0].X;
            y = route[0].Y;
        }
        int id = Enemies.CreateFromScript(s.Server, s.Connection, Role, s.Data.Key(typeName), x, y, rot, "drill", null, null, now, log);
        if (id == 0)
        {
            log("DUNGEON", "[dungeon] drill: the unit '" + typeName + "' could not be created");
            return;
        }

        var drill = new DrillState { Id = id, Type = typeName, Route = route.ToList() };
        drill.Cum = new float[route.Count];
        for (int i = 1; i < route.Count; i++)
            drill.Cum[i] = drill.Cum[i - 1] + Distance(route[i - 1].X, route[i - 1].Y, route[i].X, route[i].Y);
        s.Drill = drill;
        log("DUNGEON", "[dungeon] drill '" + typeName + "' (" + id + ") at (" + Maps.Num(x) + ", " + Maps.Num(y) + "), route of " +
            route.Count + " points, " + Maps.Num(drill.Cum[^1]) + " units");
    }

    private static float Distance(float x0, float y0, float x1, float y1)
    {
        float dx = x1 - x0;
        float dy = y1 - y0;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    // How far along the route the nearest point to (x, y) is.
    private static float RouteAlong(DrillState d, float x, float y)
    {
        float best = float.MaxValue;
        float along = 0f;
        for (int i = 0; i + 1 < d.Route.Count; i++)
        {
            (float ax, float ay) = d.Route[i];
            (float bx, float by) = d.Route[i + 1];
            float sx = bx - ax;
            float sy = by - ay;
            float len2 = sx * sx + sy * sy;
            float t = len2 > 0.0001f ? Math.Clamp(((x - ax) * sx + (y - ay) * sy) / len2, 0f, 1f) : 0f;
            float d2 = Distance(x, y, ax + sx * t, ay + sy * t);
            if (d2 >= best) continue;
            best = d2;
            along = d.Cum[i] + t * MathF.Sqrt(len2);
        }
        return along;
    }

    private static float GateAlongRoute(Session s, DrillState d, GateState gate)
    {
        if (d.GateAlong.TryGetValue(gate, out float known)) return known;
        float x = 0f;
        float y = 0f;
        foreach ((float px, float py, _) in gate.Pieces)
        {
            x += px;
            y += py;
        }
        float along = gate.Pieces.Count > 0 ? RouteAlong(d, x / gate.Pieces.Count, y / gate.Pieces.Count) : float.MaxValue;
        d.GateAlong[gate] = along;
        return along;
    }

    private static void UpdateDrill(Session s, double now, Action<string, string> log)
    {
        DrillState? d = s.Drill;
        if (d == null || d.Dead) return;
        float dt = d.LastTick < 0 ? 0f : (float)Math.Min(0.5, now - d.LastTick);
        d.LastTick = now;

        if (!Enemies.GetPosition(s.Connection, d.Id, out float x, out float y))
        {
            d.Dead = true;
            FailDrill(s, d, now, log);
            return;
        }
        d.LastX = x;
        d.LastY = y;
        if (Enemies.GetHealth(s.Connection, d.Id, out float fraction))
        {
            if (fraction < d.LastFraction - 0.01f)
            {
                if (!d.ToldAttack)
                {
                    d.ToldAttack = true;
                    Bark(s, d.Id, d.Type, "underAttack");
                }
                if (fraction <= 0.5f && !d.ToldHalf)
                {
                    d.ToldHalf = true;
                    Bark(s, d.Id, d.Type, "damage");
                }
            }
            d.LastFraction = fraction;
        }

        // Waypoints: the next one once it is close to this one; the last one is the end.
        while (d.Index < d.Route.Count - 1 && Distance(x, y, d.Route[d.Index].X, d.Route[d.Index].Y) < DrillArrival) d.Index++;
        if (d.Index == d.Route.Count - 1 && Distance(x, y, d.Route[d.Index].X, d.Route[d.Index].Y) < DrillArrival) d.Arrived = true;
        float along = d.Cum[d.Index] - Distance(x, y, d.Route[d.Index].X, d.Route[d.Index].Y);

        WakeDrillRooms(s, x, y, now, log);

        string hold = "";
        string message = "";
        if (d.Arrived)
        {
            hold = "arrived";
            message = "The drill reached the end of the tunnel.";
            if (d.State != "arrived") Bark(s, d.Id, d.Type, "end");
        }
        else if (!d.Started)
        {
            float radius = DrillValue(s, "drillDistanceBeforeItStarts", "drillStartRadius", DrillDefaultStartRadius);
            float delay = DrillValue(s, "drillSecondsBeforeItStarts", "drillStartDelay", DrillDefaultStartDelay);
            bool pilot = false;
            foreach (NetConnection member in s.Members.ToList())
            {
                if (Game.GetPlane(member.RemoteUniqueIdentifier, out float px, out float py, out bool alive, out _) && alive &&
                    Distance(x, y, px, py) <= radius) pilot = true;
            }
            if (pilot && now - s.StartedAt >= delay)
            {
                d.Started = true;
                log("DUNGEON", "[dungeon] drill: started");
                Chat(s, "The drill is moving. Keep it safe!");
            }
            else
            {
                hold = "waiting";
            }
        }

        if (hold.Length == 0)
        {
            // A boss or miniboss of a room the drill woke: it does not move until the room is clear (the milestones). Not for
            // a boss the drill follows ("drillFollowDistance").
            RoomState? fight = s.Rooms.FirstOrDefault(r => r.Awake && !r.Cleared && (r.Encounter.Boss || r.Encounter.Miniboss) &&
                string.Equals((r.Encounter.Wakes ?? "").Trim(), "drill", StringComparison.OrdinalIgnoreCase) && !HasFollowedUnit(s, r));
            if (fight != null)
            {
                hold = "fight:" + fight.Name;
                message = "The drill stops: defeat the " + (fight.Encounter.Boss ? "boss" : "miniboss") + "!";
            }
        }

        if (hold.Length == 0 && UnitInTheWay(s, d, along) is string ahead)
        {
            hold = "behind:" + ahead;
            if (!d.ToldBehind) message = "The drill waits behind the " + ahead + ". Defeat it!";
            d.ToldBehind = true;
        }

        GateState? wall = null;
        if (hold.Length == 0)
        {
            float nearest = float.MaxValue;
            foreach (GateState gate in s.Gates)
            {
                if (!GateStopsDrill(s, d, gate, x, y, along)) continue;
                float gap = GateAlongRoute(s, d, gate) - along;
                if (gap >= nearest) continue;
                nearest = gap;
                wall = gate;
            }
            if (wall != null)
            {
                bool dig = wall.Def.Damageable || wall.Unlocked;
                hold = "gate:" + wall.Def.Name;
                message = dig ? "The drill is digging through the " + wall.Def.Name + "." : "The drill waits at the " + wall.Def.Name + ".";
            }
        }

        // Chew the row in front, including while the drill is driving through after the middle rock is gone.
        if (d.Started && !d.Arrived && (hold.Length == 0 || hold.StartsWith("gate:", StringComparison.Ordinal)))
            DigAround(s, d, x, y, along, dt, now, log);

        (float tx, float ty) = d.Route[d.Index];
        Enemies.SetDrillTarget(s.Connection, d.Id, tx, ty, hold.Length > 0);
        RepairDrill(s, d, x, y, dt, now, log);
        SetDrillState(s, d, hold.Length > 0 ? hold : "moving", message, log);
    }

    // A room the map places such a unit in never holds the drill, before or after that unit dies.
    private static bool HasFollowedUnit(Session s, RoomState room) =>
        room.Encounter.Enemies?.Any(placed => FollowDistance(s, placed.Type) > 0f) == true;

    private static float FollowDistance(Session s, string type) =>
        Enemies.GetEnemyType(s.Data!.Key(type))?.DrillFollowDistance ?? 0f;

    // The name of a unit the drill follows that is too close ahead of it, or null. A moving drill only stops a little
    // closer than the distance it starts again at, so it does not stutter behind a unit that goes at its speed.
    private static string? UnitInTheWay(Session s, DrillState d, float along)
    {
        if (s.Data == null) return null;
        bool waiting = d.State.StartsWith("behind:", StringComparison.Ordinal);
        foreach (Tracked t in s.Units.Values)
        {
            if (t.Gone) continue;
            float follow = FollowDistance(s, t.Type);
            if (follow <= 0f || Enemies.IsAsleep(s.Connection, t.Id)) continue;
            if (!Enemies.GetPosition(s.Connection, t.Id, out float x, out float y)) continue;
            float gap = RouteAlong(d, x, y) - along;
            if (gap > 0f && gap < (waiting ? follow : follow - 1f)) return Enemies.GetEnemyType(s.Data.Key(t.Type))!.Name;
        }
        return null;
    }

    // A type whose "target" is the drill stays where it was placed until a pilot enters its green circle
    // (drillHealCallRadius). Then it flies to a point beside the drill and shoots it: the shots are the heal
    // (the gun deals no damage, so the server restores the health). Each point restored costs the drone health,
    // so it dies when spent. When the drill is already full, the drone flies to the start of the route and vanishes.
    private static void RepairDrill(Session s, DrillState d, float x, float y, float dt, double now, Action<string, string> log)
    {
        if (s.Data == null || dt <= 0f || d.Dead || d.Route.Count == 0) return;
        float call = DrillValue(s, "drillGreenCircleOnTheDrone", "drillHealCallRadius", DrillDefaultHealCallRadius);
        float rate = DrillValue(s, "drillHealthRestoredEachSecond", "drillHealPerSecond", DrillDefaultHealPerSecond);
        float cost = DrillValue(s, "drillDroneHealthSpentPerHealPoint", "drillHealCost", 1f);
        float asked = DrillValue(s, "drillGreenCircleOnTheDrill", "drillHealRadius", DrillDefaultHealRadius);
        bool drillFull = Enemies.GetHealthPoints(s.Connection, d.Id, out float drillHp, out float drillMax) && drillHp >= drillMax - 0.5f;
        bool wasHealing = d.Healing;
        bool healed = false;
        int healer = 0;
        string healerType = "";
        foreach (Tracked t in s.Units.Values)
        {
            if (t.Gone) continue;
            if (!string.Equals(s.Data.ExtrasOf(t.Type).Target, d.Type, StringComparison.OrdinalIgnoreCase)) continue;
            if (!Enemies.GetPosition(s.Connection, t.Id, out float dx, out float dy)) continue;

            if (!d.CalledDrones.Contains(t.Id))
            {
                if (!PilotNear(s, dx, dy, call))
                {
                    // The room waking up would send it after the pilot. It waits until someone flies up to it.
                    Enemies.SetDestination(s.Connection, t.Id, dx, dy, false);
                    Enemies.SetAsleep(s.Connection, t.Id, true, 0f);
                    continue;
                }
                d.CalledDrones.Add(t.Id);
                Enemies.WakeUnit(s.Connection, t.Id, now);
                if (!drillFull) log("DUNGEON", "[dungeon] drill: repair drone " + t.Id + " is going to the drill");
            }

            if (drillFull || Enemies.IsDeparting(s.Connection, t.Id))
            {
                Enemies.SetShotHeal(s.Connection, t.Id, 0f, 0f);
                if (!Enemies.IsDeparting(s.Connection, t.Id))
                {
                    Enemies.DepartToward(s.Connection, t.Id, d.Route[0].X, d.Route[0].Y);
                    log("DUNGEON", "[dungeon] drill: repair drone " + t.Id + " is flying to the start of the route");
                }
                continue;
            }

            // Stop just inside the gun's reach, on the side the drone is already on, and shoot. A closer stop
            // (the green circle is about 4) puts the drone inside the drill's hull, so it rams the ship instead
            // of firing at it. The circle is still the closest it may stand when the gun reaches farther.
            float reach = Enemies.MountRange(s.Connection, t.Id, 0);
            float outer = Math.Max(2f, reach - 1.5f);
            float stand = Math.Min(Math.Max(asked, outer), Math.Max(2f, reach - 0.5f));
            float ox = dx - x;
            float oy = dy - y;
            float away = MathF.Sqrt(ox * ox + oy * oy);
            float sx = x + stand;
            float sy = y;
            if (away > 0.05f)
            {
                sx = x + ox / away * stand;
                sy = y + oy / away * stand;
            }
            Enemies.SetShotHeal(s.Connection, t.Id, rate, cost);
            Enemies.WakeUnit(s.Connection, t.Id, now);
            Enemies.SetDestination(s.Connection, t.Id, sx, sy, true);
            if (!Enemies.HealedSince(s.Connection, t.Id, now - 0.6)) continue;
            healed = true;
            if (healer == 0)
            {
                healer = t.Id;
                healerType = t.Type;
            }
        }
        // The health cross over them is an emote of their AI files (condition "recentlyHealed").
        if (healed && !wasHealing)
        {
            Bark(s, healer, healerType, "heal");
            Bark(s, d.Id, d.Type, "heal");
            log("DUNGEON", "[dungeon] drill: repair drones are shooting it");
        }
        d.Healing = healed;
    }

    private static bool PilotNear(Session s, float x, float y, float radius)
    {
        foreach (NetConnection member in s.Members.ToList())
        {
            if (Game.GetPlane(member.RemoteUniqueIdentifier, out float px, out float py, out bool alive, out _) && alive &&
                Distance(x, y, px, py) <= radius) return true;
        }
        return false;
    }

    // The drill is gone: death unit, the mission is lost, and the players go home. The loot from here on is not awarded
    // because the run never completes.
    private static void FailDrill(Session s, DrillState d, double now, Action<string, string> log)
    {
        if (d.Failed) return;
        d.Failed = true;
        SetDrillState(s, d, "destroyed", "The drill was destroyed. The mission is lost.", log);

        int wreck = 0;
        string death = s.Data?.ExtrasOf(d.Type).OnDeath ?? "";
        if (death.Length > 0 && s.Data != null && s.Data.HasType(death))
        {
            wreck = Enemies.CreateFromScript(s.Server, s.Connection, Role, s.Data.Key(death), d.LastX, d.LastY, float.NaN,
                "drill", null, null, now, log);
            if (wreck != 0) Enemies.StartDeathSequence(s.Connection, wreck, now);
        }
        Bark(s, wreck != 0 ? wreck : d.Id, d.Type, "onDeath");
        if (wreck != 0)
        {
            int gone = wreck;
            Schedule(s, now + WreckSeconds, "drill wreck", time => Enemies.RemoveUnit(s.Connection, gone, true, time));
        }

        if (s.Finished || s.Left) return;
        Schedule(s, now + DrillFailDelay, "drill destroyed", _ =>
            LeaveToNexus(s, "the drill was destroyed", false));
    }

    // A closed gate stops the drill. One that falls together stops until it opens. One that breaks apart stops only
    // while a rock is still on the route, so the side rocks do not hold it after the middle is gone.
    private static bool GateStopsDrill(Session s, DrillState d, GateState gate, float x, float y, float along)
    {
        if (gate.Open) return false;
        float gap = GateAlongRoute(s, d, gate) - along;
        if (gap < -2f || gap > DrillGateGap) return false;
        if (!gate.Def.BreakApart) return true;
        foreach ((float px, float py, int id) in gate.Pieces)
        {
            if (id == 0 || !Enemies.IsAlive(s.Connection, id)) continue;
            if (RockOnRoute(d, x, y, px, py)) return true;
        }
        return false;
    }

    // The rock is in front of the drill and close to the center of the route (the middle of a 3-wide wall; the side
    // rocks sit about 3 units out).
    private static bool RockOnRoute(DrillState d, float x, float y, float px, float py)
    {
        if (!HeadForward(d, x, y, out float fx, out float fy)) return false;
        float ox = px - x;
        float oy = py - y;
        float forward = ox * fx + oy * fy;
        float lateral = ox * fy - oy * fx;
        return forward > -0.4f && forward < DrillGateGap + 1f && MathF.Abs(lateral) <= DrillBlockHalf;
    }

    // Every rock inside the head's reach takes the same damage. The rock in front is simply reached first, so it
    // breaks first. A rock a little further along the tunnel (the next block, once the drill is in the gap) is included.
    // A rock of a wall beyond drillSameWallDistance is left alone.
    private static void DigAround(Session s, DrillState d, float x, float y, float along, float dt, double now, Action<string, string> log)
    {
        if (dt <= 0f || !HeadForward(d, x, y, out float fx, out float fy)) return;
        float reach = DrillValue(s, "drillHeadReach", "", DrillDefaultHeadReach);
        float band = DrillValue(s, "drillSameWallDistance", "", DrillDefaultSameWall);
        float nearest = float.MaxValue;
        foreach (GateState gate in s.Gates)
        {
            if (gate.Open || (!gate.Def.Damageable && !gate.Unlocked)) continue;
            foreach ((float px, float py, int id) in gate.Pieces)
            {
                if (id == 0 || !Enemies.IsAlive(s.Connection, id)) continue;
                float ahead = RouteAlong(d, px, py) - along;
                if (ahead < -reach || ahead > reach + 2f) continue;
                if (ahead < nearest) nearest = ahead;
            }
        }
        if (nearest == float.MaxValue) return;

        float seconds = DrillValue(s, "drillSecondsToBreakOneRock", "drillDigSeconds", DrillDefaultDigSeconds);
        float full = DrillDigDamageScale / Math.Max(0.05f, seconds);
        float noseX = x + fx * DrillNose;
        float noseY = y + fy * DrillNose;
        foreach (GateState gate in s.Gates)
        {
            if (gate.Open || (!gate.Def.Damageable && !gate.Unlocked)) continue;
            foreach ((float px, float py, int id) in gate.Pieces)
            {
                if (id == 0 || !Enemies.IsAlive(s.Connection, id)) continue;
                float ahead = RouteAlong(d, px, py) - along;
                if (MathF.Abs(ahead - nearest) > band) continue;
                if (Distance(noseX, noseY, px, py) > reach) continue;
                if (!Enemies.GetHealthPoints(s.Connection, id, out _, out float max) || max <= 0f) continue;
                Enemies.TakeDamage(s.Connection, id, max * full * dt, now, log);
            }
        }
    }

    // Unit vector from the drill toward the waypoint it is flying to (the way the head points while it digs).
    private static bool HeadForward(DrillState d, float x, float y, out float fx, out float fy)
    {
        fx = 0f;
        fy = 1f;
        if (d.Route.Count == 0) return false;
        int index = Math.Clamp(d.Index, 0, d.Route.Count - 1);
        float dx = d.Route[index].X - x;
        float dy = d.Route[index].Y - y;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 0.05f && index > 0)
        {
            dx = x - d.Route[index - 1].X;
            dy = y - d.Route[index - 1].Y;
            len = MathF.Sqrt(dx * dx + dy * dy);
        }
        if (len < 0.001f) return false;
        fx = dx / len;
        fy = dy / len;
        return true;
    }

    // Rooms with "wakes": "drill" come up when the drill is inside their area.
    private static void WakeDrillRooms(Session s, float x, float y, double now, Action<string, string> log)
    {
        Ground.ToGrid(x, y, out float a, out float b);
        foreach (RoomState room in s.Rooms)
        {
            if (room.Awake || !string.Equals((room.Encounter.Wakes ?? "").Trim(), "drill", StringComparison.OrdinalIgnoreCase)) continue;
            if (DistanceToArea(room.Area, a, b) > 0f) continue;
            if (!room.Spawned) SpawnRoom(s, room, now, log);
            WakeRoom(s, room, now, log);
        }
    }

    private static void SetDrillState(Session s, DrillState d, string state, string message, Action<string, string> log)
    {
        if (state == d.State) return;
        d.State = state;
        log("DUNGEON", "[dungeon] drill: " + state);
        if (message.Length > 0) Chat(s, message);
    }
}
