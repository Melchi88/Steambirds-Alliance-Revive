using SteambirdsShared;

namespace SteambirdsAi;

// How a unit of the simulator other than the edited one (the leader of its group, a summoned unit) is made: its game unit, the settings of
// its type and the AI it runs. The launcher builds it (it knows the unit catalog and the AI files).
public sealed class AiSimSetup
{
    public string Label = "";
    public AiUnitStats Unit = new AiUnitStats();
    public AiSimTuning Tuning = new AiSimTuning();
    public AiBrain? Brain;
}

// Who flies a simulated unit now: its AI, a point the user sent it to, or nobody (it stays where it is, still shooting).
public enum AiSimControl
{
    Ai,
    Goal,
    Still,
    // Somebody else moves it (the formation preview flies the leader): the AI still runs its states and shoots.
    Driven
}

// One flying unit of the simulator: the edited unit, the leader of its group, or a unit the AI summoned. It runs its own AI and guns
// against the scripted player (the AiSim it belongs to). Headless: the launcher only draws it.
public sealed partial class AiSimUnit
{
    private sealed class SimGun
    {
        public AiGunStats Model = null!;
        public int Ammo;
        public double NextShot;
        public double ReloadUntil;
        public float Turn = float.NaN;
        public bool Reverse;
    }

    // "unit" (the edited one), "leader", "summon".
    public const string RoleUnit = "unit";
    public const string RoleLeader = "leader";
    public const string RoleSummon = "summon";
    public const string RolePart = "part";

    private readonly AiSim world;
    private readonly List<SimGun> guns = new List<SimGun>();
    private MountSyncPlan? syncPlan;
    private bool mountsSynced;
    private bool loopEffectLogged;
    private readonly AiGunTurns turns = new AiGunTurns();
    private AiRuntime? runtime;
    public int LegsDone => runtime?.LegsDone ?? 0;
    private double respawnAt = -1;
    // Asleep until this simulated time, as a new unit is on the server (AiBirth): its AI has not taken its first step.
    private double activeAt;
    public bool Sleeping => world.Time < activeAt - 0.0001;
    private double lastHitAt = -1;
    // The last time its AI gave it health back (recentlyHealed), as the server counts it: a state's heal or health gained, and the
    // heal of a unit that reached home.
    private double lastHealedAt = -1;
    // Dead, firing its death guns before it goes (AiDeathGuns): when it goes (-1 = not dying), the shots left and how it died.
    private double diesAt = -1;
    public bool Dying => diesAt >= 0;
    private bool dyingExploded;
    // Its health ran out once and its AI's downedState took over instead of the death (AiBrain.Downed).
    public bool Downed { get; private set; }
    private readonly List<(double At, SimGun Gun)> deathShots = new List<(double, SimGun)>();

    internal AiSimUnit(AiSim world, string role, string label)
    {
        this.world = world;
        Role = role;
        Label = label;
    }

    public string Role { get; }
    public string Label { get; set; }
    public bool IsMain => Role == RoleUnit;

    // What the unit is made of. A unit that became another unit (a "becomes" state) reads the other one's stats, settings and AI
    // from the became* fields; the base ones are what the editor set and come back at the next Spawn.
    private AiUnitStats unitBase = new AiUnitStats();
    private AiSimTuning tuningBase = new AiSimTuning();
    private AiBrain? brainBase;
    private AiUnitStats? becameUnit;
    private AiSimTuning? becameTuning;
    private AiBrain? becameBrain;
    // The state the AI of a unit that became another unit starts in ("" = the first one).
    private string startState = "";
    public AiUnitStats Unit { get => becameUnit ?? unitBase; set => unitBase = value; }
    public AiSimTuning Tuning { get => becameTuning ?? tuningBase; set => tuningBase = value; }
    public AiBrain? Brain { get => becameBrain ?? brainBase; set => brainBase = value; }
    // The unit it is now when it is not the one it was set up as (what the game unit's name says it became), else "".
    public string BecameName => becameUnit == null ? "" : becameUnit.Name;

    // The leader of the group this unit escorts (an AI with the "orbitLeader" move circles it) and the unit that summoned this one.
    public AiSimUnit? Leader { get; set; }
    public AiSimUnit? Summoner { get; set; }
    // A formation piece. Glued ones are placed by the formation every tick (their AI only shoots).
    public bool Glued;
    public string SlotId = "";
    public string SummonRole = "";
    public string SummonUnit = "";
    // The slot of a ring summon this unit holds, -1 when it was not placed on a ring.
    public int RingSlot = -1;
    public FormationSlot? Slot;
    // A piece whose state flies on its own (AiMove.LeavePlace), as on the server: it leaves its glued place until a state without it begins.
    public bool LeftPlace => Glued && Last?.LeavePlace == true;
    // The words the formation is telling it now (signal links), read by the signaled condition.
    public readonly HashSet<string> Signals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public bool ShieldSuppressed;

