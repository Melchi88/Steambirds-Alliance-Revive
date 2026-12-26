using SteambirdsShared;

// The host's rules for the enemy AI of a room (Shared\Maps\AiRoomRules.cs): the open world reads world.json > enemies, a dungeon its entry or the
// whole of dungeons.json, and the other rooms (the tutorial, the Combat Sim, the Nexus) use the defaults. An instance reads them again at most
// once a second, so the host can change them while a room runs.
public static partial class Enemies
{
    private sealed partial class Instance
    {
        public bool RulesTargetPriority = AiRoomRules.TargetPriorityDefault;
        // The distance beyond which this room's units freeze (0 = never).
        public float RulesFreeze;
        // The open world's home leash scale (world.json enemies.homeLeash, already clamped); 0 in every other room and when the leash is off.
        public float RulesHomeLeash;
        public double RulesAt = double.MinValue;
    }

    private static void RefreshRules(Instance inst, double now)
    {
        if (now - inst.RulesAt < 1.0) return;
        inst.RulesAt = now;
        string role = inst.Role.Trim('[', ']');
        if (role == WorldServer.Role)
        {
            WorldSettings.EnemySettings world = WorldSettingsFile.Current.Enemies;
            inst.RulesTargetPriority = world.AiTargetPriority;
            inst.RulesFreeze = AiRoomRules.ClampFreeze(world.FreezeDistance);
            inst.RulesHomeLeash = HomeLeashRules.Clamp(world.HomeLeash);
        }
        else if (role == DungeonServer.Role)
        {
            string? terrain = DungeonServer.TerrainOf(inst.Connection);
            inst.RulesTargetPriority = DungeonCatalog.AiTargetPriorityOf(terrain);
            inst.RulesFreeze = DungeonCatalog.FreezeDistanceOf(terrain);
            inst.RulesHomeLeash = 0f;
        }
        else
        {
            inst.RulesTargetPriority = AiRoomRules.TargetPriorityDefault;
            inst.RulesFreeze = 0f;
            inst.RulesHomeLeash = 0f;
        }
    }

    // The home leash scale of this room (0 = no leash), from the numbers the room reads once a second.
    private static float HomeLeashOf(Instance inst)
    {
        RefreshRules(inst, NowFor(inst));
        return inst.RulesHomeLeash;
    }

    // The distance beyond which this room's units freeze (0 = never).
    private static float FreezeDistanceOf(Instance inst, double now)
    {
        RefreshRules(inst, now);
        return inst.RulesFreeze;
    }

    // May a unit whose AI says which pilot to go for do it in this room?
    private static bool TargetPriorityOn(Instance inst, double now)
    {
        RefreshRules(inst, now);
        return inst.RulesTargetPriority;
    }
}
