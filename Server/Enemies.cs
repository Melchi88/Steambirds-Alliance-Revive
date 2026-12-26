using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;

// Enemies of the server: AI, waves (encounters), bosses with AI phases and chat commands.
//
// How the client treats an enemy (checked in the decompiled code):
//  - the enemy spawns with SpawnUnitsBatch: GenericUnit prefab (9), the UnitConfig's templateHash, aiTeam (2) team
//    and the SERVER as authority. On the client it stays "submissive" and only follows the positions that arrive.
//  - the original game's AI was removed from the client (AI.cs and ModalAI.cs are empty). That is why it is built
//    here: plane flight (minimum/maximum speed and turn per second of the UnitConfig), aim and fire rate of the guns.
//  - position, velocity, rotation and health go in UpdateUnitsBatch 10 times per second
//    (FieldUpdate: POS 1, VEL 2, ROT 4, HEALTH 8; health goes as a fraction from 0 to 1).
//  - the shot is a GunFire (62326) with ownerId = the enemy's shortId and mountIndex = the gun's index in the UnitConfig.
//    The client creates the bullets; if they hit the player's plane, the client itself takes its health off
//    (the player's plane is authoritative on the client: BulletScript.IsCollisionAuthoritative).
//  - the player's bullet that hits an enemy becomes ServerReportBulletHit: Game calls TakeDamage and,
//    when health runs out, a KillUnitsBatch (DestroyedFromDamage) goes out and the client blows the enemy up.
//
// Files (reread by themselves when they change):
//  - BepInEx\units_config.txt, written by the Steambirds Quieter plugin 1.14.0 or newer: name, hash,
//    health, speed, turn and guns of each UnitConfig. Without it the server does not know the templateHash
//    (Mono's string.GetHashCode, which .NET 8 does not reproduce).
//  - enemies.json, in the server folder: enemy types and encounters (waves).
//    Without the file only the types registered in the code apply (the tutorial's).
//
// Chat commands in the game (the client sends them as SlashCommand): /enemies shows the list.
//
// Scripts (Tutorial): CreateFromScript creates a unit at a fixed point, with a group (to count
// who is still alive) and an area (rectangle of room tiles, see Ground). The area keeps the unit's flight
// inside the room; without an area the "arena" square of enemies.json applies.
// Extra behaviors for the script: "idle" (walls, chests, wrecks) and "escort" (an ally that
// follows the player or goes to a destination). "team": 1 puts the unit on the player's side (ally).
// "invulnerable" ignores damage; "opensAfterHitSeconds" makes a chest open after the first hit.
//
// Dungeons (Dungeons\DungeonServer.cs): the states of an AI file can give a shield ("shield": no damage for a while)
// and a visual effect ("effect": a configBinary "statefulEffects" name, sent in FieldUpdate EFFECTSTATE1 with
// the id MonoHash.StatefulEffectId), and summon units (Enemies.Summons.cs). The dungeon server also uses the one-unit calls (GetHealth, RemoveUnit,
// SetUnitInvulnerable, SetVisualEffect, IsAsleep).
public static partial class Enemies
{
    // ================================================================== constants

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const float Rad = MathF.PI / 180f;

    private const ushort MsgSpawnUnitsBatch = 45862;
    private const ushort MsgKillUnitsBatch = 45863;
    private const ushort MsgUpdateUnitsBatch = 45864;
    private const ushort MsgClientReceiveText = 14789;               // string text, byte type (0 = ServerSays)
    private const ushort MsgClientSetNumBossesRemaining = 18380;     // int count

    private const int PrefabGenericUnit = 9;     // prefab_table.txt: genericPrefabIndex=9
    private const int EnemyTeam = 2;       // Team.aiTeam (playerTeam 0, greenTeam 1, aiTeam 2)
    private const byte ReasonDestroyedByDamage = 10;  // KillReason.DestroyedFromDamage
    private const byte ReasonVanished = 11;             // KillReason.Fizzled
    private const byte ResultNone = 0;          // BulletHitResult.None
    private const byte ResultDamage = 1;            // BulletHitResult.Damage

    private const double TickInterval = 0.05;     // AI: 20 times per second
    private const double SendInterval = 0.1;     // UpdateUnitsBatch: 10 times per second
    private const int MaxEnemiesPerInstance = 140;   // what an instance starts with, until SetMaxEnemies

    // Margins of a room's area, in units: the edge wall takes up 3 units (one sub-cell).
    private const float DestMargin = 5f;
    private const float HardMargin = 4f;
    // A unit on a route moves on to the next point when it gets this close to the current one (world units).
    private const float RouteArrival = 6f;

