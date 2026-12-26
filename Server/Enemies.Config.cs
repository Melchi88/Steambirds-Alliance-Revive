using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;

// Enemies: the classes of enemies.json (types, waves, groups, encounters).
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

    public sealed partial class EnemyType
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
}
