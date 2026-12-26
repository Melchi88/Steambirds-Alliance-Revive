using SteambirdsShared;

namespace SteambirdsAi;

// A small flight arena where an AI runs against a scripted player plane. Headless: the launcher only draws it.
// The movement and the AI are the server's code (AiMotion, AiRuntime); the guns repeat Enemies.Fire (burst, reload, arcs).
// The arena holds the edited unit ("Main"), optionally the leader of its group, and the units the AI summons; each one is an AiSimUnit.
public sealed partial class AiSim
{
    // The most summoned units alive at once (a summon loop would otherwise fill the arena).
    public const int MaxSummons = 40;
    // Seconds a destroyed summon stays on screen (as a wreck) before it is gone.
    private const double WreckSeconds = 1.0;

    private readonly List<string> events = new List<string>();
    private readonly List<AiSimUnit> units = new List<AiSimUnit>();
    // Units that died with an AI that leaves units where it dies (deathSummons): SummonOnDeath makes them on the next step.
    private readonly List<AiSimUnit> deathSummonsDue = new List<AiSimUnit>();
    private bool leaderEnabled = true;
    internal readonly Random Rng;

    public AiSim(int seed = 12345)
    {
        Rng = new Random(seed);
        Main = new AiSimUnit(this, AiSimUnit.RoleUnit, "");
        units.Add(Main);
    }

    // ---- units
    // The edited unit; the forwarding members below are its.
    public AiSimUnit Main { get; }
    public IReadOnlyList<AiSimUnit> Units => units;
    public AiSimUnit? Leader => units.FirstOrDefault(u => u.Role == AiSimUnit.RoleLeader);

    // How a summoned unit is made (by the name the AI gives): null = the type is not known, a dummy comes instead.
    public Func<string, AiSimSetup?>? SummonResolver { get; set; }

    // The compiled AI with this id (null = no such file): for a summon line or a state that names the AI the new unit runs.
    public Func<string, AiBrain?>? BrainResolver { get; set; }

    // The AI a new unit runs: the one a line or a state names when it is known here, else the unit's own.
    internal AiBrain? BrainFor(AiSimSetup? setup, string? aiId)
    {
        string id = AiCatalog.IdOfReference(aiId);
        AiBrain? named = id.Length > 0 ? BrainResolver?.Invoke(id) : null;
        return named ?? setup?.Brain;
    }

    // Pieces glued to the edited unit. Set before SetBrain / Reset. Null = the unit is alone.
    public FormationFile? Formation { get; set; }

    // Every formation file, so a summon place "point:formation/id" can find a point that is not on Formation.
    public FormationLibrary? KnownFormations { get; set; }
    private readonly List<(float X, float Y)> formationTrail = new List<(float X, float Y)>();
    private readonly HashSet<string> formationSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> formationFired = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly FormationClock formationClock = new FormationClock();
    // Pieces a link condemned to die later (FormationDo.Delay), and when.
    private readonly Dictionary<AiSimUnit, double> formationDying = new Dictionary<AiSimUnit, double>();

    // The state the formation is in ("" when it has none).
    public string FormationStateId => formationClock.StateId;

    // The leader of the edited unit's group (null = it has none). Applied by the next Reset.
    public AiSimSetup? LeaderSetup { get; set; }

    // ---- setup
    public AiUnitStats Unit { get => Main.Unit; set => Main.Unit = value; }
    public AiSimTuning Tuning { get => Main.Tuning; set => Main.Tuning = value; }
    public AiBrain? Brain { get => Main.Brain; set => Main.Brain = value; }
    public bool AutoRespawn { get; set; } = true;

