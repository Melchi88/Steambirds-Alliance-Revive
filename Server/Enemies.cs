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
// the id MonoHash.StatefulEffectId), and summon units (Enemies.Brains.cs). The dungeon server also uses the one-unit calls (GetHealth, RemoveUnit,
// SetUnitInvulnerable, SetVisualEffect, IsAsleep).
public static partial class Enemies
{
    // ================================================================== configuration (enemies.json)

    public sealed class EnemiesConfig
    {
        public bool ChatWarnings { get; set; } = true;
        // The gun mounts of a unit follow each other the way the game's config says (syncTo and syncOffset of the mount): a mount
        // starts its burst some time after the mount it follows reloads. Off = every mount fires on its own clock.
        public bool MountSync { get; set; } = true;
        // The elemental damage of a player's hit is multiplied by the enemy's weakness or resistance to that element, as the game's
        // unit files say (a flamer takes double from water and half from fire). Off = every enemy takes the element as it comes.
        public bool ElementalSusceptibility { get; set; } = true;
        // Enemies stop at the walls of the map (the closed sub-cells of a dungeon or of the tutorial, the wall lines of the open world)
        // and slide along them, instead of flying through. Off = they are only kept inside their room's area (Enemies.Walls.cs).
        public bool WallCollision { get; set; } = true;
        // Sparks, camera shake and banners the server asks the client for (ScreenEffects.cs).
        public ScreenEffects.Settings Effects { get; set; } = new ScreenEffects.Settings();
        public float GlobalHealthMultiplier { get; set; } = 1f;
        public ArenaConfig Arena { get; set; } = new ArenaConfig();
        public Dictionary<string, EnemyType> Types { get; set; } = new Dictionary<string, EnemyType>();
        public List<EncounterConfig> Encounters { get; set; } = new List<EncounterConfig>();
    }

    public sealed class ArenaConfig
    {
        public float CenterX { get; set; }
        public float CenterY { get; set; }
        public float Limit { get; set; } = 40f;
    }

    public sealed class EnemyType
    {
        // A shallow copy (the lists and arrays are shared, they are only read): the type of a unit that becomes another unit.
        public EnemyType Copy() => (EnemyType)MemberwiseClone();

        public string Name { get; set; } = "";
        public string Template { get; set; } = "auto:weak";
        public short Hash { get; set; }
        public string Behavior { get; set; } = "chase";
        public bool Boss { get; set; }
        public float Health { get; set; }
        public float MaxHealth { get; set; }
        public float HealthMultiplier { get; set; } = 1f;
        public float SpeedMultiplier { get; set; } = 1f;
        public float TurnMultiplier { get; set; } = 1f;
        public float FireRateMultiplier { get; set; } = 1f;
        public int DamageMultiple { get; set; } = 1;
        public float PreferredDistance { get; set; } = 12f;
        public float AggroRadius { get; set; } = 60f;
        // Behavior "kamikaze" (bombs that fly at the player) and "mine" (a bomb that stays where it was dropped): the unit dies
        // when it gets this close to the player. The explosion itself is whatever "onDeath" spawns in the dungeon map
        // (a short ring of bullets), so it can hurt. For a mine, pick a "visualEffect" ring (detectionZone_1..3) that matches.
        public float ContactRadius { get; set; } = 1.4f;
        public float ShotRange { get; set; }
        // Dungeons. The side it flies in from to its point: "v+", "v-", "u+" or "u-" (Shared\Maps\ArriveDirections.cs).
        // Empty = it appears where it was placed.
        public string Arrive { get; set; } = "";
        // How fast a unit with "arrive" flies before it slows down (0 = the map's "flyInSpeed", else 30).
        public float ArriveSpeed { get; set; }
        // The unit also shoots its guns that deal no damage, all the time it is awake: they only draw something (the fire
        // behind The Dig's turret missiles).
        public bool DrawsHarmlessGuns { get; set; }
        // The type of this map the unit goes for instead of the pilots (Enemies.Target.cs). Empty = the pilots.
        public string Attacks { get; set; } = "";
        // What each blast or shot on that unit takes from it: points, or a share of its maximum health (0.05 = 5 percent),
        // which wins when both are set.
        public float TargetDamage { get; set; }
        public float TargetDamageShare { get; set; }
        // Bullets per second one unit of this type may put out: 0 = the map's limit, -1 = no limit.
        public float MaxBulletsPerSecond { get; set; }
        public float AimLead { get; set; }
        public float FirstShotDelay { get; set; } = 1.5f;
        public bool FreeAim { get; set; }
        public bool HomingBullets { get; set; }
        // Behavior "route": name of a path of the map ("routes" of the dungeon file). The unit flies along it, point after point,
        // and starts again at the first one (a boss that circles a ring). Filled in by DungeonMapData from "routes".
        public string Route { get; set; } = "";
        // The route is flown once: from its first point to its last one, where the unit stays. Off: round and round.
        public bool RouteStops { get; set; }
        // The Dig. > 0: the drill follows this unit (a boss that backs down the tunnel). The drill does not stop for its
        // fight, it only waits when it gets this close behind; and the unit flies its route only while the drill is that
        // close, so it never runs off from it.
        public float DrillFollowDistance { get; set; }
        [JsonIgnore]
        public List<(float X, float Y)>? RoutePoints { get; set; }
        public List<int> Guns { get; set; } = new List<int>();

