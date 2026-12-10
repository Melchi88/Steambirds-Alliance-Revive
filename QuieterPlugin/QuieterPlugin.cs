using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("local.steambirds.quieter", "Steambirds Quieter", QuieterPlugin.Version)]
public class QuieterPlugin : BaseUnityPlugin
{
    internal const string Version = "1.34.0";

    private ConfigEntry<bool> hideDebug;
    private ConfigEntry<bool> playLocationMusic;
    private ConfigEntry<bool> fixDeathScreen;
    private ConfigEntry<bool> fixClassAbilities;
    private ConfigEntry<bool> fixInventoryDrop;
    private ConfigEntry<bool> passwordLoginWithoutSteam;
    private ConfigEntry<bool> playerRadarAnyDistance;
    private ConfigEntry<bool> islandMission;
    private ConfigEntry<bool> abuseReportsToHost;
    private ConfigEntry<bool> gifRecorder;
    private ConfigEntry<KeyCode> saleStallKey;

    // 1.33.0: shots and skills in the Nexus, when the host allows them (network.json nexusCombat): the client's own Nexus checks in
    // SendGunFire, applyController, doManeuver and doDropCloudRaw see the open world while the host says so (NexusCombat.cs).
    // 1.32.0: the game's pre-release plane classes, Big Bird and Angler, load like the others and stay hidden until the account has
    // their unlock item, which only the host gives (PreReleasePlanes.cs).
    // 1.31.1: the GIF of a death is made by the plugin (GifClips.cs), not by the game's TriggerDeathGif, whose clip was lost when a
    // dungeon sent the player back to the Nexus a moment after the crash. The death GIF switch of the game's config is no longer set.
    // 1.31.0: lean pass. Everything the server, the map or the game's own settings can do is not done here any more.
    //  - Gone, with nothing reading them: the diagnostic exports (prefab table, runtime values, terrain configs, ASCII maps),
    //    the spawn and dispatch logs, the Building.Init log and the second plugin TerrainDump.
    //  - Gone: the Flock Hall art switch. The building is not what the original showed: the original's Flock Hall is the guild
    //    props of the map (GuildSign, banners, window glow, smoke pipe...), which Ulisesvolador's Nexus places and nexus.json now
    //    places too. The art object of the building has its renderers off on purpose.
    //  - Gone: ReduceHarmonyLog (BepInEx's own default for [Harmony.Logger] is already Warn, Error), SwallowPlaylistError (it
    //    follows PlayLocationMusic now) and DisablePhantasmTelemetry (PhantasmBinding.IsTracking is switched off in Awake, which
    //    stops the whole telemetry, not only its send).
    //  - Gone: AllPlayersOnRadar. The squad rule of the radar is the game's way to mark players and the server sends the squads
    //    now (Server\Social\Squads.cs). OpenWorldPlayerRadar became PlayerRadarAnyDistance and IslandMission lost its patch:
    //    both are values of the game's config, set once (GameConfigTweaks.cs).
    //  - The data files of the server (units, actions, map info, portraits, floor assets) are written only in export mode
    //    (GameFilesExport.Data.cs), when SteambirdsGameFiles.exe opens the game, not in every game session.
    //  - Kept as a short error log: a message the client could not read or refused (the game only sent those to its error tracker).
    //  - New: GifRecorder. The client's GIF recorder ships disabled on the Main Camera, and only the client can enable it (GifRecorder.cs).
    //    Every death is saved as a GIF with its details next to it, and a server on another PC that keeps death clips gets a copy (GifClips.cs).
    // 1.30.0: the friend list's abuse report goes to the host of the server (abuse-reports.txt) instead of the original developer's
    // Sentry project (AbuseReportRelay.cs), and a key opens and closes the vendor's sale stall (StallHotkey.cs).
    // 1.29.0: the open world island mission ("Kill N remaining bosses guarding Meowza") shows again.
    // 1.28.0: every other player in the open world is a green radar marker, at any distance.
    // 1.27.0: a game opened without Steam shows the username and password screen (NonSteamLogin.cs).
    // 1.26.0: location music (MusicFix.cs). The mixer already knows the track for the title screen, the server
    // role, the terrain and a boss; the old patch only swallowed its exception, so the song never started.
    // 1.25.0: cargo items can be dropped into the world again (ItemDropFix.cs).
    // 1.24.0: export mode also draws the looping visual effects (GameFilesExport.Effects.cs).
    // 1.23.0: class ability fixes (CloudEffectFixes.cs): damage boost, yellow numbers, poison numbers and bash damage.
    // 1.22.0: English names for the BepInEx config and the files the plugin writes.
    // 1.21.0: export mode of the Steambirds Game Files tool (STEAMBIRDS_EXPORT, GameFilesExport.cs).
    // 1.20.0: DeathWrapupStateMachine never sets hasDeathStats back to false after the first death. On the second
    // death the window opens at once with the numbers of the previous death, and the new ones (ClientDeathSummaryInformation)
    // arrive too late. The patch forgets the old numbers when it starts waiting for the new ones.
    private static readonly FieldInfo deathStatsField = AccessTools.Field(typeof(DeathWrapupStateMachine), "hasDeathStats");

