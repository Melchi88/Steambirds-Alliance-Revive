using System.Globalization;
using System.Net;
using Lidgren.Network;
using Info = MapInfo;

public static partial class DungeonServer
{
    // ================================================================== helpers

    private static bool RoomCleared(Session s, string name)
    {
        return s.RoomsByName.TryGetValue(name, out RoomState? room) && room.Cleared;
    }

    // Distance (in tiles) from the point to the rectangle; 0 inside.
    private static float DistanceToArea(Ground.Rect area, float a, float b)
    {
        float dA = Math.Max(0f, Math.Max(area.MinA - a, a - area.MaxA));
        float db = Math.Max(0f, Math.Max(area.MinB - b, b - area.MaxB));
        return MathF.Sqrt(dA * dA + db * db);
    }

    private static void KeepInArea(Ground.Rect area, ref float x, ref float y)
    {
        Ground.ToGrid(x, y, out float a, out float b);
        area.Confine(ref a, ref b, 0.4f);
        Ground.ToWorld(a, b, out x, out y);
    }

    // Bark of the unit type for this moment (barks of the map), on the unit shortId: speech bubble and chat line.
    private static void Bark(Session s, int unitId, string type, string moment)
    {
        DungeonMapData.UnitExtras extras = s.Data!.ExtrasOf(type);
        if (extras.Barks == null || !extras.Barks.TryGetValue(moment, out string? key) || string.IsNullOrWhiteSpace(key)) return;
        if (key.Contains("..", StringComparison.Ordinal) || key.EndsWith("_", StringComparison.Ordinal)) return;   // ranges and prefixes: documentation only
        float pick;
        lock (random) pick = (float)random.NextDouble();
        // "keyA|keyB|keyC": one unit says several lines one after the other, in a single ClientShowBatchSpeech (Quests\BatchSpeech.cs).
        if (key.Contains('|'))
        {
            var lines = key.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(k => new BatchSpeech.Line { BarkKey = k, Format = WorldObjects.SpeechBig, RandomBark = pick }).ToList();
            foreach (NetConnection member in s.Members.ToList()) BatchSpeech.Send(s.Server, member, unitId, lines);
            return;
        }
        foreach (NetConnection member in s.Members.ToList())
            WorldObjects.SendSpeech(s.Server, member, unitId, key, 5f, WorldObjects.SpeechBig, "", pick);
    }

    // The room's invisible controllers that have something to say ("radio" + an "onWake" bark): they are not created, so the line
    // comes as a dialogue with their portrait.
    private static void RadioCalls(Session s, RoomState room, Action<string, string> log)
    {
        foreach (DungeonMapData.PlacedUnits placed in room.Encounter.Enemies ?? new List<DungeonMapData.PlacedUnits>())
        {
            DungeonMapData.UnitExtras extras = s.Data!.ExtrasOf(placed.Type);
            if (extras.Radio.Length == 0 || extras.Barks == null || !extras.Barks.TryGetValue("onWake", out string? key)) continue;
            var line = new BatchSpeech.Line { BarkKey = key, Portrait = extras.Radio };
            int heard = s.Members.ToList().Sum(member => BatchSpeech.Send(s.Server, member, 0, new[] { line }));
            log("DUNGEON", "[dungeon] radio call '" + key + "' in room '" + room.Name + "': " + heard + " line(s) sent");
        }
    }

    // Text in the chat of every player of the instance.
    private static void Chat(Session s, string text)
    {
        foreach (NetConnection member in s.Members.ToList())
            WorldObjects.SendChat(s.Server, member, text);
    }

    // Connections of the instance that are still open (what leaves the instance is dropped in Disconnected/Update).
    private static List<NetConnection> Connected(Session s)
    {
        return s.Members.Where(c => c.Status == NetConnectionStatus.Connected).ToList();
    }

    private static void Schedule(Session s, double when, string name, Action<double> act)
    {
        s.Pending.Add(new PendingAction { When = when, Name = name, Act = act });
    }

    private static void RunPending(Session s, double now)
    {
        if (s.Pending.Count == 0) return;
        List<PendingAction> due = s.Pending.Where(p => p.When <= now).OrderBy(p => p.When).ToList();
        if (due.Count == 0) return;
        s.Pending.RemoveAll(p => p.When <= now);
        foreach (PendingAction p in due) p.Act(now);
    }

    private static string StateText(Session s)
    {
        if (s.Map == null) return s.Entry.Label + " (map did not load: " + s.LoadError + ")";
        string checkpoint = s.Map.Checkpoints.Count > 0
            ? s.Map.Checkpoints[Math.Clamp(s.Checkpoint, 0, s.Map.Checkpoints.Count - 1)].Name
            : "-";
        return s.Entry.Label + ": " + s.Rooms.Count(r => r.Cleared) + "/" + s.Rooms.Count + " rooms cleared, checkpoint '" +
            checkpoint + "', " + s.Gates.Count(g => !g.Open) + " gate(s) closed" + (s.Finished ? ", completed" : "");
    }

    private static string Capitalize(string text)
    {
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }

    // ClientMapInfo of each dungeon terrain: the original of the client (if it has one) plus one event per floor sign
    // of the map chosen in dungeons.json. Registered again when the catalog gets new dungeons.
    private static void RegisterMapInfos()
    {
        foreach (DungeonCatalog.Entry entry in DungeonCatalog.AllWithCampaign())
        {
            if (!mapInfoTerrains.Add(entry.Type)) continue;
            string terrain = entry.Type;
            Info.RegisterMap(terrain, original => BuildMapInfo(terrain, original));
            Info.RegisterAuthored(terrain, () => AuthoredInfo(terrain));
        }
    }

    // The "clientInfo" of the map the dungeon plays (the layout of the running instance for a procedural one: it has none of its own).
    private static ClientInfoMerge.Source? AuthoredInfo(string terrain)
    {
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(terrain);
        if (entry == null) return null;
        if (entry.Procedural && generatedMaps.TryGetValue(entry.Type, out Maps.Map? generated)) return ClientInfoMerge.Of(generated);
        return ClientInfoMerge.Of(Maps.Get(entry.Map, logger));
    }

    private static Info.MapInfoData BuildMapInfo(string terrain, Info.MapInfoData? original)
    {
        Info.MapInfoData info = original ?? new Info.MapInfoData();
        DungeonCatalog.Entry? entry = DungeonCatalog.Find(terrain);
        if (entry == null) return info;
        try
        {
            // A procedural dungeon: the signs of the layout the running instance plays (the fixed map when there is none).
            if (entry.Procedural && generatedMaps.TryGetValue(entry.Type, out Maps.Map? generated)) Maps.AddSigns(info, generated);
            else Maps.AddSigns(info, Maps.Get(entry.Map, logger));
        }
        catch (Exception e)
        {
            logger("MAPINFO", "signs of " + terrain + " (" + entry.Map + ") were left out: " + e.Message);
        }
        return info;
    }
}