    // Where the unit starts, and where it comes back when it dies.
    public float SpawnX, SpawnY;

    // The user takes over the flight: toward a point, or standing still. The AI keeps running (its states, its shooting).
    public AiSimControl Control { get; set; } = AiSimControl.Ai;
    public float GoalX, GoalY;

    public float X, Y, Rot, Vel;
    // Where the summon line that made it said it lands (the toss move), and whether it is in the air.
    public bool HasSpot;
    public float SpotX, SpotY;
    public bool Thrown;
    // Degrees the body is turned on top of the heading its formation gives it (the spinRate of its AI state).
    public float SpinAngle;
    public float HomeX, HomeY;
    public float Health, MaxHealth;
    public bool Dead;
    public bool Exploded;
    public float HealthDrainPerSecond;
    public double DiedAt = -1;
    // When this summon dies after the unit that summoned it (-1 = that unit is alive): AiSim.KillOrphanedSummons.
    public double OrphanDiesAt = -1;
    public int ShotsFired;

    public bool Shielded { get; private set; }

    // The AI state and the formation each ask for a shield on their own. The unit is shielded while either one still
    // wants it. The log is written only when that result changes: a formation that renews the shield every tick must
    // not look like the shield falling off.
    private bool aiWantsShield;
    private bool formationWantsShield;
    private string shieldEffect = "";
    // The bubble of the shield that is up ("" = none).
    public string ShieldEffect => shieldEffect;

    // The formation's wish for this tick (on, with the bubble name, or off). A suppressed shield stays down.
    public void SetShield(bool on, string effect = "")
    {
        if (ShieldSuppressed) on = false;
        formationWantsShield = on;
        if (on && effect.Length > 0) shieldEffect = effect;
        PublishShield();
    }

    private void SetAiShield(bool on, string effect)
    {
        if (ShieldSuppressed) on = false;
        aiWantsShield = on;
        if (on && effect.Length > 0) shieldEffect = effect;
        PublishShield();
    }

    private void PublishShield()
    {
        bool on = !ShieldSuppressed && (aiWantsShield || formationWantsShield);
        if (on == Shielded) return;
        Shielded = on;
        Log(!Shielded ? Msg.T("shield down") : shieldEffect.Length > 0 ? Msg.F("shield up ({0})", shieldEffect) : Msg.T("shield up"));
        if (!Shielded) shieldEffect = "";
    }
    public string VisualEffect { get; private set; } = "";
    // Engine plume of the state that is running (darkSmoke or darkSmokeSlow). Empty when the state plays none.
    public string Trail => Dead || Last == null ? "" : Last.Trail;
    public string VisualEffect2 { get; private set; } = "";
    public bool Homing { get; private set; }
    // Icon over the head (a quick chat id, AiCompiledState.Emote) and until when the game would show it.
    public string Emote { get; private set; } = "";
    public double EmoteUntil { get; private set; }
    public int TotalSummoned { get; private set; }

    // Starts the counters again (the arena was reset).
    internal void ResetCounters()
    {
        TotalSummoned = 0;
        ShotsFired = 0;
    }

    public AiOutput? Last => runtime?.Out;
    public string StateId => runtime == null ? "" : runtime.State.Id;
    public AiCompiledState? CurrentState => runtime?.State;
    public double StateTime => runtime == null || Sleeping ? 0 : runtime.StateTime(world.Time);
    public float RolledValue(int transition, int condition) => runtime == null ? 0f : runtime.Rolled(transition, condition);
    // Whether that condition holds now (AiRuntime.Holds), for the simulator's display.
    public bool Holds(int transition, int condition) => runtime != null && runtime.Holds(transition, condition, Sense(0f));

    // How far a gun reaches now (the state's range, the unit type's, or the gun's own).
    public float WeaponRange(AiGunStats m)
    {
        AiOutput? o = Last;
        return o != null && o.Range > 0f ? o.Range : (Tuning.ShotRange > 0f ? Tuning.ShotRange : AiGunAim.Range(m.Speed, m.Duration, m.Range) * Look.ShotSpeed * Look.ShotReach);
    }

    // The guns the current state lets fire (all of the unit's guns with damage when the state does not pick some).
    public IEnumerable<AiGunStats> ActiveGuns()
    {
        AiOutput? o = Last;
        if (o == null || !o.FireEnabled) yield break;
        foreach (AiGunStats m in Unit.Guns)
        {
            if (m.Damage <= 0f) continue;
            if (o.Guns.Length > 0 && Array.IndexOf(o.Guns, m.Index) < 0) continue;
            yield return m;
        }
    }
}
