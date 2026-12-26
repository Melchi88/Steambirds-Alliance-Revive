using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;

// Enemies: the catalog entries of the game's units and the running state of enemies, instances and players.
public static partial class Enemies
{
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
        public int IslandMax = -1;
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

    private sealed partial class Enemy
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
        // The look and the shot multipliers the AI asks for (Enemies.Look.cs). Null until a state asks for one.
        public SteambirdsAi.AiLookState? Look;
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
        // Its summoner entered an AI state with "despawnSummons": it goes away at the end of this tick (Enemies.Summons.cs, DoomSummons).
        public bool Doomed;
        // Its AI has "deathGuns" and it died (Enemies.DeathGuns.cs): when it goes for good (-1 = not dying) and the shots left to fire.
        public double DiesAt = -1;
        // Its health ran out once and its AI's downedState took over instead of the death (Enemies.Downed.cs).
        public bool Downed;
        public bool DeathGunsDone;
        // It blows up without its death guns or death summons: a state with selfDestruct and noDeathGuns, or sent away by its summoner with
        // explodeOnDespawn in its AI (Enemies.Summons.cs, KillDoomed).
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
        // Freezing units far from every pilot (Enemies.Freeze.cs). Frozen: it stands still and thinks and shoots nothing. AwakeSince: when it last became
        // awake (-1 = not counted yet, or asleep). FarSince: since when no pilot has been near its family (-1 = one is). HitAwakeUntil: a hit keeps its
        // family awake until then. NearPass: on a family root, the pass of UpdateFreezing in which a pilot was within the distance of one of its units.
        // FrozenSentAt: when the clients were last told where it stands.
        public bool Frozen;
        public double AwakeSince = -1;
        public double FarSince = -1;
        public double HitAwakeUntil;
        public int NearPass;
        public double FrozenSentAt;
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

        // Full stun (a Confuse at strength 1, the EMP of the bandit): no flight and no shots until this time (Enemies.Status.cs).
        public double StunUntil;
        // The status effects on this unit (Slow, Burn, Weaken...): null until the first one (Enemies.Status.cs, EnemyStatus.cs).
        public EnemyStatus? Status;
        // Slow and Confuse: the part of its speed the unit tells the clients (1 = all of it).
        public float VelScale = 1f;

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
    private sealed partial class Instance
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
        // The units that have a status effect on right now, so the tick only visits those (Enemies.Status.cs). Null until the first one.
        public List<Enemy>? Statused;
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
        // What the AI that chooses its pilot (Enemies.Targeting.cs) knows of this one: the gear score and the share of health, with the time they
        // were read.
        public int GearScore;
        public double GearAt = double.MinValue;
        public double HealthShare = 1.0;
        public double HealthAt = double.MinValue;
    }
}
