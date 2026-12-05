using Lidgren.Network;

// Dungeon modifiers (configBinary "buffs" ids dungeonmod_*, grouped by "buffTags" dungeonmods_normal /
// dungeonmods_difficult / dungeonmods_lethal). The original server rolled one per dungeon run. Each buff is one
// change that helps and one that hurts (a few are only a drawback), it expires on leaving the server, and the
// client applies the stat changes itself once it has the buff (guns, steam, speed, armor regen, damage taken,
// camera, minimap) and opens the conversation of the same id (clientTriggerable, portrait dungeonmod).
//
// The pool follows items.json "dungeonDifficulty" (normal, difficult, lethal), the same switch as the loot tables.
// dungeons.json "modifiers" turns the roll off. A map test never rolls one.
//
// buffPools is empty in this client build, so the roll is a reconstruction: one uniform pick from the tag of the
// difficulty, shared by everyone in the instance. The two Broken Axis buffs are one pick; the plane that spawns
// gets the one for its flight model (Relative = plane, Absolute = dual stick).
//
// XP is the one stat the server owns (xpMod on Fast Learner). The loot line in the difficult and lethal notices
// is the game's own text; the loot tables already change with dungeonDifficulty, and the buffs themselves carry
// no loot multiplier.
public static class DungeonModifiers
{
    public const string BrokenAxis = "broken_axis";
    private const string PlaneAxis = "dungeonmod_broken_axis_plane";
    private const string DualAxis = "dungeonmod_broken_axis_dualstick";

    private static readonly object gate = new object();
    private static bool loaded;
    private static Dictionary<string, List<string>> pools = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, float> xpByBuff = new Dictionary<string, float>(StringComparer.Ordinal);

    // One modifier id for a new instance, or "" when modifiers are off (for every dungeon or for this one), this is a
    // map test, or the game has no list. "broken_axis" is resolved to a buff id when the plane spawns.
    public static string Roll(Random random, DungeonCatalog.Entry entry)
    {
        if (!DungeonCatalog.Modifiers || !entry.RollsModifier || MapTest.Active) return "";
        EnsureLoaded();
        string difficulty = ItemSettingsFile.Current.DungeonDifficulty;
        if (!pools.TryGetValue(difficulty, out List<string>? list) || list.Count == 0)
            pools.TryGetValue("normal", out list);
        if (list == null || list.Count == 0) return "";
        return list[random.Next(list.Count)];
    }

    // Gives the instance's modifier to this plane, if it does not already have it. The client shows the notice.
    public static void Grant(NetServer server, NetConnection connection, string modifier, Action<string, string> log)
    {
        if (modifier.Length == 0) return;
        string buffId = Resolve(connection, modifier);
        if (!ProgressionData.Buffs.ContainsKey(buffId))
        {
            log("DUNGEON", "[dungeon] modifier '" + buffId + "' is not a buff of this game");
            return;
        }
        string result = PilotExtras.AddBuff(server, connection, DungeonServer.Role, buffId, DungeonServer.ProcId, onlyIfMissing: true);
        if (result.EndsWith("added.", StringComparison.Ordinal))
            log("DUNGEON", "[dungeon] " + PlayerSessions.NameOf(connection) + ": modifier " + buffId);
    }

    // Plane XP multiplier from a dungeon modifier the current account is carrying (1 when it has none).
    public static float XpMultiplier()
    {
        EnsureLoaded();
        if (xpByBuff.Count == 0) return 1f;
        return Accounts.Read(d =>
        {
            float factor = 1f;
            foreach (BuffSave buff in d.Pilot.Buffs)
            {
                if (xpByBuff.TryGetValue(buff.Id, out float mod) && mod > 0f) factor *= mod;
            }
            return factor;
        });
    }

    // Readable name for the log. The Broken Axis pick is not a buff id yet.
    public static string Describe(string modifier)
    {
        return modifier == BrokenAxis ? "broken axis (per plane)" : modifier;
    }

    private static string Resolve(NetConnection connection, string modifier)
    {
        if (modifier != BrokenAxis) return modifier;
        string? characterId = Game.GetPlaneCharacterId(connection);
        Accounts.SavedPlane? plane = characterId != null ? Accounts.GetPlane(characterId) : null;
        string steering = PlayerPlaneTemplates.ForClass(plane?.Class).Steering;
        return steering.Equals("Absolute", StringComparison.OrdinalIgnoreCase) ? DualAxis : PlaneAxis;
    }

    private static void EnsureLoaded()
    {
        lock (gate)
        {
            if (loaded || !ConfigBinary.Loaded) return;
            loaded = true;

            var built = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (ConfigNode tag in ConfigBinary.Get("buffTags").Items)
            {
                string id = tag["id"].AsString("");
                if (!id.StartsWith("dungeonmods_", StringComparison.Ordinal)) continue;
                string difficulty = id.Substring("dungeonmods_".Length);
                if (difficulty == "all") continue;
                var options = new List<string>();
                bool axis = false;
                foreach (string buffId in tag["buffs"].AsStringList())
                {
                    if (buffId == PlaneAxis || buffId == DualAxis)
                    {
                        if (!axis) options.Add(BrokenAxis);
                        axis = true;
                        continue;
                    }
                    if (!buffId.StartsWith("dungeonmod_", StringComparison.Ordinal)) continue;
                    options.Add(buffId);
                }
                if (options.Count > 0) built[difficulty] = options;
            }

            var xp = new Dictionary<string, float>(StringComparer.Ordinal);
            foreach (ConfigNode buff in ConfigBinary.Get("buffs").Items)
            {
                string id = buff["id"].AsString("");
                if (!id.StartsWith("dungeonmod_", StringComparison.Ordinal)) continue;
                foreach (ConfigNode effect in buff["effects"].Items)
                {
                    ConfigNode stat = effect["statMod"];
                    if (!stat["name"].AsString("").Equals("xpMod", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!stat["math"].AsString("").Equals("multiply", StringComparison.OrdinalIgnoreCase)) continue;
                    float amount = stat["amount"].AsFloat(1f);
                    if (amount > 0f && Math.Abs(amount - 1f) > 0.0001f) xp[id] = amount;
                }
            }

            pools = built;
            xpByBuff = xp;
        }
    }
}
