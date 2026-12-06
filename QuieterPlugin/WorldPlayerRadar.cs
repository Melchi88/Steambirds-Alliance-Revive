using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;

// 1.28.0: green radar markers for every other player in the open world, at any distance.
//
// The client already draws a green marker on a ring around the local plane for each other player it decides to show
// (Radar, the player marker prefab). Two of its own rules hide almost everyone on the open world:
//  - GameClient.IsUnitSquadVisible returns true for every player only in the Nexus. Anywhere else it keeps a player off
//    the radar unless they are in the squad, when squad.showNonSquadPlayersInRadar is off.
//  - Radar.UpdateCurrentUnits then drops any player farther than global.radarPlayerCutoff, and GetRadarEntities keeps
//    only radarPlayersSoftCap of the rest.
// The server already tells every client about every plane in the open world (PlayerRelay, room "world"), so the planes
// exist. This only stops the client from leaving them off the ring. A player who is on the screen is still the plane
// itself; the green marker is for everyone else, in the direction they are. The squad rule alone (not the distance
// cutoff) is also lifted in every other map while AllPlayersOnRadar is on (1.30.0), so a dungeon marks every player of
// the room; with it off, a dungeon keeps the game's own rules.
// A friend keeps the game's star. A flockmate keeps the game's other color, with no extra icon.
public static class WorldPlayerRadar
{
    // Farther than any open world the server builds (the client's own radius is 650, and a wider one is still a few
    // thousand). Squared inside the radar, so it stays well under the float range.
    private const float UnlimitedCutoff = 1000000f;
    private const int UnlimitedCount = 100000;

    private static ManualLogSource log;
    private static bool allMapsOn;

    private struct Saved
    {
        public bool Active;
        public float Cutoff;
        public int SoftCap;
        public int NonFriendsMin;
    }

    public static void Apply(Harmony harmony, ManualLogSource logger, bool openWorld, bool allMaps)
    {
        log = logger;
        allMapsOn = allMaps;
        if (!openWorld && !allMaps) return;
        bool squad = Patch(harmony, AccessTools.Method(typeof(GameClient), "IsUnitSquadVisible"), null, nameof(AfterSquadVisible));
        if (squad && allMaps)
            logger.LogInfo("Player radar on in every map: the squad rule is lifted.");
        if (!openWorld) return;
        bool range = Patch(harmony, AccessTools.Method(typeof(Radar), "UpdateCurrentUnits"), nameof(BeforeRadar), nameof(AfterRadar));
        if (squad && range)
            logger.LogInfo("Open world player radar on: every other player, any distance.");
    }

    // One patch that fails (another build of the game) does not take the other with it.
    private static bool Patch(Harmony harmony, MethodInfo target, string prefix, string postfixOrFinalizer)
    {
        string name = prefix ?? postfixOrFinalizer;
        if (target == null)
        {
            log.LogWarning("Open world player radar off: " + name + " was not found.");
            return false;
        }
        try
        {
            // AfterRadar is a finalizer so the game's cutoff is put back even when the radar throws.
            bool finalizer = postfixOrFinalizer == nameof(AfterRadar);
            harmony.Patch(target,
                prefix: prefix != null ? new HarmonyMethod(typeof(WorldPlayerRadar), prefix) : null,
                postfix: !finalizer && postfixOrFinalizer != null ? new HarmonyMethod(typeof(WorldPlayerRadar), postfixOrFinalizer) : null,
                finalizer: finalizer ? new HarmonyMethod(typeof(WorldPlayerRadar), postfixOrFinalizer) : null);
            return true;
        }
        catch (Exception e)
        {
            log.LogWarning("Open world player radar " + name + " off: " + e.GetType().Name + " " + e.Message);
            return false;
        }
    }

    // Outside the Nexus the game hides players who are not in the squad. In the open world every player stays, and so
    // does everyone in every other map while AllPlayersOnRadar is on.
    private static void AfterSquadVisible(UnitScript us, ref bool __result)
    {
        if (__result || us == null) return;
        if (allMapsOn)
        {
            __result = true;
            return;
        }
        GameClient client = GameClient.Instance;
        if (client != null && client.ConnectedServerRole == ServerRole.World)
            __result = true;
    }

    // While the radar builds its list, the distance cutoff and the player cap are lifted. Put back on the way out,
    // so a dungeon or the Nexus still uses the numbers from the game's config.
    private static void BeforeRadar(ref Saved __state)
    {
        __state = default(Saved);
        try
        {
            GameClient client = GameClient.Instance;
            SBConfig config = SBConfig.Instance;
            if (client == null || config == null || client.ConnectedServerRole != ServerRole.World) return;
            GlobalConfig global = config.GetGlobalConfig();
            if (global == null) return;
            __state.Cutoff = global.radarPlayerCutoff;
            __state.SoftCap = global.radarPlayersSoftCap;
            __state.NonFriendsMin = global.radarPlayersNonFriendsMin;
            __state.Active = true;
            global.radarPlayerCutoff = UnlimitedCutoff;
            global.radarPlayersSoftCap = UnlimitedCount;
            global.radarPlayersNonFriendsMin = UnlimitedCount;
        }
        catch (Exception e)
        {
            __state.Active = false;
            log.LogWarning("Open world player radar skipped this frame: " + e.GetType().Name + " " + e.Message);
        }
    }

    private static void AfterRadar(Saved __state)
    {
        if (!__state.Active) return;
        try
        {
            GlobalConfig global = SBConfig.Instance != null ? SBConfig.Instance.GetGlobalConfig() : null;
            if (global == null) return;
            global.radarPlayerCutoff = __state.Cutoff;
            global.radarPlayersSoftCap = __state.SoftCap;
            global.radarPlayersNonFriendsMin = __state.NonFriendsMin;
        }
        catch (Exception e)
        {
            log.LogWarning("Open world player radar could not restore the cutoff: " + e.GetType().Name + " " + e.Message);
        }
    }
}
