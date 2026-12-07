using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

// 1.33.0: shots and skills in the Nexus, when the host allows them (network.json "nexusCombat", the launcher's Server > Network and
// multiplayer > Nexus; Server\Network\NexusCombat.cs).
//
// The client itself keeps the Nexus peaceful, in four places that read GameClient.ConnectedServerRole:
//  - EntityHandler.SendGunFire: a shot made in the Nexus is never sent to the server, so the bullet only flies on this screen;
//  - UnitScript.applyController: the plane input (ServerReceivePlayerInput) is not sent from the Nexus, and the secondary weapon slot
//    (SecondaryAttack: missiles, bombs, mines, turrets, clouds...) does nothing there;
//  - UnitScript.doManeuver: every maneuver but "dock" is refused in the Nexus (barrel roll, loops, dashes...);
//  - UnitScript.doDropCloudRaw: a cloud skill used in the Nexus is not sent to the server, which is the one that makes the cloud.
// A transpiler swaps the role read in those four methods only (RoleFor): while the host allows Nexus combat, the Nexus counts as the
// open world there, so the shots, the input, the maneuvers and the clouds go to the server like anywhere else, and the server shows
// them to the other players of that Nexus. Everything else that asks for the role (taxiing on the ground, docking, the menus, the
// Nexus music) still sees the Nexus. The main gun already fired in the Nexus, but only this game saw it.
//
// The host's choice comes from GET <OZY_URL>/revive/info ("nexusCombat": true), asked on a worker thread when the player arrives at a
// Nexus and again every 30 seconds there. Until the answer, and on a server that does not say, the Nexus stays peaceful. No setting
// of its own: the host decides, and a server that does not have the switch never says true.
public static class NexusCombat
{
    private const float RecheckSeconds = 30f;

    private static readonly FieldInfo roleField = AccessTools.Field(typeof(GameClient), "ConnectedServerRole");
    private static readonly MethodInfo roleMethod = AccessTools.Method(typeof(NexusCombat), nameof(RoleFor));

    private static ManualLogSource log;
    private static bool patched;
    private static int replaced;

    // Read by RoleFor on the game's thread, written by the worker that asks the host.
    private static volatile bool allowed;
    // The Nexus the answer is for: a new place makes the answers still on their way count for nothing.
    private static volatile int generation;
    private static readonly object gate = new object();
    private static string place = "";
    private static float nextAsk;
    private static int lastLogged = -1;

    public static void Apply(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        if (roleField == null || roleMethod == null)
        {
            logger.LogWarning("Nexus combat off: GameClient.ConnectedServerRole not found.");
            return;
        }

        var targets = new[]
        {
            new KeyValuePair<string, MethodInfo>("EntityHandler.SendGunFire", AccessTools.Method(typeof(EntityHandler), "SendGunFire")),
            new KeyValuePair<string, MethodInfo>("UnitScript.applyController", AccessTools.Method(typeof(UnitScript), "applyController")),
            new KeyValuePair<string, MethodInfo>("UnitScript.doManeuver", AccessTools.Method(typeof(UnitScript), "doManeuver",
                new[] { typeof(ManeuverConfig), typeof(EquipmentSlot), typeof(int) })),
            new KeyValuePair<string, MethodInfo>("UnitScript.doDropCloudRaw", AccessTools.Method(typeof(UnitScript), "doDropCloudRaw"))
        };

        int done = 0;
        foreach (KeyValuePair<string, MethodInfo> target in targets)
        {
            if (target.Value == null)
            {
                logger.LogWarning("Nexus combat: " + target.Key + " not found.");
                continue;
            }
            try
            {
                replaced = 0;
                harmony.Patch(target.Value, transpiler: new HarmonyMethod(typeof(NexusCombat), nameof(SwapRole)));
                if (replaced > 0) done++;
                else logger.LogWarning("Nexus combat: " + target.Key + " does not read the server role any more.");
            }
            catch (Exception e)
            {
                logger.LogWarning("Nexus combat: " + target.Key + " not patched: " + e.GetType().Name + " " + e.Message);
            }
        }

        patched = done > 0;
        if (patched)
            logger.LogInfo("Nexus combat: " + done + " of " + targets.Length + " places patched; shots and skills in the Nexus follow the host (network.json nexusCombat).");
    }

    // Transpiler: "ldfld GameClient.ConnectedServerRole" becomes "call NexusCombat.RoleFor(GameClient)" (same stack: client in, role out).
    private static IEnumerable<CodeInstruction> SwapRole(IEnumerable<CodeInstruction> instructions)
    {
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, roleField))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = roleMethod;
                replaced++;
            }
            yield return instruction;
        }
    }

    // The role the four patched places see: the open world instead of the Nexus while the host allows Nexus combat.
    public static ServerRole RoleFor(GameClient client)
    {
        ServerRole role = client.ConnectedServerRole;
        return role == ServerRole.Nexus && allowed ? ServerRole.World : role;
    }

    // Called from QuieterPlugin.Update: notices a new Nexus (or leaving one) and asks the host now and every 30 seconds while there.
    public static void Tick()
    {
        if (!patched) return;

        string now = "";
        try
        {
            GameClient client = GameClient.Instance;
            if (client != null && client.ConnectedServerRole == ServerRole.Nexus) now = "nexus:" + (client.ConnectedServerProcId ?? "");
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
                allowed = false;     // a new place is peaceful until the host answers
            }
            nextAsk = 0f;
        }
        if (place.Length == 0 || Time.realtimeSinceStartup < nextAsk) return;
        nextAsk = Time.realtimeSinceStartup + RecheckSeconds;

        string ozy = AbuseReportRelay.OzyBase();
        if (ozy.Length == 0) return;
        int asked = generation;
        ThreadPool.QueueUserWorkItem(_ => Ask(ozy, asked));
    }

    // Worker thread.
    private static void Ask(string ozy, int asked)
    {
        string info = GifClips.Get(ozy + "/revive/info");
        if (info == null) return;   // no answer: the last one stays

        bool on = info.IndexOf("\"nexusCombat\":true", StringComparison.Ordinal) >= 0;
        lock (gate)
        {
            if (asked != generation) return;   // the player left that Nexus meanwhile
            allowed = on;
        }
        int state = on ? 1 : 0;
        if (Interlocked.Exchange(ref lastLogged, state) != state)
            log.LogInfo(on
                ? "Nexus combat on: the host lets this game shoot and use its skills in the Nexus, and shows them to the other players."
                : "Nexus combat off on this server: the Nexus is peaceful.");
    }
}
