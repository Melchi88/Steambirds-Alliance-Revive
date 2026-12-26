using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SteambirdsShared;

namespace SteambirdsProcedural;

// Builds the layout of a procedural dungeon from the rooms of its folder. Same seed + same folder + same settings = the same
// layout. The steps:
//   1. the plan of types: start, common rooms and minibosses (spread out), boss;
//   2. the main route, room after room, with backtracking: each next room hangs on a free door of the one before. Rooms touch
//      when they fit that way and take the shortest corridor when they do not; now and then (corridors.chance) a connection
//      takes a corridor of 1 tile although it could touch. With corridors.oneTile every connection of the route and of the
//      branches is a corridor of exactly 1 tile (rooms never touch; a door that cannot be joined that way is not used).
//      With a `direction` the route is steered that way: it prefers the
//      doors that face it and the rooms that go on that way;
//      The start room has one exit only: the route leaves through one of its doors and nothing else (no branch, no loop) uses
//      the others, so they stay walls;
//   3. the branches: first the trophy room behind the boss (required: the biggest trophy room of the folder, the last room of
//      the dungeon, reached through the boss only), then the loot rooms, and they are required (a route that cannot carry them is thrown away and made again;
//      a branch of the loot room alone is the last resort), then trophy rooms and plain dead ends. A route room may carry
//      several branches (generator.branches.perRoom), one on each side for instance;
//   4. the gates: which rooms get a gate at their entrance (doors.gates, doors[].gate), decided here so the loops can respect it;
//   5. the loops: free doors of different rooms that touch and line up open by themselves (not when corridors.oneTile is on), then 0..N more with a corridor of
//      up to loops.maxTiles. A loop never shortens the way from the start to the boss and never joins a gated boss, miniboss or
//      trophy room (it may pierce the gate of any other room); the corridor of a loop never has a gate;
//   6. the whole floor is drawn and checked cell by cell (LayoutVerifier).
public sealed class DungeonGenerator
{
    private readonly ProceduralFolder folder;
    private readonly GeneratorSettings g;
    private readonly DoorSettings doors;
    private readonly ConnectorLimits connectorLimits;
    private readonly ConnectorLimits loopLimits;

    public DungeonGenerator(ProceduralFolder folder)
    {
        this.folder = folder;
        g = folder.Settings.Generator;
        doors = folder.Settings.Doors;
        connectorLimits = folder.Settings.ToConnectorLimits();
        loopLimits = folder.Settings.ToLoopLimits();
    }

    // seed 0 = pick one (it is in the report, so the layout can be repeated).
    public GeneratorResult Generate(ulong seed)
    {
        if (seed == 0) seed = (ulong)Random.Shared.NextInt64(1, long.MaxValue);
        var report = new GeneratorReport { Seed = seed };
        var watch = Stopwatch.StartNew();

        List<string> problems = folder.Check();
        if (problems.Count > 0) return Fail(report, watch, Msg.F("the folder cannot generate: {0}", string.Join("; ", problems)));

        var rng = new ProceduralRng(seed);
        Side? heading = PickHeading(rng);
        report.Direction = heading.HasValue ? RouteDirections.Name(heading.Value) : "";
        string lastWhy = "";
        for (int restart = 0; restart <= g.MaxRestarts; restart++)
        {
            report.Restarts = restart;
            report.Warnings.Clear();
            var run = new Run(rng, report, watch) { Heading = heading };
            if (BuildRoute(run))
            {
                if (PlaceBranches(run, out string why))
                {
                    run.Gated = DecideGates(run);
                    PlaceLoops(run);
                    return Finish(run, watch);
                }
                lastWhy = why;
            }
            if (run.Aborted) return Fail(report, watch, Msg.F("no layout within {0} trials and {1} ms", g.MaxTrials, g.MaxMillis));
        }
        if (lastWhy.Length > 0) return Fail(report, watch, Msg.F("no layout after {0} tries: {1}", (g.MaxRestarts + 1), lastWhy));
        return Fail(report, watch, Msg.F("no layout after {0} tries (the rooms do not fit together within {1} tiles)", (g.MaxRestarts + 1), g.MaxExtentTiles));
    }

    // The side the route is steered towards: fixed by the settings, or picked by the seed. null = not steered.
    private Side? PickHeading(ProceduralRng rng)
    {
        if (g.DirectionStrength <= 0) return null;
        if (g.Direction == RouteDirection.Random) return (Side)rng.NextInt(4);
        return RouteDirections.TrySide(g.Direction, out Side side) ? side : null;
    }