        // Team of the unit: 2 = enemy (Team.aiTeam), 1 = the player's ally (Team.greenTeam).
        public int Team { get; set; } = 2;
        // Ignores damage (allies, wrecks). The script also turns this on and off per group.
        public bool Invulnerable { get; set; }
        // Greater than 0: chest. The first hit starts the count and it opens (disappears exploding) after this time.
        public float OpensAfterHitSeconds { get; set; }
        // No area: flies free, without the arena square (an ally that goes from one room to another).
        public bool FreeRoam { get; set; }
        // true: the unit flies through the walls of the map (a ghost, a digger). The drill of The Dig always does.
        public bool PassesWalls { get; set; }
        // A part or an escort placed together with a boss: it counts as one of the boss's minions for the loot (Enemy.FromBoss).
        public bool BossMinion { get; set; }
        // Visual effect shown on the unit from the start (name of a configBinary "statefulEffects" entry, e.g.
        // "tankShield"). Sent in FieldUpdate EFFECTSTATE1; the id is MonoHash.StatefulEffectId(name).
        public string VisualEffect { get; set; } = "";
        // Status paint from the client's unit flags (FieldUpdate FIELDMASK_FLAGS), not a statefulEffects name.
        // "shielded" is the enemy shield: the client runs the shield shader on the unit's own art.
        public string StatusEffect { get; set; } = "";

        // Id of an AI file (ai\brains\<id>.json, made in the launcher's Enemy AI tab). Empty = the built-in "behavior" above.
        // A value that is not text (the old "ai" slot of the map editor) is ignored. Ignored when Formation names a
        // file that has its own leader AI: that formation overrides this.
        [JsonConverter(typeof(AiReferenceConverter))]
        public string Ai { get; set; } = "";

        // Id of a formation file (ai\formations). When set, this unit is born with every piece of that formation and
        // the leader runs that file's leader AI, ahead of Ai. Empty = the formation the AI names, or the one bound to
        // the unit when the AI is generic. The map editor does not keep this and Ai both set.
        public string Formation { get; set; } = "";

        // Death wreck (Enemies.Wrecks.cs). Empty DeathUnit = the normal explosion. DeathSequence lines are "SECONDS EFFECT".
        public string DeathUnit { get; set; } = "";
        public float DeathSeconds { get; set; }
        public string[]? DeathSequence { get; set; }
        public string DeathEffect { get; set; } = "";
        public byte DeathState { get; set; }
    }