    private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static readonly string[] Behaviors = { "chase", "circle", "charge", "turret", "patrol", "idle", "escort", "fixed", "kamikaze", "mine", "route", "drill" };

    // ================================================================== global data

    private static readonly Dictionary<long, Instance> instances = new Dictionary<long, Instance>();
    private static readonly Random rng = new Random();

    private static EnemiesConfig config = new EnemiesConfig();

    // Screen effects of enemies.json ("effects").
    public static ScreenEffects.Settings Effects => config.Effects ?? new ScreenEffects.Settings();
    private static bool configLoaded;

    // Types that a script registers in the code: they apply when enemies.json does not have a type with the same key.
    private static readonly Dictionary<string, EnemyType> defaultTypes = new Dictionary<string, EnemyType>(StringComparer.OrdinalIgnoreCase);
    private static DateTime configReadAt = DateTime.MinValue;

    private static Dictionary<string, GameUnit> catalog = new Dictionary<string, GameUnit>(StringComparer.Ordinal);
    private static DateTime catalogReadAt = DateTime.MinValue;
    private static bool warnedMissingCatalog;
    private static readonly Dictionary<string, GameUnit> resolvedTemplates = new Dictionary<string, GameUnit>();
    private static readonly HashSet<string> reportedFailures = new HashSet<string>();
    // The server's logger, for the units made while others are shown (formation pieces).
    private static Action<string, string> spawnLog = (_, _) => { };

    private static double nextFileCheck;
    private static int nextShortId = 100000;   // far from the ids of the plane (1000) and of the clouds (2000+)
    private static int tickErrors;

    // ================================================================== public entry points

    // Called once when the server starts: reads the catalog and enemies.json and shows what it found.
    public static void Start(Action<string, string> log)
    {
        lock (Game.Lock)
        {
            LoadCatalog(log);
            LoadAi(log);
            LoadConfig(log);
        }
    }

    // Program.cs reports it when it sends the SpawnUnitsBatch of the player's plane.
    // First time: the encounter configured for this server starts. After a death: the wave comes back.
    public static void PlayerPlaneSpawned(NetServer server, NetConnection connection, string role, double now,
        Action<string, string> log)
    {
        lock (Game.Lock)
        {
            Instance inst = GetInstance(server, connection, role, now);
            ResetSample(inst, connection);

            if (inst.Encounter == null)
            {
                EncounterConfig? encounter = PickEncounter(role);
                if (encounter == null)
                {
                    log("ENEMY", "[" + role + "] no active encounter for this server in enemies.json: no automatic enemies");
                    return;
                }
                StartEncounter(inst, encounter, now, log);
                return;
            }

            if (inst.WaveScheduled >= 0)
                inst.WaveScheduledFor = Math.Max(inst.WaveScheduledFor, now + 3.0);
        }
    }

    // Called by each server's UDP loop, several times per second.
    // Each instance only steps 20 times per second; updates go out 10 times per second.
    public static void Update(NetServer server, string role, double now, Action<string, string> log)
    {
        lock (Game.Lock)
        {
            spawnLog = log;
            try
            {
                if (now >= nextFileCheck)
                {
                    nextFileCheck = now + 2.0;
                    LoadCatalog(log);
                    LoadAi(log);
                    LoadConfig(log);
                }

                // Poison clouds hurt the enemies (Skills/CloudDamage.cs).
                CloudDamage.Update(now, log);

                // An instance with several players is in the dictionary once per player.
                foreach (Instance inst in instances.Values.Distinct().ToList())
                {
                    if (inst.Server != server) continue;
                    double step = now - inst.LastTick;
                    if (step < TickInterval) continue;
                    inst.LastTick = now;
                    foreach (NetConnection dead in inst.Members.Where(c => c.Status == NetConnectionStatus.Disconnected).ToList())
                    {
                        if (inst.Members.Count < 2) break;
                        inst.Members.Remove(dead);
                        inst.Tracks.Remove(dead.RemoteUniqueIdentifier);
                        if (inst.Connection == dead)
                        {
                            inst.Connection = inst.Members[0];
                            inst.Peer = inst.Connection.RemoteUniqueIdentifier;
                        }
                    }
                    if (inst.Connection.Status != NetConnectionStatus.Connected) continue;
                    UpdateInstance(inst, (float)Math.Min(0.25, step), now, log);
                }
            }
            catch (Exception e)
            {
                tickErrors++;
                if (tickErrors <= 20 || tickErrors % 50 == 0)
                {
                    string stack = (e.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim() ?? "";
                    log("ENEMY", "AI error (" + tickErrors + "): " + e.GetType().Name + ": " + e.Message + " | " + stack);
                }
            }
        }
    }

}
