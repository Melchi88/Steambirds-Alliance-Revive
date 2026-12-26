using System.Globalization;
using SteambirdsShared;

// The "clientInfo" section of a map file or of world.json (Shared\Maps\ClientInfoFile.cs, docs/map-format.md) turned into the client's own
// ClientMapInfo events (MapInfo.MapInfoData) and added to what the place already sends: the terrain's original info of the game, then
// what the server builds for it (the floor signs, the teleport locks of the host's settings), then this.
//
// Merge rules (docs/map-format.md, "How it joins the game's own info"):
//   mode "add" (default)  the events go after the original ones, the persistent keys join the original keys and a flag or a class written
//                         in the section replaces the original value (a flag left out keeps it).
//   mode "replace"        the terrain's original info is not sent at all (MapInfo.WriteMessage hands the builders an empty info); only the
//                         server's own additions and this section are.
public static class ClientInfoMerge
{
    // What a place gives the merge besides the section: where it comes from (for the log) and how it finds a named point.
    public sealed class Source
    {
        public Source(ClientInfoFile info, string name, Func<string, Maps.Point?>? point)
        {
            Info = info;
            Name = name;
            Point = point;
        }

        public ClientInfoFile Info { get; }
        public string Name { get; }
        // A point of the map by name; null for a place with no named points (the open world).
        public Func<string, Maps.Point?>? Point { get; }
    }

    // The section of a loaded map as a source (null when the map has none or it was refused when the map was read).
    public static Source? Of(Maps.Map? map)
    {
        if (map?.ClientInfo == null || map.ClientInfo.IsEmpty) return null;
        return new Source(map.ClientInfo, map.Id.Length > 0 ? map.Id : map.Name,
            name => map.Points.TryGetValue(name, out Maps.Point p) ? p : null);
    }

    // The point check of ClientInfoRules for a map.
    public static Func<string, bool> HasPoint(Maps.Map map) => name => map.Points.ContainsKey(name);

    // The error that keeps a section out of a map or of the world, or null. Only what would make the client read the info wrongly (or not at
    // all) refuses it; everything else is a warning the launcher shows.
    public static string? Refusal(ClientInfoFile? info, Func<string, bool>? hasPoint) => ClientInfoRules.FirstError(info, hasPoint);

    // ------------------------------------------------------------------ merge

    public static void AddTo(MapInfo.MapInfoData target, Source source, Action<string, string> log)
    {
        ClientInfoFile file = source.Info;

        if (file.RespawnWithClass != null) target.RespawnWithClass = file.RespawnWithClass.Trim();
        if (file.StartsAtKeyScreen.HasValue) target.StartsAtKeyScreen = file.StartsAtKeyScreen.Value;
        if (file.HomeTeleportOff.HasValue) target.HomeTeleportOff = file.HomeTeleportOff.Value;
        if (file.LocalTeleportOff.HasValue) target.LocalTeleportOff = file.LocalTeleportOff.Value;

        foreach (string key in file.PersistentKeys ?? new List<string>())
        {
            string k = (key ?? "").Trim();
            if (k.Length > 0 && !target.PersistentKeys.Contains(k, StringComparer.Ordinal)) target.PersistentKeys.Add(k);
        }

        int added = 0;
        foreach (ClientEventFile e in file.Events ?? new List<ClientEventFile>())
        {
            if (string.IsNullOrWhiteSpace(e.Trigger) || (e.Do?.Count ?? 0) == 0) continue;
            try
            {
                target.Events.Add(ToEvent(e, source));
                added++;
            }
            catch (Exception ex)
            {
                log("MAPINFO", source.Name + ": the event '" + e.Note + "' (" + e.Trigger + ") was left out: " + ex.Message);
            }
        }
        if (added > 0 || file.Replaces)
            log("MAPINFO", source.Name + ": clientInfo " + (file.Replaces ? "replaces the original info; " : "adds ") + added + " event(s)");
    }

    private static MapInfo.MapEvent ToEvent(ClientEventFile e, Source source)
    {
        bool timer = ClientInfoCatalog.IsTimerTrigger(e.Trigger.Trim());
        var result = new MapInfo.MapEvent
        {
            Trigger = e.Trigger.Trim(),
            Once = (e.OnceKey ?? "").Trim(),
            WaitKey = (e.WaitKey ?? "").Trim(),
            Wait = Math.Max(0, e.WaitSeconds),
            Condition = e.When == null ? null : ToCondition(e.When, source, 0)
        };
        foreach (ClientReactionFile r in e.Do ?? new List<ClientReactionFile>())
            if (!string.IsNullOrWhiteSpace(r.Type)) result.Reactions.Add(ToReaction(r, source, timer));
        return result;
    }

    private static MapInfo.Condition ToCondition(ClientConditionFile c, Source source, int depth)
    {
        if (depth > 16) throw new InvalidDataException("conditions are nested too deep");
        ClientConditionInfo? kind = ClientInfoCatalog.ConditionOf(c.Code) ?? throw new InvalidDataException("the condition code '" + c.Code + "' is not one of the client's");
        var result = new MapInfo.Condition
        {
            Code = kind.Code,
            Name = (c.Name ?? "").Trim(),
            Value0 = c.Value0,
            Value1 = c.Value1,
            Value2 = c.Value2
        };
        // PlayerNearPos: the spot is a place of the map (a point or u, v), the client wants it as world x and y.
        if (kind.Code == MapInfo.ConditionPlayerNear && Spot(c.Point, c.U, c.V, source, out float x, out float y))
        {
            result.Value0 = x;
            result.Value1 = y;
        }
        foreach (ClientConditionFile sub in c.Sub ?? new List<ClientConditionFile>())
            result.Sub.Add(ToCondition(sub, source, depth + 1));
        return result;
    }

    private static MapInfo.Reaction ToReaction(ClientReactionFile r, Source source, bool timer)
    {
        var result = new MapInfo.Reaction
        {
            Type = r.Type.Trim(),
            Parameter = r.Parameter ?? "",
            Asset = r.Asset ?? "",
            F0 = r.F0,
            F1 = r.F1,
            F2 = r.F2,
            Rotation = r.Rotation
        };
        // A floor text on a timer trigger: the client adds the numbers to the world origin, so a spot of the map becomes the absolute position.
        if (timer && result.Type == "lore_text_relative_pos" && Spot(r.Point, r.U, r.V, source, out float x, out float y))
        {
            result.F0 = x;
            result.F1 = y;
        }
        return result;
    }

    // A point of the map or u, v in map units as the world x and y the client uses (Ground.ToWorld).
    private static bool Spot(string? point, float? u, float? v, Source source, out float x, out float y)
    {
        x = y = 0f;
        Maps.Point? at = null;
        if (!string.IsNullOrWhiteSpace(point))
        {
            at = source.Point?.Invoke(point.Trim());
            if (at == null) throw new InvalidDataException("the point '" + point + "' does not exist");
        }
        else if (u.HasValue && v.HasValue) at = new Maps.Point(u.Value, v.Value, 0f);
        if (at == null) return false;
        at.Value.World(out x, out y);
        return true;
    }

    // A readable line for the log: what the section holds.
    public static string Summary(ClientInfoFile info) =>
        (info.Events?.Count ?? 0).ToString(CultureInfo.InvariantCulture) + " event(s)" + (info.Replaces ? ", replaces the original" : "");
}