    private static ManualLogSource log;
    private static int receiveErrors;
    private static int refusals;
    private const int MaxLoggedProblems = 100;

    private void Awake()
    {
        log = Logger;

        hideDebug = Config.Bind("Logs", "HideDebugAndWarnings", true,
            "Hides Debug.Log and Debug.LogWarning from Player.log. Errors and exceptions still show.");
        playLocationMusic = Config.Bind("Fixes", "PlayLocationMusic", true,
            "Plays the game's music for the title screen, the Rebel City, the open world, dungeons and boss fights. Off: the mixer is left as it is.");
        fixDeathScreen = Config.Bind("Fixes", "FixDeathScreen", true,
            "From the second death on, the client shows the numbers of the previous death in the death window (DeathWrapupStateMachine does not forget the data). Turns on a patch that forgets the old numbers while waiting for the new ones.");
        fixClassAbilities = Config.Bind("Fixes", "FixClassAbilities", true,
            "Applies the damage boost of the clouds to the plane (stronger shots, sparkle, yellow numbers) and the shield of the dagger knight and the resistance of the shieldmaiden, shows every damage number of the poison clouds and reports the damage of the bash of the assault to the server.");
        fixInventoryDrop = Config.Bind("Fixes", "FixInventoryDrop", true,
            "Drops a cargo item into the world, the way the older game builds did: right-click the slot, drag it onto the world, or press that slot's drop button. The item becomes a loot bag. The inventory menu entry named drop still recycles the item. Off: this client build, which never calls the drop.");
        passwordLoginWithoutSteam = Config.Bind("Fixes", "PasswordLoginWithoutSteam", true,
            "When Steam is not running, the game shows its username and password screen instead of a Steam ticket. Off: the game keeps trying Steam and cannot log in without it.");
        playerRadarAnyDistance = Config.Bind("Fixes", "PlayerRadarAnyDistance", true,
            "Every other player of the room shows as a marker on the ring around your plane, at any distance and with no limit on how many. The server puts the players of a room in one squad, which is what makes the game mark them. Off: the game's own distance cutoff and cap, which hide almost everyone in the open world.");
        islandMission = Config.Bind("Fixes", "IslandMission", true,
            "Shows the open world's island mission (free the zone, kill the bosses guarding Meowza, take down Meowza), which this game build turns off in its config (completelyDisableIslandQuests). Off: the game's own setting, no mission.");
        abuseReportsToHost = Config.Bind("Fixes", "AbuseReportsToHost", true,
            "The abuse report of the friend list (Report: cheating, chat, other) goes to the host of the server you are on, who finds it in abuse-reports.txt. Off: the game's own method, which sends it to a Sentry project of the original developer.");
        gifRecorder = Config.Bind("Fixes", "GifRecorder", true,
            "Turns on the game's GIF recorder, which this client build ships switched off on the main camera. It keeps the last 7 seconds of play; the Capture GIF key (Options > Controls) saves them as GifCapture-<time>.gif in the game's data folder (%USERPROFILE%\\AppData\\LocalLow\\SpryFox\\Steambirds Alliance), and a bug or abuse report attaches the clip. Your plane's death is saved the same way, and a server that keeps death clips (on another PC) also gets a copy; the launcher's Client > GIFs page lists them. Off: the game's own setting, no recorder.");
        saleStallKey = Config.Bind("Fixes", "SaleStallKey", KeyCode.F6,
            "Key that opens and closes your sale stall (the game's own stall code is there but nothing calls it). The server shows the stall to the other pilots and lets the ones at it trade with you. None: no key (the chat command /stall still works).");

        Logger.LogInfo("Steambirds Quieter " + Version + " started.");

        // 1.21.0: export mode of the Steambirds Game Files tool (STEAMBIRDS_EXPORT): writes the data files, draws the pictures of
        // the map editor and closes the game when they are done (GameFilesExport.cs). Without the variable nothing of it exists.
        if (GameFilesExport.IsRequested())
        {
            GameFilesExport.Log = Logger;
            gameObject.AddComponent<GameFilesExport>();
            Logger.LogInfo("Game files export mode on: " + GameFilesExport.OutputFolder());
        }

        if (hideDebug.Value)
            Debug.unityLogger.filterLogType = LogType.Error;

        // The game's telemetry (Phantasm) goes to a service that is gone. With tracking off the game does not start it at all
        // (the same path as its own "disabled via AB test"): no threads, no queue saved to disk, nothing sent.
        try { PhantasmBinding.IsTracking = false; }
        catch (Exception e) { Logger.LogWarning("Could not turn the telemetry off: " + e.GetType().Name + " " + e.Message); }

        var harmony = new Harmony("local.steambirds.quieter");
        // Before the game loads its configs: the pre-release classes are dropped while they load. Always on, because a client
        // that does not know a class throws when another player flies it.
        PreReleasePlanes.Apply(harmony, Logger);
        if (passwordLoginWithoutSteam.Value)
            NonSteamLogin.Apply(harmony, Logger);
        MapTestCheats.Apply(harmony, Logger);
        if (abuseReportsToHost.Value)
            AbuseReportRelay.Apply(harmony, Logger);
        StallHotkey.Apply(harmony, Logger, saleStallKey.Value);
        // No switch of its own: the host decides (GET /revive/info "nexusCombat"), and off it changes nothing.
        NexusCombat.Apply(harmony, Logger);

        // Without the music fix the game's own mixer throws every frame while the config or the terrain is missing.
        bool musicOn = playLocationMusic.Value && MusicFix.Apply(harmony, Logger);
        if (!musicOn)
            SilencePlaylistError(harmony);

        PatchProtocolErrors(harmony);

        if (fixDeathScreen.Value)
        {
            var waitMethod = AccessTools.Method(typeof(DeathWrapupStateMachine), "EnterWaitingForStats");
            if (waitMethod != null && deathStatsField != null)
            {
                harmony.Patch(waitMethod, prefix: new HarmonyMethod(typeof(QuieterPlugin), nameof(ForgetPreviousDeath)));
                Logger.LogInfo("Death window fix on.");
            }
            else
            {
                Logger.LogWarning("DeathWrapupStateMachine.EnterWaitingForStats or hasDeathStats not found.");
            }
        }

        if (fixClassAbilities.Value)
            CloudEffectFixes.Apply(harmony, Logger);

        if (fixInventoryDrop.Value)
            ItemDropFix.Apply(harmony, Logger);

        GameConfigTweaks.Configure(Logger, islandMission.Value, playerRadarAnyDistance.Value);
        GifRecorder.Configure(Logger, gifRecorder.Value);
        if (gifRecorder.Value)
            GifRecorder.Apply(harmony, Logger);
    }