    // ---- player
    public AiPlayerMode PlayerMode { get; private set; } = AiPlayerMode.Circle;
    public float PlayerSpeed { get; set; } = 10f;
    public float PlayerX, PlayerY, PlayerVX, PlayerVY, PlayerRot;
    public float GoalX, GoalY;
    public float CircleX, CircleY, CircleRadius = 22f;
    private float circleAngle;
    public bool PlayerAlive { get; set; } = true;
    // The buffs of the game the player got from the units (a state's giveBuffs); the condition buffedEnemiesNear reads them. Cleared by Reset.
    public readonly HashSet<string> PlayerBuffs = new HashSet<string>(StringComparer.Ordinal);
    public bool PlayerVisible { get; set; } = true;

    // ---- the edited unit
    public float X => Main.X;
    public float Y => Main.Y;
    public float Rot => Main.Rot;
    public float Vel => Main.Vel;
    public float HomeX => Main.HomeX;
    public float HomeY => Main.HomeY;
    public float Health => Main.Health;
    public float MaxHealth => Main.MaxHealth;
    public bool Dead => Main.Dead;
    public bool Exploded => Main.Exploded;
    public float HealthDrainPerSecond { get => Main.HealthDrainPerSecond; set => Main.HealthDrainPerSecond = value; }
    public bool Shielded => Main.Shielded;
    public int TotalSummoned => Main.TotalSummoned;
    public string VisualEffect => Main.VisualEffect;
    public string VisualEffect2 => Main.VisualEffect2;
    public bool Homing => Main.Homing;
    public int ShotsFired => Main.ShotsFired;
    public AiOutput? Last => Main.Last;
    public string StateId => Main.StateId;
    public AiCompiledState? CurrentState => Main.CurrentState;
    public double StateTime => Main.StateTime;
    public float RolledValue(int transition, int condition) => Main.RolledValue(transition, condition);
    public bool Holds(int transition, int condition) => Main.Holds(transition, condition);
    public float WeaponRange(AiGunStats m) => Main.WeaponRange(m);
    public IEnumerable<AiGunStats> ActiveGuns() => Main.ActiveGuns();

    // The units the edited one summoned that are still flying.
    public int MinionsAlive => CountSummons(Main);
    // Only those of a unit name or a summon role ("" = any), as summonsAtMost counts them.
    public int SummonsAlive(string unit, string role) => CountMatching(Main, unit, role);
    public int LegsDone => Main.LegsDone;
    public int Siblings(string unit) => CountSiblings(Main, unit);

    // ---- world
    public double Time { get; private set; }
    public int PlayerHits { get; private set; }
    public readonly List<AiSimBullet> Bullets = new List<AiSimBullet>();
    // Flashes, hits and ends of bullets of the last second, oldest first (only the launcher reads them).
    public readonly List<AiSimFx> Effects = new List<AiSimFx>();
    private const double EffectSeconds = 1.0;
    private const int MaxEffects = 300;
    public IReadOnlyList<string> Events => events;

    public event Action<string>? EventAdded;

    // How many live units were summoned by this one.
    internal int CountSummons(AiSimUnit by) => CountMatching(by, "", "");