    private static GeneratorResult Fail(GeneratorReport report, Stopwatch watch, string why)
    {
        report.Millis = watch.Elapsed.TotalMilliseconds;
        return new GeneratorResult { Report = report, Failure = why };
    }

    // ------------------------------------------------------------------ run state

    private sealed class Run
    {
        public readonly ProceduralRng Rng;
        public readonly GeneratorReport Report;
        public readonly Stopwatch Watch;
        public LayoutBuilder Layout = null!;
        public readonly List<RoomRole> Roles = new List<RoomRole>();
        public bool[] Gated = Array.Empty<bool>();
        public int RouteLength;
        public bool Aborted;
        public Side? Heading;       // the side the route is steered towards, if any

        public Run(ProceduralRng rng, GeneratorReport report, Stopwatch watch)
        {
            Rng = rng;
            Report = report;
            Watch = watch;
        }
    }

    private sealed class Chain
    {
        public bool IsRoute;
        public int BranchAt = -1;
        public List<RoomFile>? Only;     // when set, the rooms of the last step are taken from this list (the trophy room of the boss)
    }

    // One placement tried. False once the budget of the whole generation is gone.
    private bool Spend(Run run)
    {
        run.Report.Trials++;
        if (run.Report.Trials > g.MaxTrials || run.Watch.ElapsedMilliseconds > g.MaxMillis)
        {
            run.Aborted = true;
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ the route

    private List<RoomType> PlanRoute(ProceduralRng rng)
    {
        int commons = rng.NextInt(g.MainPath.Min, g.MainPath.Max);
        int minis = folder.Usable(RoomType.Miniboss) > 0 ? rng.NextInt(g.MiniBosses.Min, g.MiniBosses.Max) : 0;
        int middle = commons + minis;
        minis = Math.Min(minis, Math.Max(0, middle - 1));    // a miniboss never comes right after the start

        var slots = new RoomType[middle];
        for (int i = 0; i < middle; i++) slots[i] = RoomType.Common;
        for (int j = 0; j < minis; j++)
        {
            int lo = Math.Max(1, (int)Math.Floor((double)j * middle / minis));
            int hi = Math.Max(lo, (int)Math.Floor((double)(j + 1) * middle / minis) - 1);
            int pos = rng.NextInt(lo, Math.Min(hi, middle - 1));
            while (pos < middle && slots[pos] == RoomType.Miniboss) pos++;
            if (pos >= middle)
            {
                pos = middle - 1;
                while (pos > 0 && slots[pos] == RoomType.Miniboss) pos--;
            }
            slots[pos] = RoomType.Miniboss;
        }

        var route = new List<RoomType>(slots) { RoomType.Boss };
        return route;
    }

    private bool BuildRoute(Run run)
    {
        List<RoomType> route = PlanRoute(run.Rng);
        run.Layout = new LayoutBuilder(connectorLimits, loopLimits, g.MaxExtentTiles);
        run.Roles.Clear();

        List<RoomFile> starts = run.Rng.WeightedOrder(folder.Rooms(RoomType.Start), r => r.Weight);
        if (starts.Count == 0) return false;
        int rotation = run.Rng.NextInt(4);
        if (run.Heading.HasValue && run.Rng.NextDouble() < g.DirectionStrength)
        {
            // turn the start so that it has a door on the side the route heads for, when some turn gives it one
            Side towards = run.Heading.Value;
            List<int> turns = Enumerable.Range(0, 4).Where(r => starts[0].Rotated(r).Doors.Any(d => d.Side == towards)).ToList();
            if (turns.Count > 0) rotation = turns[run.Rng.NextInt(turns.Count)];
        }
        PlacedRoom start = run.Layout.AddFirst(starts[0], rotation);
        run.Roles.Add(new RoomRole { RoomIndex = 0, Type = RoomType.Start, RouteIndex = 0 });

        if (!PlaceChain(run, new Chain { IsRoute = true }, start, route, 0)) return false;
        run.RouteLength = run.Layout.Rooms.Count;
        return true;
    }

    // Rooms of a type that may be picked now, heaviest first (at random): not turned off, not a unique room already used,
    // and with a second door when the chain goes on through it.
    private List<RoomFile> Candidates(Run run, RoomType type, bool needTwoDoors)
    {
        var pool = folder.Rooms(type).Where(r => r.Weight > 0 && (!needTwoDoors || r.Doors.Count >= 2) &&
            !(r.Unique && run.Layout.Rooms.Any(p => p.Room.Id == r.Id))).ToList();
        // The biggest trophy rooms are kept for the end of the dungeon (the one after the boss): a trophy room of a branch is
        // never of the biggest size unless that is the only size there is.
        if (type == RoomType.Trophy)
        {
            int biggest = BiggestTrophySize();
            List<RoomFile> smaller = pool.Where(r => r.Footprint.Count < biggest).ToList();
            if (smaller.Count > 0) pool = smaller;
        }
        return run.Rng.WeightedOrder(pool, r => r.Weight);
    }

    // Tiles of the biggest usable trophy room of the folder (0 when there is none).
    private int BiggestTrophySize()
    {
        int biggest = 0;
        foreach (RoomFile r in folder.Rooms(RoomType.Trophy))
        {
            if (r.Weight > 0 && r.Footprint.Count > biggest) biggest = r.Footprint.Count;
        }
        return biggest;
    }

    // The rooms that may close the dungeon behind the boss: the trophy rooms of the biggest size, at random by weight.
    private List<RoomFile> FinalTrophyCandidates(Run run)
    {
        int biggest = BiggestTrophySize();
        var pool = folder.Rooms(RoomType.Trophy).Where(r => r.Weight > 0 && r.Footprint.Count == biggest &&
            !(r.Unique && run.Layout.Rooms.Any(p => p.Room.Id == r.Id))).ToList();
        return run.Rng.WeightedOrder(pool, r => r.Weight);
    }

    // How much the route pulls towards its heading: the weight of a choice is exp(Pull * strength * score), so strength 0 is a
    // plain draw and strength 1 almost always takes the best choice.
    private const double Pull = 3.0;

    private double DoorWeight(Run run, Side side)
    {
        (int da, int db) = Sides.Dir(side);
        (int ha, int hb) = Sides.Dir(run.Heading!.Value);
        return Math.Exp(Pull * g.DirectionStrength * (da * ha + db * hb));      // facing the heading +1, across 0, away -1
    }

    // How good an option is for a steered route: how far the new room lies ahead of its parent (in steps of 4 tiles) and whether
    // it has another door facing the heading, so the route can go on that way.
    private double OptionWeight(Run run, PlacedRoom parent, Attachment option, bool last)
    {
        (int ha, int hb) = Sides.Dir(run.Heading!.Value);
        double parentA = parent.Footprint.Average(t => (double)t.A), parentB = parent.Footprint.Average(t => (double)t.B);
        double childA = option.Variant.Footprint.Average(t => (double)t.A) + option.OffA, childB = option.Variant.Footprint.Average(t => (double)t.B) + option.OffB;
        double score = ((childA - parentA) * ha + (childB - parentB) * hb) / 4.0;
        if (!last)
        {
            Side towards = run.Heading!.Value;
            bool forward = false;
            for (int d = 0; d < option.Variant.Doors.Count && !forward; d++)
                forward = d != option.DoorIndex && option.Variant.Doors[d].Side == towards;
            if (forward) score += 1.0;
        }
        return Math.Exp(Pull * g.DirectionStrength * score);
    }

    // Options of a door and a room, in the order to try them: touching first, then the shortest corridors (random inside each
    // length, or the ones that go ahead first when the route is steered); now and then a corridor of 1 tile goes before touching,
    // for variety.
    private List<Attachment> OrderOptions(Run run, PlacedRoom parent, List<Attachment> options, bool steer, bool last)
    {
        ProceduralRng rng = run.Rng;
        bool corridorFirst = options.Any(o => o.Connector.Tiles.Length == 1) && options.Any(o => o.Connector.Tiles.Length == 0) &&
            rng.NextDouble() < g.CorridorChance;
        var ordered = new List<Attachment>();
        foreach (IGrouping<int, Attachment> group in options.GroupBy(o => o.Connector.Tiles.Length)
            .OrderBy(x => corridorFirst && x.Key == 1 ? -1 : x.Key))
        {
            List<Attachment> list = group.ToList();
            if (steer) list = rng.WeightedOrder(list, o => OptionWeight(run, parent, o, last));
            else rng.Shuffle(list);
            ordered.AddRange(list);
        }
        return ordered;
    }

    // Hangs types[i..] one after the other on `from`. False (and everything of this call taken back) when it cannot.
    private bool PlaceChain(Run run, Chain chain, PlacedRoom from, IReadOnlyList<RoomType> types, int i)
    {
        if (i >= types.Count) return true;
        RoomType type = types[i];
        bool last = i == types.Count - 1;
        bool steer = chain.IsRoute && run.Heading.HasValue;
        List<RoomFile> candidates = last && chain.Only != null ? chain.Only : Candidates(run, type, !last);
        List<PlacedDoor> freeDoors = from.Doors.Where(d => d.Available).ToList();
        if (steer) freeDoors = run.Rng.WeightedOrder(freeDoors, d => DoorWeight(run, d.Side));
        else run.Rng.Shuffle(freeDoors);

        int budget = g.AttemptsPerRoom;
        foreach (RoomFile candidate in candidates)
        {
            foreach (PlacedDoor door in freeDoors)
            {
                if (budget-- <= 0) return false;
                if (!Spend(run)) return false;
                List<Attachment> options = run.Layout.Attachments(door, candidate).ToList();
                if (g.OneTile) options.RemoveAll(o => o.Connector.Tiles.Length != 1);
                if (options.Count == 0) continue;

                List<Attachment> ordered = OrderOptions(run, from, options, steer, last);
                for (int t = 0; t < Math.Min(ordered.Count, 4); t++)
                {
                    PlacedRoom placed = run.Layout.Attach(door, ordered[t]);
                    run.Roles.Add(new RoomRole
                    {
                        RoomIndex = placed.Index,
                        Type = type,
                        RouteIndex = chain.IsRoute ? i + 1 : -1,
                        BranchAt = chain.IsRoute ? -1 : chain.BranchAt,
                        BranchStep = chain.IsRoute ? 0 : i + 1,
                        Parent = from.Index
                    });
                    if (PlaceChain(run, chain, placed, types, i + 1)) return true;
                    run.Roles.RemoveAt(run.Roles.Count - 1);
                    run.Layout.Undo();
                    if (run.Aborted) return false;
                }
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ branches

    // False when a loot room cannot be placed (the route is then thrown away) or the time is out; `why` says which.
    private bool PlaceBranches(Run run, out string why)
    {
        why = "";
        int routeLength = run.RouteLength;
        int commons = run.Roles.Count(r => r.RouteIndex > 0 && r.Type == RoomType.Common);
        var carried = new Dictionary<int, int>();    // route room -> branches hanging on it (looked up by key only)
        run.Report.LootPlanned = 0;
        run.Report.LootFallbacks = 0;

        // the trophy room behind the boss: required when the folder has a trophy room (a boss that cannot carry it throws the
        // route away, like a loot room). It is the biggest trophy room of the folder and the last room of the dungeon.
        if (folder.Usable(RoomType.Trophy) > 0)
        {
            int boss = routeLength - 1;
            var chain = new Chain { IsRoute = false, BranchAt = boss, Only = FinalTrophyCandidates(run) };
            if (chain.Only.Count == 0 || !PlaceChain(run, chain, run.Layout.Rooms[boss], new List<RoomType> { RoomType.Trophy }, 0))
            {
                why = run.Aborted ? Msg.T("out of time") : Msg.T("the trophy room behind the boss did not fit");
                return false;
            }
            carried[boss] = 1;
        }

        // loot rooms: required. The branch hangs on a route room inside the window, later rooms and the room before a
        // miniboss first; when nothing there takes it, any other room that can carry it; and when the branch of the wanted
        // length does not fit, the loot room alone.
        if (g.LootRooms.Max > 0 && folder.Usable(RoomType.Loot) > 0)
        {
            int planned = Math.Clamp((int)Math.Round(commons / g.LootPerRooms, MidpointRounding.AwayFromZero), g.LootRooms.Min, g.LootRooms.Max);
            run.Report.LootPlanned = planned;
            for (int k = 0; k < planned; k++)
            {
                int before = run.Rng.NextInt(g.LootBranchLength.Min, g.LootBranchLength.Max);
                if (!TryLoot(run, carried, before, out string reason))
                {
                    why = run.Aborted ? Msg.T("out of time") : Msg.F("loot room {0} of {1} did not fit: {2}", k + 1, planned, reason);
                    return false;
                }
            }
        }

        // other branches: some end in a trophy room (best effort)
        int wanted = run.Rng.NextInt(g.Branches.Min, g.Branches.Max);
        int trophies = folder.Usable(RoomType.Trophy) > 0 ? Math.Min(wanted, run.Rng.NextInt(g.TrophyRooms.Min, g.TrophyRooms.Max)) : 0;
        for (int b = 0; b < wanted && !run.Aborted; b++)
        {
            int length = run.Rng.NextInt(g.BranchLength.Min, g.BranchLength.Max);
            var types = new List<RoomType>();
            bool trophy = b < trophies;
            for (int r = 0; r < length - (trophy ? 1 : 0); r++) types.Add(RoomType.Common);
            if (trophy) types.Add(RoomType.Trophy);
            var anywhere = new List<int>();
            for (int i = 0; i < routeLength; i++) anywhere.Add(i);
            run.Rng.Shuffle(anywhere);
            if (types.Count == 0) continue;
            if (!TryBranch(run, anywhere, carried, types, out string reason))
                run.Report.Warnings.Add(Msg.F("branch {0} of {1}{2} did not fit: {3}", (b + 1), wanted, (trophy ? " " + Msg.T("(trophy)") : ""), reason));
        }
        if (run.Aborted)
        {
            why = Msg.T("out of time");
            return false;
        }
        run.Report.Branches = run.Roles.Count(r => r.BranchStep == 1);
        return true;
    }

    private bool TryLoot(Run run, Dictionary<int, int> carried, int before, out string why)
    {
        List<int> parents = LootParents(run, carried, out int insideWindow);
        for (int p = 0; p < parents.Count; p++)
        {
            int routeIndex = parents[p];
            foreach (int length in before > 0 ? new[] { before, 0 } : new[] { 0 })
            {
                var types = new List<RoomType>();
                for (int b = 0; b < length; b++) types.Add(RoomType.Common);
                types.Add(RoomType.Loot);
                if (PlaceChain(run, new Chain { IsRoute = false, BranchAt = routeIndex }, run.Layout.Rooms[routeIndex], types, 0))
                {
                    carried[routeIndex] = carried.GetValueOrDefault(routeIndex) + 1;
                    if (p >= insideWindow || length != before) run.Report.LootFallbacks++;
                    why = "";
                    return true;
                }
                if (run.Aborted)
                {
                    why = Msg.T("out of time");
                    return false;
                }
            }
        }
        why = parents.Count == 0 ? Msg.T("no route room that can carry a branch has a free door") : Msg.F("no space next to the {0} route rooms that could carry it", parents.Count);
        return false;
    }

    // The route rooms a loot branch may hang on, the likeliest first (a draw without replacement): the ones inside the window,
    // then the others (`insideWindow` is how many come first).
    private List<int> LootParents(Run run, Dictionary<int, int> carried, out int insideWindow)
    {
        int last = run.RouteLength - 1;     // the boss
        int low = Math.Max(1, (int)Math.Ceiling(g.LootWindowFrom * last));
        int high = Math.Min(last - 1, (int)Math.Floor(g.LootWindowTo * last));
        if (high < low)
        {
            low = 1;
            high = Math.Max(1, last - 1);
        }
        var inside = new List<int>();
        var outside = new List<int>();
        for (int i = 1; i <= last - 1; i++)
        {
            if (!CanCarryBranch(run, i, carried)) continue;
            (i >= low && i <= high ? inside : outside).Add(i);
        }
        List<int> ordered = run.Rng.WeightedOrder(inside, i =>
        {
            double late = high == low ? 1.0 : (double)(i - low) / (high - low);
            double weight = 1.0 + g.LootLateBias * late;
            if (i + 1 < run.RouteLength && run.Roles[i + 1].Type == RoomType.Miniboss) weight *= Math.Max(g.LootMinibossBias, 0.0001);
            return weight;
        });
        insideWindow = ordered.Count;
        ordered.AddRange(run.Rng.WeightedOrder(outside, i => 1.0 + g.LootLateBias * i / Math.Max(1, last)));
        return ordered;
    }

    // Hangs a branch on the first of the route rooms in `parents` (in that order) that can still carry one.
    private bool TryBranch(Run run, List<int> parents, Dictionary<int, int> carried, List<RoomType> types, out string why)
    {
        int tries = 0;
        foreach (int routeIndex in parents)
        {
            if (!CanCarryBranch(run, routeIndex, carried)) continue;
            if (tries++ >= g.AttemptsPerRoom) break;
            PlacedRoom parent = run.Layout.Rooms[routeIndex];
            if (PlaceChain(run, new Chain { IsRoute = false, BranchAt = routeIndex }, parent, types, 0))
            {
                carried[routeIndex] = carried.GetValueOrDefault(routeIndex) + 1;
                why = "";
                return true;
            }
            if (run.Aborted)
            {
                why = Msg.T("out of time");
                return false;
            }
        }
        why = tries == 0 ? Msg.T("no route room that can carry a branch has a free door") : Msg.F("no space next to the {0} route rooms tried", tries);
        return false;
    }

    // Branches hang on common rooms (the start has one exit only, and the boss and the minibosses keep to the route), up to
    // branches.perRoom on each, as long as the room still has a free door.
    private bool CanCarryBranch(Run run, int routeIndex, Dictionary<int, int> carried)
    {
        RoomType type = run.Roles[routeIndex].Type;
        return type == RoomType.Common && carried.GetValueOrDefault(routeIndex) < g.BranchesPerRoom &&
            run.Layout.Rooms[routeIndex].Doors.Any(d => d.Available);
    }

    // ------------------------------------------------------------------ gates

    // Which rooms get a gate at their entrance. The door of the room may force it ("lock") or forbid it ("none"); otherwise
    // the mode of doors.gates decides, and a loot room is always gated when doors.lootGate is on.
    private bool[] DecideGates(Run run)
    {
        var gated = new bool[run.Layout.Rooms.Count];
        foreach (PlacedConnection c in run.Layout.Connections)
        {
            if (c.IsLoop) continue;
            int room = c.To.Owner.Index;
            RoomType type = run.Roles[room].Type;
            string rule = c.To.Door.Gate;
            bool gate;
            if (rule == "lock") gate = true;
            else if (rule == "none") gate = false;
            else
            {
                bool important = type == RoomType.Boss || type == RoomType.Miniboss;
                switch (doors.Mode)
                {
                    case GateMode.None: gate = false; break;
                    case GateMode.Bosses: gate = important; break;
                    case GateMode.Random: gate = important || run.Rng.NextDouble() < doors.Density; break;
                    default: gate = true; break;
                }
                if (!gate && type == RoomType.Loot && doors.LootGate) gate = true;
            }
            gated[room] = gate;
        }
        return gated;
    }

    // ------------------------------------------------------------------ loops

    private void PlaceLoops(Run run)
    {
        LayoutBuilder layout = run.Layout;

        // Free doors that touch and line up open by themselves. OneTile keeps a corridor between every pair, so those doors stay shut.
        if (g.TouchingLoops && !g.OneTile)
        {
            for (int i = 0; i < layout.Rooms.Count; i++)
            {
                for (int j = i + 1; j < layout.Rooms.Count; j++)
                {
                    foreach (PlacedDoor a in layout.Rooms[i].Doors)
                    {
                        if (!a.Available) continue;
                        (int dx, int dy) = Sides.Dir(a.Side);
                        foreach (PlacedDoor b in layout.Rooms[j].Doors)
                        {
                            if (!b.Available || b.Side != Sides.Opposite(a.Side) || b.Boundary != (a.Boundary.A + dx, a.Boundary.B + dy)) continue;
                            if (!LoopAllowed(run, a, b)) continue;
                            Connector? touching = layout.LoopConnectors(a, b).FirstOrDefault(c => c.Shape == ConnectorShape.Touching);
                            if (touching == null) continue;
                            layout.ConnectLoop(a, b, touching);
                            run.Report.LoopsTouching++;
                        }
                    }
                }
            }
        }

        // Then a few more with a corridor: each planned loop is made with the chance ReconnectChance.
        int target = run.Rng.NextInt(g.Loops.Min, g.Loops.Max);
        for (int n = 0; n < target; n++)
        {
            if (run.Rng.NextDouble() >= g.ReconnectChance) continue;
            var options = new List<(PlacedDoor A, PlacedDoor B, Connector C)>();
            for (int i = 0; i < layout.Rooms.Count; i++)
            {
                for (int j = i + 1; j < layout.Rooms.Count; j++)
                {
                    foreach (PlacedDoor a in layout.Rooms[i].Doors.Where(d => d.Available))
                    {
                        foreach (PlacedDoor b in layout.Rooms[j].Doors.Where(d => d.Available))
                        {
                            foreach (Connector c in layout.LoopConnectors(a, b))
                            {
                                if (c.Tiles.Length > 0) options.Add((a, b, c));
                            }
                        }
                    }
                }
            }
            run.Rng.Shuffle(options);
            foreach ((PlacedDoor a, PlacedDoor b, Connector c) in options)
            {
                if (!LoopAllowed(run, a, b)) continue;
                layout.ConnectLoop(a, b, c);
                run.Report.LoopsCorridor++;
                break;
            }
        }
    }

    // A loop may not join the start (one exit only), the trophy room behind the boss (it is reached through the boss), a boss,
    // miniboss or trophy room that is gated, may not join rooms that are already joined, and may not shorten the way from the
    // start to the boss. It may pierce the gate of any other room.
    private static bool LoopAllowed(Run run, PlacedDoor a, PlacedDoor b)
    {
        if (IsSealed(run, a.Owner.Index) || IsSealed(run, b.Owner.Index)) return false;
        if (IsProtected(run, a.Owner.Index) || IsProtected(run, b.Owner.Index)) return false;
        if (run.Layout.Connections.Any(c => (c.From.Owner == a.Owner && c.To.Owner == b.Owner) || (c.From.Owner == b.Owner && c.To.Owner == a.Owner))) return false;
        return RouteDistance(run, a.Owner.Index, b.Owner.Index) >= RouteDistance(run, -1, -1);
    }

    // Rooms that keep the one door they were reached through: the start, and the trophy room behind the boss.
    private static bool IsSealed(Run run, int room)
    {
        RoomRole role = run.Roles[room];
        return role.Type == RoomType.Start || (role.Type == RoomType.Trophy && role.RouteIndex < 0 && role.BranchAt == run.RouteLength - 1);
    }

    private static bool IsProtected(Run run, int room)
    {
        RoomType type = run.Roles[room].Type;
        return (type == RoomType.Boss || type == RoomType.Miniboss || type == RoomType.Trophy) && run.Gated[room];
    }

    // Rooms from the start to the boss along the connections (with one more connection between two rooms, when given).
    private static int RouteDistance(Run run, int extraA, int extraB)
    {
        int count = run.Layout.Rooms.Count;
        var neighbours = new List<int>[count];
        for (int i = 0; i < count; i++) neighbours[i] = new List<int>();
        foreach (PlacedConnection c in run.Layout.Connections)
        {
            neighbours[c.From.Owner.Index].Add(c.To.Owner.Index);
            neighbours[c.To.Owner.Index].Add(c.From.Owner.Index);
        }
        if (extraA >= 0)
        {
            neighbours[extraA].Add(extraB);
            neighbours[extraB].Add(extraA);
        }
        var distance = new int[count];
        for (int i = 0; i < count; i++) distance[i] = -1;
        var queue = new Queue<int>();
        queue.Enqueue(0);
        distance[0] = 0;
        int boss = run.RouteLength - 1;
        while (queue.Count > 0)
        {
            int room = queue.Dequeue();
            if (room == boss) return distance[room];
            foreach (int next in neighbours[room])
            {
                if (distance[next] >= 0) continue;
                distance[next] = distance[room] + 1;
                queue.Enqueue(next);
            }
        }
        return int.MaxValue;
    }

    // ------------------------------------------------------------------ result

    private GeneratorResult Finish(Run run, Stopwatch watch)
    {
        LayoutBuilder layout = run.Layout;
        FloorDrawing drawing = layout.Assemble();
        List<string> problems = LayoutVerifier.Check(layout, drawing);
        if (problems.Count > 0) return Fail(run.Report, watch, Msg.F("the layout failed its own check: {0}", string.Join("; ", problems)));

        GeneratorReport report = run.Report;
        report.Millis = watch.Elapsed.TotalMilliseconds;
        report.Rooms = layout.Rooms.Count;
        report.Corridors = layout.Connections.Count(c => c.Connector.Tiles.Length > 0);
        report.GatedRooms = run.Gated.Count(x => x);
        report.ExtentA = layout.ExtentA;
        report.ExtentB = layout.ExtentB;
        foreach (RoomRole role in run.Roles) report.RoomsByType[role.Type] = report.RoomsByType.GetValueOrDefault(role.Type) + 1;

        return new GeneratorResult
        {
            Report = report,
            Layout = new GeneratedLayout { Builder = layout, Roles = run.Roles, Seed = report.Seed, RouteLength = run.RouteLength, Direction = run.Heading, Gated = run.Gated }
        };
    }
}