    private void Update()
    {
        GameConfigTweaks.Tick();
        GifRecorder.Tick();
        GifClips.Tick();
        NexusCombat.Tick();
    }

    // The game's SteambirdsAudioMixer picks the track every frame and throws while the config or the terrain is missing. Returning
    // null from a finalizer swallows the exception, so Unity does not log it.
    private void SilencePlaylistError(Harmony harmony)
    {
        var type = AccessTools.TypeByName("SteambirdsAudioMixer");
        var method = type != null ? AccessTools.Method(type, "HandlePlaylistsBasedOnLocation") : null;
        if (method == null)
        {
            Logger.LogWarning("HandlePlaylistsBasedOnLocation not found.");
            return;
        }
        harmony.Patch(method, finalizer: new HarmonyMethod(typeof(QuieterPlugin), nameof(SwallowException)));
        Logger.LogInfo("PlaylistController error silenced.");
    }

    // Two things the game used to send only to its error tracker, now in LogOutput.log: a message it could not read and a message
    // its dispatcher refused. They only fire when something is wrong, and the first 100 of each are written.
    private void PatchProtocolErrors(Harmony harmony)
    {
        var errorMethod = AccessTools.Method(typeof(EntityHandler), "MessageRecvError");
        if (errorMethod != null)
            harmony.Patch(errorMethod, prefix: new HarmonyMethod(typeof(QuieterPlugin), nameof(LogReceiveError)));
        else
            Logger.LogWarning("EntityHandler.MessageRecvError not found.");

        var baseType = AccessTools.TypeByName("Copper.CopperDispatcher") ?? AccessTools.TypeByName("CopperDispatcher");
        var rejectionMethod = baseType != null ? AccessTools.Method(baseType, "RejectMessage") : null;
        if (rejectionMethod != null)
            harmony.Patch(rejectionMethod, prefix: new HarmonyMethod(typeof(QuieterPlugin), nameof(LogRejection)));
        else
            Logger.LogWarning("CopperDispatcher.RejectMessage not found.");
    }

    // Prefix of DeathWrapupStateMachine.EnterWaitingForStats: the window only opens with the numbers of this death.
    private static void ForgetPreviousDeath(DeathWrapupStateMachine __instance)
    {
        try
        {
            if (deathStatsField != null)
                deathStatsField.SetValue(__instance, false);
        }
        catch
        {
        }
    }

    // Prefix of EntityHandler.MessageRecvError: shows the exception that used to go only to the error tracker.
    // Order: bytes, sender, e.
    private static void LogReceiveError(object[] __args)
    {
        try
        {
            if (++receiveErrors > MaxLoggedProblems) return;
            var e = __args[2] as Exception;
            var text = "RECEIVE ERROR bytes=" + __args[0] + " sender=" + __args[1];
            if (e != null)
                text += " " + e.GetType().FullName + ": " + e.Message + Environment.NewLine + e.StackTrace;
            log.LogWarning(text);
        }
        catch
        {
        }
    }

    // Prefix of CopperDispatcher.RejectMessage: one line for each message the dispatcher refused.
    // Order: obj, key, methodName, info.
    private static void LogRejection(object[] __args)
    {
        try
        {
            if (++refusals > MaxLoggedProblems) return;
            log.LogWarning("REFUSED key=" + __args[1] + " method=" + __args[2]);
        }
        catch
        {
        }
    }

    // Returning null swallows the exception: Unity does not log it.
    private static Exception SwallowException(Exception __exception)
    {
        return null;
    }
}