    internal int CountMatching(AiSimUnit by, string unit, string role)
    {
        int count = 0;
        foreach (AiSimUnit u in units)
        {
            if (u.Dead || !ReferenceEquals(u.Summoner, by)) continue;
            if (u.Role != AiSimUnit.RoleSummon && u.Role != AiSimUnit.RolePart) continue;
            if (unit.Length > 0 && !u.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            if (role.Length > 0 && !u.SummonRole.Equals(role, StringComparison.OrdinalIgnoreCase)) continue;
            count++;
        }
        return count;
    }

    // summonInState: a live summon of "by" (of that unit) has its AI in that state. Same as the server.
    internal bool SummonInState(AiSimUnit by, string unit, string state)
    {
        foreach (AiSimUnit u in units)
        {
            if (u.Dead || !ReferenceEquals(u.Summoner, by)) continue;
            if (u.Role != AiSimUnit.RoleSummon && u.Role != AiSimUnit.RolePart) continue;
            if (unit.Length > 0 && !u.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(u.StateId, state, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    // siblingWithin: the nearest other live summon of the same summoner (of that type), not one gone down. Same as the server.
    internal float SiblingDistance(AiSimUnit who, string unit)
    {
        if (who.Summoner == null) return float.MaxValue;
        float best = float.MaxValue;
        foreach (AiSimUnit u in units)
        {
            if (u.Dead || u.Downed || ReferenceEquals(u, who) || !ReferenceEquals(u.Summoner, who.Summoner)) continue;
            if (unit.Length > 0 && !u.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            best = Math.Min(best, AiMath.Distance(who.X, who.Y, u.X, u.Y));
        }
        return best;
    }

    // orbit arc: where the other live units of the same summon unit as this one, made by its summoner, are (not the ones gone down).
    internal List<(float X, float Y, int Order)> SiblingPlaces(AiSimUnit who)
    {
        var places = new List<(float X, float Y, int Order)>();
        int mine = units.IndexOf(who);
        if (who.Summoner == null) return places;
        foreach (AiSimUnit u in units)
        {
            if (u.Dead || u.Downed || ReferenceEquals(u, who) || !ReferenceEquals(u.Summoner, who.Summoner)) continue;
            if (!u.SummonUnit.Equals(who.SummonUnit, StringComparison.OrdinalIgnoreCase)) continue;
            places.Add((u.X, u.Y, units.IndexOf(u) - mine));
        }
        return places;
    }

    internal int CountSiblings(AiSimUnit who, string unit)
    {
        if (who.Summoner == null) return 0;
        int count = 0;
        foreach (AiSimUnit u in units)
        {
            if (u.Dead || ReferenceEquals(u, who) || !ReferenceEquals(u.Summoner, who.Summoner)) continue;
            if (unit.Length > 0 && !u.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            count++;
        }
        return count;
    }

    // Starts again: the edited unit next to its leader (when it has one), the player in its start place. The brain and the unit are kept.
    public void Reset()
    {
        Time = 0;
        PlayerHits = 0;
        Bullets.Clear();
        Effects.Clear();
        events.Clear();
        deathSummonsDue.Clear();
        units.RemoveAll(u => !ReferenceEquals(u, Main));
        PlayerAlive = true;
        PlayerBuffs.Clear();

        circleAngle = 200f;
        CircleX = 0f;
        CircleY = 0f;
        PlayerX = CircleX + MathF.Sin(circleAngle * AiMath.Rad) * CircleRadius;
        PlayerY = CircleY + MathF.Cos(circleAngle * AiMath.Rad) * CircleRadius;
        PlayerVX = 0f;
        PlayerVY = 0f;
        PlayerRot = 0f;
        GoalX = PlayerX;
        GoalY = PlayerY;
        if (PlayerMode == AiPlayerMode.Goal)
        {
            PlayerX = 0f;
            PlayerY = -28f;
            GoalX = PlayerX;
            GoalY = PlayerY;
        }

        Main.ResetCounters();
        Main.Leader = null;
        bool withLeader = LeaderSetup != null && leaderEnabled;
        Main.Spawn(withLeader ? 10f : 0f, 0f);
        if (withLeader) AddLeader();
        SpawnFormation();
    }

    public void RespawnFormation()
    {
        units.RemoveAll(u => u.Role == AiSimUnit.RolePart);
        formationTrail.Clear();
        formationSeen.Clear();
        formationFired.Clear();
        formationDying.Clear();
        SpawnFormation();
    }

    private void SpawnFormation()
    {
        FormationFile? file = Formation;
        if (file == null) return;
        formationTrail.Clear();
        formationSeen.Clear();
        formationFired.Clear();
        formationDying.Clear();
        formationClock.Start(file, Time);
        foreach (FormationSlot slot in file.Expand())
        {
            // A summoned piece is born later, when a summon line of the leader's AI puts a unit in its place (SummonIntoFormation).
            if (slot.Summoned) continue;
            SpawnPart(file, slot);
        }
    }

    // A piece born with the leader, at its place.
    private void SpawnPart(FormationFile file, FormationSlot slot)
    {
        AiSimSetup? setup = SummonResolver?.Invoke(slot.Unit);
        var unit = new AiSimUnit(this, AiSimUnit.RolePart, slot.Id)
        {
            Unit = setup?.Unit ?? new AiUnitStats { Name = slot.Unit, MaxHealth = 40f, VelMin = 0f, VelMax = 8f, Radius = 1.2f },
            Tuning = setup?.Tuning ?? new AiSimTuning(),
            Brain = BrainFor(setup, slot.Ai.Length > 0 ? slot.Ai : FormationFile.DefaultMemberAi),
            Summoner = Main,
            Leader = Main,
            Glued = slot.Glued,
            SlotId = slot.Id,
            SummonRole = slot.Role,
            SummonUnit = slot.Unit,
            Slot = slot
        };
        units.Add(unit);
        FormationMotion.Pose pose = FormationMotion.Place(slot, Main.X, Main.Y, Main.Rot, 0f, file.Spacing,
            Array.Empty<(float, float)>(), file.Points, (float)Time);
        unit.Spawn(pose.X, pose.Y);
        unit.Rot = pose.Rot;
    }

    private void AddLeader()
    {
        AiSimSetup? setup = LeaderSetup;
        if (setup == null || Leader != null) return;
        var leader = new AiSimUnit(this, AiSimUnit.RoleLeader, setup.Label.Length > 0 ? setup.Label : "leader")
        {
            Unit = setup.Unit,
            Tuning = setup.Tuning,
            Brain = setup.Brain
        };
        units.Add(leader);
        leader.Spawn(0f, 0f);
        Main.Leader = leader;
    }

    // Shows or hides the leader of the unit's group (it comes back at the center, or goes away).
    public void SetLeaderEnabled(bool enabled)
    {
        leaderEnabled = enabled;
        AiSimUnit? leader = Leader;
        if (!enabled && leader != null)
        {
            units.Remove(leader);
            Main.Leader = null;
            Log(Msg.T("the leader was taken away"));
        }
        else if (enabled && leader == null && LeaderSetup != null)
        {
            AddLeader();
        }
    }

    public bool LeaderEnabled => leaderEnabled;

    // Changes how the player plane moves, keeping it where it is (a circle is drawn around the place it is now).
    public void SetPlayerMode(AiPlayerMode mode)
    {
        PlayerMode = mode;
        GoalX = PlayerX;
        GoalY = PlayerY;
        if (mode == AiPlayerMode.Circle)
        {
            circleAngle = 200f;
            CircleX = PlayerX - MathF.Sin(circleAngle * AiMath.Rad) * CircleRadius;
            CircleY = PlayerY - MathF.Cos(circleAngle * AiMath.Rad) * CircleRadius;
        }
    }

    public void SetBrain(AiBrain? brain)
    {
        Main.Brain = brain;
        Reset();
    }

    // The AI was edited: the new version takes over and the simulation goes on from where it is (no Reset). With nothing
    // to take over from (no AI was running) it starts, as SetBrain does.
    public void ReplaceBrain(AiBrain brain)
    {
        if (Main.Brain == null || Main.Last == null)
        {
            SetBrain(brain);
            return;
        }
        Main.ReplaceBrain(brain);
    }

    // Removes the units the edited unit summoned (to test "own summons alive" conditions).
    public void KillMinions()
    {
        int destroyed = 0;
        foreach (AiSimUnit u in units)
        {
            if (u.Role != AiSimUnit.RoleSummon || u.Dead) continue;
            u.Die(false);
            destroyed++;
        }
        if (destroyed > 0) Log(Msg.F("{0} summoned unit(s) destroyed", destroyed));
    }

    // The edited unit loses (or, negative, gets back) a fraction of its health.
    public void Damage(float fraction) => Main.Damage(fraction);
}