    // Reads the "ai" field as an id; anything that is not text is skipped instead of making the whole type unreadable.
    public sealed class AiReferenceConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String) return (reader.GetString() ?? "").Trim();
            reader.Skip();
            return "";
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value);
        }
    }

    public sealed class EncounterConfig
    {
        public string Name { get; set; } = "";
        public string Server { get; set; } = "tutorial";
        public bool Active { get; set; } = true;
        public float StartAfterSeconds { get; set; } = 5f;
        public bool Repeat { get; set; }
        public float RepeatInterval { get; set; } = 10f;
        public bool RestartWaveOnDeath { get; set; } = true;
        public string FinalMessage { get; set; } = "";
        public List<WaveConfig> Waves { get; set; } = new List<WaveConfig>();
    }

    public sealed class WaveConfig
    {
        public string Name { get; set; } = "";
        public float DelayBeforeSeconds { get; set; } = 4f;
        public string Message { get; set; } = "";
        public List<GroupConfig> Groups { get; set; } = new List<GroupConfig>();
    }

    public sealed class GroupConfig
    {
        public string Type { get; set; } = "";
        public int Count { get; set; } = 1;
        public float Distance { get; set; } = 28f;
        public float? X { get; set; }
        public float? Y { get; set; }
        public float Spread { get; set; } = 6f;
    }

    // ================================================================== catalog (units_config.txt)

    private sealed class GameUnit
    {
        public string Name = "";
        public short Hash;
        public int Tier;
        public float MaxHp;
        public float VelMin;
        public float VelMax;
        public float Turn;
        public float Radius;
        public bool Capsule;
        public float SpawnDuration;
        public bool Wall;
        public bool Player;
        public bool Boss;
        public int IslandMin = -1;
        public string Art = "";
        public bool Synthetic;
        public readonly List<GameGun> Guns = new List<GameGun>();

        // Which mount follows which (null = none does). Built the first time an enemy of this unit fires.
        public SteambirdsAi.MountSyncPlan? SyncPlan;
        public bool SyncPlanBuilt;

        public bool Armed => Guns.Any(a => a.Damage > 0f);
    }

    private sealed class GameGun
    {
        public int Index;
        public string Name = "";
        public int Mode;          // FireMode: 0 Aimed, 1 ArcRight, 2 ArcLeft, 3 Hose, 5 Sprinkler, 6 SprinklerTurnback, 7 JustShootDammit
        public float Angle;      // mountAngle, relative to the front of the unit
        public float Arc;        // firingArc
        public float FireRate;    // rof: shots per second inside the burst
        public int Burst;        // burst: shots per charge
        public float Reload;     // cooldown: wait after the last shot of the charge
        public float Damage;
        public float Speed;
        public float Duration;
        public float Range;
        public int Multi;         // multiBullets: bullets per shot (each one uses a bullet id)
        // Spread of the bullets and sprinkler turning from the game's gun mount config. Null = data exported by an older plugin.
        public SteambirdsAi.GunPattern? Pattern;
    }

    // ================================================================== state

    private sealed class GunState
    {
        public GameGun Model = null!;
        public int Ammo;
        public double NextShot;
        public double ReloadUntil;
        public float Turn = float.NaN;    // where a sprinkler mount points now (NaN = it has not fired yet)
        public bool Reverse;              // SprinklerTurnback: it is turning back
        public float Aim = float.NaN;      // last shot angle (relative to the unit's front), for the visual turret
        public double AimAt;               // when that shot was fired
        public float SentAim = float.NaN;  // angle the clients were last told (FIELDMASK_GUNS)
    }

    private sealed class Enemy
    {
        public int ShortId;
        public string TypeKey = "";
        public EnemyType Type = null!;
        public GameUnit Model = null!;
        public bool FromWave;
        public bool Boss;

        public float X;
        public float Y;
        public float Rot;
        // Degrees the body is turned on top of the heading its formation gives it (the spinRate of its AI state).
        public float SpinAngle;
        // Heading a glued formation piece or a thrown unit moves on when it is not the way it faces. Null = Rot.
        public float? Course;
        // Heading of a slide this tick (a move that spins the body while it flies straight, AiMotion.Slide): the client is told
        // this way of moving, not the way the spinning body points, or it pushes the unit around a turning line between updates.
        // Null = not sliding. Course wins when both are set.
        public float? SlideCourse;
        // Flying a course move this tick: Course is its heading, and no room, wall or neighbour holds it.
        public bool OnCourse;
        // Where the summon line that made it said it lands (AiSummonEntry.To), for the toss move; and whether it is in the air.
        public bool HasSpot;
        public float SpotX, SpotY;
        public bool Thrown;
        // Born to be thrown (its AI starts with toss: a grenade, a missile): it pushes nobody, in the air or on the ground.
        public bool Lobbed;
        public float Vel;
        public float HomeX;
        public float HomeY;

        public float Health;
        public float MaxHp;
        public float VelMin;
        public float VelMax;
        public float MaxTurn;

        public string Behavior = "chase";
        // Running AI file (null = the built-in behavior above). See Enemies.Brains.cs.
        public SteambirdsAi.AiRuntime? Ai;
        public double LastDamagedAt = -1;
        // Health actually taken from this enemy by each player (peer id), for the after-fight "your damage: X%".
        public readonly Dictionary<long, float> DamageBy = new Dictionary<long, float>();
        // Mount indexes the type allows (empty = all). An AI state can narrow it with fire.guns.
        public List<int> ActiveGuns = new List<int>();
        public readonly List<GunState> Guns = new List<GunState>();
        // The mount clocks were started (the unit woke up): see TickMounts.
        public bool MountsSynced;
        // Which gun has the turn, for an AI state with fire.oneAtATime (see Fire).
        public readonly SteambirdsAi.AiGunTurns GunTurns = new SteambirdsAi.AiGunTurns();
        public bool Homing;
        // The unit that summoned this one (an AI state with "summon"): counted by the "summonsAtMost" condition.
        public Enemy? Summoner;
        // Made by a boss or an event boss, or by one of its minions: a summon, a piece of its formation, a part that came with it, or a
        // unit its death left. Its kill only drops health and steam packs (items.json "bossMinionLoot"), unless it is a boss itself.
        public bool FromBoss;
        // A summon of any unit, a piece of a formation, or a unit a map or a dungeon made for another one. Same loot rule as a boss
        // minion: killing a leader with five pieces would otherwise drop five lots of loot.
        public bool MadeByOther;
        public bool IsBoss => Boss || Model.Boss;
        public bool IsBossMinion => (FromBoss || MadeByOther) && !IsBoss;
        // Its summoner entered an AI state with "despawnSummons": it goes away at the end of this tick (Enemies.Brains.cs, DoomSummons).
        public bool Doomed;
        // Its AI has "deathGuns" and it died (Enemies.DeathGuns.cs): when it goes for good (-1 = not dying) and the shots left to fire.
        public double DiesAt = -1;
        // Its health ran out once and its AI's downedState took over instead of the death (Enemies.Downed.cs).
        public bool Downed;
        public bool DeathGunsDone;
        // It blows up without its death guns or death summons: a state with selfDestruct and noDeathGuns, or sent away by its summoner with
        // explodeOnDespawn in its AI (Enemies.Brains.cs, KillDoomed).
        public bool NoDeathGuns;
        public List<(double At, GunState Gun)>? DeathShots;
        // When this summon dies after its summoner (-1 = the summoner is alive, or its AI does not take its summons with it):
        // KillOrphanedSummons.
        public double OrphanDiesAt = -1;
        // The unit name and the role a summon or a formation piece was given, so "summonsAtMost" can count one kind.
        public string SummonUnit = "";
        public string SummonRole = "";
        // The slot of a ring summon (AiSummonEntry.IsRing) this unit holds, -1 when it was not placed on a ring.
        public int RingSlot = -1;
        // The formation this unit belongs to (Enemies.Formations.cs). PartIndex >= 0 means it is glued to the leader.
        private FormationState? formation;
        public FormationState? Formation { get => formation; set => formation = value; }
        public int PartIndex = -1;
        public string FormationMemberId = "";
        public SteambirdsAi.FormationSlot? FormationSlot;
        // A formation link took the shield off. The AI is not allowed to put it back.
        public bool ShieldSuppressed;
        // The words the formation is telling this piece now (signal links): the "signaled" condition of its AI.
        public readonly HashSet<string> Signals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Born of a unit whose type turned its formation off: it brings none, whatever it turned into.
        public bool Alone;
        // Formation pieces this new unit gets when it is first shown; they count against the unit limit meanwhile.
        public int PiecesDue;
        // A death wreck (Enemies.Wrecks.cs): stands still, plays instant effects, then is destroyed.
        public bool Wreck;
        public byte State;
        public List<(double At, string Effect)>? PendingEffects;
        // The leader of the group this unit escorts (open world groups): the "orbitLeader" move circles it. Null = none.
        public Enemy? Leader;
        // Next point of the route (behavior "route").
        public int RouteIndex = -1;
        // A route flown once ("routeStops") that reached its last point.
        public bool RouteDone;

        // A unit that became another unit (Enemies.Become.cs) is taken away from every client and shown again as the new one when this
        // time comes: until then no player is told about it and no update is sent. RespawnPending: the spawn is still to be sent.
        public double HiddenUntil;
        public bool RespawnPending;

        // Known to every player of the instance at any distance, past the view radius (an event boss of the open world:
        // Enemies.Interest.cs, SetAlwaysKnown).
        public bool AlwaysKnown;

        public int Team = EnemyTeam;
        public string Group = "";
        public Ground.Rect? Area;
        public bool FreeRoam;
        public bool Invulnerable;
        public double HitAt = -1;
        public bool HasDest;
        // A "drill" unit (The Dig) flies at DestX/DestY at its top speed, or stands still while the dungeon holds it (DungeonServer.Drill.cs).
        public bool DrillHold;
        public float DestX;
        public float DestY;
        // Flying in to Home (a unit type with "arrive"), then it fights from there.
        public bool Arriving;
        public float ArriveSpeed;
        // The unit this one goes for right now (its type "attacks" it); null = the pilots. Set each tick.
        public Enemy? AttackTarget;
        // A repair drone: health its shots restore on that unit per second, and how much of its own health each restored
        // point costs (0 = the shots heal and the drone keeps its health). Set by the dungeon while it should be shooting.
        public float ShotHealPerSecond;
        public float ShotHealCost;
        // Flying straight to a point to vanish there (the repair drone, once the drill is full): the start of the drill's route.
        public bool Departing;
        public float DepartX;
        public float DepartY;
        // This unit's own bullet limit (a position of a map): 0 = its type's, -1 = none.
        public float BulletLimit;
        public double LastHealedAt = -1;

        public int BulletCounter = 1;
        public int Shots;
        public double SpawnedAt;
        public double ActiveAt;
        // First tick the unit was awake and active (-1 = not yet): the clock of its AI's durationSeconds (LifetimeOver).
        public double LifeStartedAt = -1;
        public bool Aggro;
        // Pre-placed by the script: idle in place, with no target, until the script wakes the group, the player
        // reaches WakeRadius (0 = only by the script or by a hit) or someone in the group takes a hit.
        public bool Asleep;
        public float WakeRadius;
        // Flying out of a boss fight, and asleep since it got out of one (Enemies.KeepOut.cs).
        public bool Fleeing;
        public bool Resting;
        public float OrbitDirection = 1f;
        public bool Charging = true;
        public double ManeuverChangeAt;
        public float PatrolX;
        public float PatrolY;
        public double NextPatrol;
        public bool HealthChanged = true;
        public double LastHealthSent;

        // Shield of an AI state: no damage until this time (the AI renews it every tick while the shield is up).
        public double ShieldUntil;
        // Visual effect (FieldUpdate EFFECTSTATE1): current id, the id outside shields and "send it again".
        public short EffectId;
        // Unit flags (FieldUpdate FIELDMASK_FLAGS). Bit 0x800 is the enemy shield paint (EffectType.Shielded).
        public uint StatusFlags;
        // The clients have not been told the current flags yet (including a change back to 0).
        public bool FlagsChanged;
        // Behavior "mine": false while dormant. It arms itself once no player is inside its contact radius, so a mine
        // that is dropped on top of a player (or a player that spawns on it) does not go off by itself.
        public bool Armed;
        public short BaseEffect;
        public bool EffectChanged;
        // The second visual effect (EFFECTSTATE2): an AI state's "effect2", shown together with the one above, a shield's look included.
        public short EffectId2;
        public bool Effect2Changed;

        // Stun (EMP of the bandit): no flight and no shots until this time (Enemies.Allies.cs).
        public double StunUntil;

        // Units of the player created by ServerSpawnGreenTeamAlly (turrets, mines): see Enemies.Allies.cs.
        public int AllyKind;
        public long OwnerPeer;
        // Short id of the owner's plane: sent as parentShortId so the client puts the unit in the plane's family
        // (the engineer's "teleportToTurret" maneuver looks for units of the same family). Every player of the instance knows the
        // owner's plane by this id (PlaneSpawn.NewPlaneShortId), so the unit joins the owner's family on every screen.
        public int OwnerShortId;
        public double ExpiresAt;
        // A /guntest unit (Enemies.GunTest.cs): seconds between its bursts; 0 = not a test unit.
        public float GunTestLoop;
    }

    // A player (one connection) with their enemies. In the tutorial each player has their own instance.
    private sealed class Instance
    {
        public long Peer;
        // Units that went off on a player (bombs, mines) and whose death the dungeon server has not read yet.
        public readonly HashSet<int> SelfDestructed = new HashSet<int>();
        // Harmless bullets in the air that end at the first player they reach (Enemies.Tracers.cs).
        public readonly List<TracerShot> Tracers = new List<TracerShot>();
        // Units that vanished by their own AI ("despawn"): not a death (TakeDespawned).
        public readonly HashSet<int> Despawned = new HashSet<int>();
        // Units that died (not vanished) with an AI that leaves units where it dies: SummonOnDeath creates them on the next tick.
        public readonly List<Enemy> DeathSummonsDue = new List<Enemy>();
        public NetServer Server = null!;
        public NetConnection Connection = null!;
        public string Role = "";

        public EncounterConfig? Encounter;
        public int CurrentWave = -1;
        public int WaveScheduled = -1;
        public double WaveScheduledFor;
        public bool Done;

        public readonly Dictionary<int, Enemy> Enemies = new Dictionary<int, Enemy>();
        // Most living enemies at once (a dungeon raises it to fit its map, the open world to fit its density: SetMaxEnemies).
        public int MaxEnemies = MaxEnemiesPerInstance;
        public double LastTick;
        public double LastSend;

        // Players that share this instance (a dungeon with several players). Connection/Peer are the first of them:
        // everything the instance sends goes to all of them.
        public readonly List<NetConnection> Members = new List<NetConnection>();
        public readonly Dictionary<long, PlayerTrack> Tracks = new Dictionary<long, PlayerTrack>();

        // Interest radius (Enemies.Interest.cs): with Filtering on, each player only knows the units near their plane;
        // Known holds, per player (peer id), the short ids the client has been told about. Off = everybody knows everything.
        public bool Filtering;
        public readonly Dictionary<long, HashSet<int>> Known = new Dictionary<long, HashSet<int>>();
        // Dungeons: per player (peer id), the groups of units that player's client must not know (the rooms the plane is not in).
        public readonly Dictionary<long, HashSet<string>> Hidden = new Dictionary<long, HashSet<string>>();
        // Per player (peer id), the unit the client's quest pointer shows (Enemies.Guidance.cs). Always known to that player.
        public readonly Dictionary<long, int> Guidance = new Dictionary<long, int>();

        // The player the AI is looking at right now: the nearest live one for each enemy (see FocusNearest).
        public bool HasPlayer;
        public bool PlayerAlive;
        public bool PlayerWasAlive;
        public int PlayerShortId;
        public long FocusPeer;
        public float PlayerX;
        public float PlayerY;
        public float PlayerVX;
        public float PlayerVY;
        // The bullet limit of the map (null = the host's setting, dungeons.json).
        public float? BulletLimit;

        public int Kills;
        public int BossesSent = -1;

        // The player's current room (script): wave enemies and commands spawn and fly inside it.
        public Ground.Rect? DefaultArea;

        // Is there a wall at this world point? Set by the server of the map (Enemies.SetWallTest); null = no walls known.
        public Func<float, float, bool>? SolidAt;

        // Units by cell of 4 units, rebuilt each AI tick (Enemies.Near.cs). Lists are reused.
        public readonly Dictionary<long, List<Enemy>> Near = new Dictionary<long, List<Enemy>>();
        public bool NearReady;

        // The boss fights ordinary enemies keep out of (Enemies.KeepOut.cs).
        public IReadOnlyList<KeepOutZone> KeepOut = NoZones;
        public float KeepOutDistance;
        public IReadOnlySet<string> KeepOutExempt = NoGroups;
        public IReadOnlySet<string> KeepOutRoamingBosses = NoGroups;
        public float KeepOutWakeRadius;
    }

    // Position of one player of the instance, with the velocity estimated from samples (lead aim).
    private sealed class PlayerTrack
    {
        public long Peer;
        public bool Has;
        public bool Alive;
        public int ShortId;
        public float X;
        public float Y;
        public float VX;
        public float VY;
        public bool HasSample;
        public float SampleX;
        public float SampleY;
        public double SampleAt;
    }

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

    // Game calls it on receiving ServerReportBulletHit or ServerReportUnitDamage.
    // Returns null if the target is not a server enemy; otherwise, a short text for the hit's log.
    public static string? TakeDamage(NetConnection? connection, int target, float damage, double now, Action<string, string> log)
    {
        if (connection == null) return null;

        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return null;
            if (!inst.Enemies.TryGetValue(target, out Enemy? enemy)) return null;

            if (!float.IsFinite(damage) || damage <= 0f) return "enemy " + Describe(enemy) + " no damage";

            // A shot at someone who was waiting: the whole group wakes up.
            if (enemy.Asleep) WakeGroupInternal(inst, enemy, now);

            // Chest: the first hit starts opening it; health does not change (UpdateInstance opens it at the right time).
            if (enemy.Type.OpensAfterHitSeconds > 0f)
            {
                if (enemy.HitAt < 0)
                {
                    enemy.HitAt = now;
                    log("ENEMY", inst.Role + " " + Describe(enemy) + " hit: opens in " + Num(enemy.Type.OpensAfterHitSeconds) + "s");
                }
                return "bau " + Describe(enemy) + " opening";
            }

            if (enemy.Invulnerable) return "enemy " + Describe(enemy) + " invulnerable";
            if (now < enemy.ShieldUntil) return "enemy " + Describe(enemy) + " with a shield";

            // Only the health that was really left counts (the last shot does not get credit for overkill).
            float dealt = Math.Min(damage, Math.Max(0f, enemy.Health));
            long attacker = connection.RemoteUniqueIdentifier;
            enemy.DamageBy[attacker] = (enemy.DamageBy.TryGetValue(attacker, out float before) ? before : 0f) + dealt;

            enemy.Health -= damage;
            enemy.LastDamagedAt = now;
            enemy.HealthChanged = true;

            if (enemy.Health <= 0f && GoDown(enemy, now))
            {
                log("ENEMY", inst.Role + " " + Describe(enemy) + " shot down: goes to its downed state instead of dying");
                return "enemy " + Describe(enemy) + " shot down, its AI keeps it";
            }

            if (enemy.Health <= 0f)
            {
                enemy.Health = 0f;
                if (enemy.Team == EnemyTeam) inst.Kills++;
                if (!string.IsNullOrWhiteSpace(enemy.Type.DeathUnit)) LeaveWreck(inst, enemy, now, log);
                Remove(inst, new List<Enemy> { enemy }, ReasonDestroyedByDamage, ResultDamage, now);
                log("ENEMY", inst.Role + " " + Describe(enemy) + " destroyed at (" + Num(enemy.X) + ", " + Num(enemy.Y) +
                    ") after " + enemy.Shots + " shot(s) | kills: " + inst.Kills +
                    ", left " + inst.Enemies.Count);
                if (enemy.Boss)
                {
                    Warn(inst, enemy.Type.Name + " was defeated!");
                    foreach (NetConnection member in inst.Members.ToList()) ScreenEffects.BossDeathShake(inst.Server, member);
                }
                // Progression (Progression/PilotProgression.cs): plane XP, "on kill" skills and the after-fight text
                // of the bosses. Only real enemies (the AI's team); script allies give no XP.
                // With several players in the instance, every one of them gets the XP and their own loot bags.
                if (enemy.Team == EnemyTeam)
                {
                    // Open world: the kill may drop a dungeon carrier (World/WorldServer.CarrierDrops.cs), once per enemy.
                    if (inst.Role.Trim('[', ']') == WorldServer.Role)
                        WorldServer.EnemyKilled(connection, enemy.X, enemy.Y, enemy.Boss || enemy.Model.Boss, enemy.Model.Wall,
                            enemy.Summoner != null, now, log);
                    float totalDamage = enemy.DamageBy.Values.Sum();
                    foreach (NetConnection member in inst.Members.ToList())
                    {
                        // This player's share of the damage taken by the enemy (the killer gets all of it if nothing was recorded).
                        float share = totalDamage > 0f
                            ? (enemy.DamageBy.TryGetValue(member.RemoteUniqueIdentifier, out float mine) ? mine : 0f) / totalDamage
                            : (member == connection ? 1f : 0f);
                        bool lootAllowed = PilotProgression.EnemyKilled(inst.Server, member, inst.Role.Trim('[', ']'), enemy.Model.Name, enemy.Model.Hash,
                            enemy.Model.Tier, enemy.Model.MaxHp, enemy.Boss || enemy.Model.Boss, enemy.ShortId, enemy.X, enemy.Y, share, now);
                        // Loot (Items/LootDrops.cs and the loot_tables folder): bags where the enemy fell.
                        // A boss only drops loot for players who did at least the minimum share of the damage.
                        if (lootAllowed)
                        {
                            LootDrops.EnemyKilled(inst.Server, member, inst.Role.Trim('[', ']'), enemy.Model.Name, enemy.Model.Tier,
                                enemy.IsBoss, enemy.X, enemy.Y, now, log, enemy.IsBossMinion);
                            // Pub quests (Quests/QuestHandler.cs): kill goals and the items of collect goals.
                            QuestHandler.EnemyKilled(inst.Server, member, enemy.Model.Name, enemy.X, enemy.Y, now, inst.Members);
                        }
                    }
                }
                // Formation links (a train's tip taking the rest with it, a shield dropping) run on the next tick: UpdateFormations.
                return "enemy " + Describe(enemy) + " DESTROYED";
            }

            return "enemy " + Describe(enemy) + " health " + Num(enemy.Health) + "/" + Num(enemy.MaxHp);
        }
    }

    // Area damage of a skill cloud (Skills/CloudDamage.cs): every enemy of the instance of this player whose body touches
    // the circle loses "damage" health. Returns how many enemies were hit. The kill, XP and loot go through TakeDamage.
    // beforeHit(enemy id, x, y, dies) comes before the damage of each enemy that takes it (not the shielded ones).
    public static int DamageArea(NetConnection? connection, float x, float y, float radius, float damage, double now,
        Action<string, string> log, Action<int, float, float, bool>? beforeHit = null)
    {
        if (connection == null || damage <= 0f) return 0;

        List<(int Id, float X, float Y, bool Takes, bool Dies)> targets;
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            targets = new List<(int, float, float, bool, bool)>();
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Team != EnemyTeam || enemy.Invulnerable || enemy.Type.OpensAfterHitSeconds > 0f) continue;   // chests do not open by poison
                float dx = enemy.X - x;
                float dy = enemy.Y - y;
                float reach = radius + Math.Max(0f, enemy.Model.Radius);
                if (dx * dx + dy * dy <= reach * reach) targets.Add((enemy.ShortId, enemy.X, enemy.Y, now >= enemy.ShieldUntil, enemy.Health <= damage));
            }
        }

        int hit = 0;
        foreach (var target in targets)
        {
            if (target.Takes) beforeHit?.Invoke(target.Id, target.X, target.Y, target.Dies);
            if (TakeDamage(connection, target.Id, damage, now, log) != null) hit++;
        }
        return hit;
    }

    // Chat SlashCommand. Returns false if the command is not an enemy one (Game only logs it).
    public static bool Command(NetServer server, NetConnection? connection, string role, List<string> pieces, double now,
        Action<string, string> log)
    {
        if (connection == null || pieces.Count == 0) return false;
        string command = pieces[0].Trim().ToLowerInvariant();
        string? arg = pieces.Count > 1 ? pieces[1].Trim() : null;

        lock (Game.Lock)
        {
            Instance inst;
            switch (command)
            {
                case "/enemies":
                case "/enemyhelp":
                    inst = GetInstance(server, connection, role, now);
                    Reply(inst, "Commands: /wave N, /next, /boss, /enemy TYPE [count], /spawn TEMPLATE [count], " +
                        "/clear, /reset, /encounter [name], /types, /catalog [filter], /brains, /wreck UNIT [seconds] [effect|none] [state], /guntest UNIT [MOUNT] [seconds]");
                    Reply(inst, "Tutorial: /step N, /portal, /restart (help: /tutorialhelp)");
                    Reply(inst, "Now: " + StateText(inst));
                    break;

                case "/wave":
                {
                    inst = GetInstance(server, connection, role, now);
                    EncounterConfig? encounter = inst.Encounter ?? PickEncounter(role);
                    if (encounter == null || encounter.Waves.Count == 0) { Reply(inst, "No encounter with waves for this server."); break; }
                    if (!int.TryParse(arg, NumberStyles.Integer, Inv, out int number) || number < 1 || number > encounter.Waves.Count)
                    {
                        Reply(inst, "Use /wave N (from 1 to " + encounter.Waves.Count + ").");
                        break;
                    }
                    JumpToWave(inst, encounter, number - 1, now);
                    Reply(inst, "Wave " + number + " in 1 second.");
                    break;
                }

                case "/next":
                {
                    inst = GetInstance(server, connection, role, now);
                    EncounterConfig? encounter = inst.Encounter ?? PickEncounter(role);
                    if (encounter == null || encounter.Waves.Count == 0) { Reply(inst, "No encounter with waves for this server."); break; }
                    int next = inst.WaveScheduled >= 0 ? inst.WaveScheduled : inst.CurrentWave + 1;
                    if (next >= encounter.Waves.Count) next = 0;
                    JumpToWave(inst, encounter, next, now);
                    Reply(inst, "Wave " + (next + 1) + " in 1 second.");
                    break;
                }

                case "/boss":
                {
                    inst = GetInstance(server, connection, role, now);
                    EncounterConfig? encounter = inst.Encounter ?? PickEncounter(role);
                    if (encounter == null || encounter.Waves.Count == 0) { Reply(inst, "No encounter with waves for this server."); break; }
                    int index = encounter.Waves.Count - 1;
                    for (int i = 0; i < encounter.Waves.Count; i++)
                    {
                        if (encounter.Waves[i].Groups.Any(g => config.Types.TryGetValue(g.Type, out var t) && t.Boss)) { index = i; break; }
                    }
                    JumpToWave(inst, encounter, index, now);
                    Reply(inst, "Boss wave (" + (index + 1) + ") in 1 second.");
                    break;
                }

                case "/enemy":
                case "/spawn":
                {
                    inst = GetInstance(server, connection, role, now);
                    if (string.IsNullOrEmpty(arg))
                    {
                        Reply(inst, command == "/spawn" ? "Use /spawn TEMPLATENAME [count]" : "Use /enemy TYPE [count]. Types: " +
                            string.Join(", ", config.Types.Keys));
                        break;
                    }
                    int count = 1;
                    if (pieces.Count > 2) int.TryParse(pieces[2], NumberStyles.Integer, Inv, out count);
                    count = Math.Clamp(count, 1, 20);

                    string key;
                    EnemyType? type;
                    if (command == "/spawn")
                    {
                        key = "spawn:" + arg;
                        type = new EnemyType { Name = arg, Template = arg, Behavior = "chase", FreeAim = true };
                    }
                    else
                    {
                        key = arg;
                        type = GetEnemyType(arg) ?? TypeFromAi(arg, out key);
                        if (type == null) type = TypeFromUnit(arg, out key);
                        if (type == null)
                        {
                            Reply(inst, "Type '" + arg + "' does not exist. It can be a type of enemies.json, an AI id " +
                                "(ai_ambassador, ambassador, time_ghost_ai) or a unit with an AI made for it (clockboss, ufo). " +
                                "Use /spawn for a unit with no AI. Types: " +
                                string.Join(", ", config.Types.Keys));
                            break;
                        }
                    }

                    var added2 = new List<Enemy>();
                    float angle = (float)(rng.NextDouble() * 360.0);
                    for (int i = 0; i < count; i++)
                    {
                        PositionNearPlayer(inst, angle + i * (360f / count), 20f, out float x, out float y);
                        Enemy? enemy = CreateEnemy(inst, key, type, x, y, false, now, log);
                        if (enemy == null) continue;
                        enemy.FreeRoam |= InOpenWorld(inst);
                        added2.Add(enemy);
                    }
                    SendSpawns(inst, added2, now);
                    Reply(inst, added2.Count > 0
                        ? added2.Count + "x " + Describe(added2[0]) + " (health " + Num(added2[0].MaxHp) + ")"
                        : "Could not create: " + FailureReason(type));
                    break;
                }

                case "/clear":
                {
                    inst = GetInstance(server, connection, role, now);
                    int total = inst.Enemies.Count;
                    Remove(inst, inst.Enemies.Values.ToList(), ReasonVanished, ResultNone, now);
                    inst.WaveScheduled = -1;
                    inst.Done = true;
                    Reply(inst, total + " enemy(ies) removed. Waves stopped: /reset or /wave N.");
                    break;
                }

                case "/reset":
                {
                    inst = GetInstance(server, connection, role, now);
                    EncounterConfig? encounter = inst.Encounter ?? PickEncounter(role);
                    if (encounter == null) { Reply(inst, "No encounter for this server."); break; }
                    StartEncounter(inst, encounter, now, log);
                    break;
                }

                case "/encounter":
                {
                    inst = GetInstance(server, connection, role, now);
                    if (string.IsNullOrEmpty(arg))
                    {
                        Reply(inst, "Encounters: " + string.Join(", ", config.Encounters.Select(e =>
                            e.Name + " (" + e.Server + (e.Active ? "" : ", off") + ", " + e.Waves.Count + " waves)")));
                        break;
                    }
                    EncounterConfig? encounter = config.Encounters.FirstOrDefault(e => string.Equals(e.Name, arg, StringComparison.OrdinalIgnoreCase));
                    if (encounter == null) { Reply(inst, "Encounter '" + arg + "' does not exist."); break; }
                    StartEncounter(inst, encounter, now, log);
                    break;
                }

                case "/types":
                {
                    inst = GetInstance(server, connection, role, now);
                    foreach (var pair in config.Types)
                    {
                        GameUnit? model = Resolver(pair.Value, out string reason);
                        Reply(inst, pair.Key + ": " + (model == null ? "NO TEMPLATE (" + reason + ")" : ModelText(model)) +
                            " | " + pair.Value.Behavior + (pair.Value.Boss ? ", boss" : ""));
                    }
                    break;
                }

                case "/brains":
                {
                    inst = GetInstance(server, connection, role, now);
                    ReplyBrains(inst);
                    break;
                }

                case "/guntest":
                {
                    inst = GetInstance(server, connection, role, now);
                    GunTestCommand(inst, pieces, now, log);
                    break;
                }

                case "/wreck":
                {
                    inst = GetInstance(server, connection, role, now);
                    WreckCommand(inst, pieces, now, log);
                    break;
                }

                case "/catalog":
                {
                    inst = GetInstance(server, connection, role, now);
                    if (catalog.Count == 0) { Reply(inst, "Empty catalog: " + CatalogPath() + " does not exist yet."); break; }
                    var foundAll = catalog.Values
                        .Where(u => u.Armed && !u.Wall && !u.Player)
                        .Where(u => string.IsNullOrEmpty(arg) || u.Name.Contains(arg, StringComparison.OrdinalIgnoreCase))
                        .OrderBy(u => u.MaxHp).ThenBy(u => u.Name, StringComparer.Ordinal)
                        .ToList();
                    Reply(inst, foundAll.Count + " armed unit(s)" + (string.IsNullOrEmpty(arg) ? "" : " with '" + arg + "'") +
                        (foundAll.Count > 15 ? " (showing 15; use /catalog FILTER)" : "") + ":");
                    foreach (GameUnit unit in foundAll.Take(15)) Reply(inst, ModelText(unit));
                    break;
                }

                default:
                    return false;
            }

            log("COMMAND", "[" + role + "] " + string.Join(" ", pieces));
            return true;
        }
    }

}
