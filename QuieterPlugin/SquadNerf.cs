using System;
using System.Threading;
using BepInEx.Logging;
using UnityEngine;

// 1.45.0: the squads' nerf of the stronger pilots, when the host asks for it (social.json "squadPowerNerfByTier", the launcher's
// Server > Social > Squads; Server\Social\Squads.Power.cs).
//
// The game's squad power levels lift the damage and the armor of the weaker pilots of a squad, and lower the damage of the stronger
// ones (GameClient.RecalcPowerCurveMods). The lowering is behind one switch of the game's own config, squad.shouldNerfByTier, which is
// false in this client build: the server's numbers are sent either way and the client simply ignores the nerf half. This sets that
// switch to what the host says, nothing more: the numbers, who is in a squad and who is the strongest all come from the server.
//
// The host's choice comes from GET <OZY_URL>/revive/info ("squadNerf": true), asked on a worker thread when the player arrives in the
// open world or in a dungeon and again every 30 seconds there. In the Nexus, in the tutorial and in the Combat Sim, and on a server
// that does not say, the switch keeps the game's own value. No setting of its own: the host decides.
public static class SquadNerf
{
    private const float RecheckSeconds = 30f;

    private static ManualLogSource log;

    // Read on the game's thread, written by the worker that asks the host.
    private static volatile bool wanted;
    private static volatile int generation;
    private static readonly object gate = new object();
    private static string place = "";
    private static float nextAsk;
    private static int lastLogged = -1;
    private static bool originalKnown;
    private static bool original;
    private static bool applied;

    public static void Configure(ManualLogSource logger)
    {
        log = logger;
    }

    // Called from QuieterPlugin.Update.
    public static void Tick()
    {
        string now = "";
        try
        {
            GameClient client = GameClient.Instance;
            if (client != null && (client.ConnectedServerRole == ServerRole.World || client.ConnectedServerRole == ServerRole.Dungeon))
                now = client.ConnectedServerRole + ":" + (client.ConnectedServerProcId ?? "");
        }
        catch
        {
            return;
        }

        if (now != place)
        {
            place = now;
            lock (gate)
            {
                generation++;
                wanted = false;      // a new place keeps the game's own value until the host answers
            }
            nextAsk = 0f;
        }

        Apply();
        if (place.Length == 0 || Time.realtimeSinceStartup < nextAsk) return;
        nextAsk = Time.realtimeSinceStartup + RecheckSeconds;

        string ozy = AbuseReportRelay.OzyBase();
        if (ozy.Length == 0) return;
        int asked = generation;
        ThreadPool.QueueUserWorkItem(_ => Ask(ozy, asked));
    }

    // The game's switch follows the answer; the multipliers of the local plane are worked out again when it changes.
    private static void Apply()
    {
        SBConfig config = SBConfig.Instance;
        SquadConfig squad = config != null ? config.squadConfig : null;
        if (squad == null) return;
        if (!originalKnown)
        {
            original = squad.shouldNerfByTier;
            originalKnown = true;
        }

        bool target = wanted ? true : original;
        if (squad.shouldNerfByTier == target && applied == wanted) return;
        squad.shouldNerfByTier = target;
        applied = wanted;
        Refresh();
    }

    // UnitScript.UpdatePowerCurveMods asks GameClient.RecalcPowerCurveMods again, which reads the switch.
    private static void Refresh()
    {
        try
        {
            GameClient client = GameClient.Instance;
            Entity entity = client != null && client.GetLocalPlayerRecord() != null ? client.GetLocalPlayerRecord().entity : null;
            UnitScript unit = entity != null ? entity.GetComponent<UnitScript>() : null;
            if (unit != null) unit.UpdatePowerCurveMods();
        }
        catch (Exception e)
        {
            if (log != null) log.LogWarning("Squad nerf: could not refresh the power levels: " + e.GetType().Name + " " + e.Message);
        }
    }

    // Worker thread.
    private static void Ask(string ozy, int asked)
    {
        string info = GifClips.Get(ozy + "/revive/info");
        if (info == null) return;   // no answer: the last one stays

        bool on = info.IndexOf("\"squadNerf\":true", StringComparison.Ordinal) >= 0;
        lock (gate)
        {
            if (asked != generation) return;   // the player left that place meanwhile
            wanted = on;
        }
        int state = on ? 1 : 0;
        if (Interlocked.Exchange(ref lastLogged, state) != state && log != null)
            log.LogInfo(on
                ? "Squad nerf on: the host lowers the damage of the stronger pilots of a squad (the game's own switch, off in this build)."
                : "Squad nerf off on this server: the game's own value stays.");
    }
}
