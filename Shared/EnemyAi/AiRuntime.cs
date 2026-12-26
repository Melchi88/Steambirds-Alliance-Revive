namespace SteambirdsAi;

// One live player, as the AI of a unit sees them. Key tells one player from another for as long as they are in the room.
public readonly record struct AiPlayerSense(long Key, float X, float Y, float VX, float VY);

// What the AI of one unit sees this tick.
public struct AiSense
{
    public float X, Y, Rot, Vel;
    public float VelMin, VelMax;
    public float HomeX, HomeY;
    public float HealthFraction;
    public bool HasTarget;
    public float TargetX, TargetY, TargetVX, TargetVY;
    // The player Target is (AiPlayerSense.Key), and every live player of the room. A null list means Target is the only one.
    // A state with lockTarget reads them (AiRuntime.LockedPlayer).
    public long TargetKey;
    public IReadOnlyList<AiPlayerSense>? Players;
    // The leader of the unit's group (open world: the leader of a group of enemies), when it has one that is alive.
    public bool HasLeader;
    public float LeaderX, LeaderY;
    public double Now;
    public float Dt;
    // Time of the last damage the unit took (negative = never).
    public double LastHitAt;
    // Time the unit last got health back, or gave health to another (0 or less = never): the recentlyHealed condition.
    public double LastHealedAt;
    // How many of the units this one summoned are still alive (every kind).
    public int SummonsAlive;
    // (unit, role) -> how many of those summons are alive. Empty unit and empty role means all of them.
    // Null when the caller did not count: a filtered condition then uses SummonsAlive.
    public Func<string, string, int>? CountMatching;
    // (unit, state) -> whether a live summon of this one (of that unit; "" = any) has its AI in that state now: the summonInState condition.
    public Func<string, string, bool>? SummonInState;
    // The unit that summoned this one, when it is still alive (orbit "around": "summoner").
    public bool HasSummoner;
    public float SummonerX, SummonerY, SummonerRot;
    // The unit that summoned that one, when both are still alive (orbit "around": "summonerSummoner").
    public bool HasSummonerSummoner;
    public float SummonerSummonerX, SummonerSummonerY;
    // siblingsAtMost: other live units this unit's summoner summoned (argument: only that summon type; "" = any).
    public Func<string, int>? CountSiblings;
    // siblingWithin: how far the nearest other live unit its summoner summoned is, center to center (argument: only that summon type;
    // "" = any). A unit gone down (downedState) does not count. float.MaxValue when there is none.
    public Func<string, float>? SiblingDistance;
    // orbit lock with arc: where the other live units its summoner summoned of the same unit as this one are (a unit gone down does not
    // count). Order is a stable order of the units, as a difference to this one's (below 0 = it comes before this one): every unit of the
    // group sees the same order, whenever it asks. Null or empty when there are none.
    public Func<IReadOnlyList<(float X, float Y, int Order)>>? SiblingPlaces;
    // The id of the state the summoner's AI is in now ("" = it has none): the summonerInState condition.
    public string SummonerState;
    // The unit was summoned and its summoner is dead or gone (HasSummoner is false for that too, and for a unit nobody summoned):
    // the summonerDead condition.
    public bool SummonerDied;
    // Where the summon line that made the unit said it lands (AiSummonEntry.To): the spot the toss move flies to.
    public bool HasSpot;
    public float SpotX, SpotY;
    // The words the unit's formation is telling it now (signal links): the signaled condition. Null when it is in none.
    public ICollection<string>? Signals;
    // The room the unit was placed in: its middle and how far outside it the unit is (0 = inside). The outsideRoom condition and
    // the "out" turn of a course move. HasRoom false = no room (the open world).
    public bool HasRoom;
    public float RoomX, RoomY, RoomOutside;
    // outsideArena: how far past the edge of the square the server keeps units in the unit is (negative = inside by that much).
    // With a room it is the room's edge (RoomOutside); in the open world the arena square of enemies.json.
    public float ArenaOutside;
    // The speed of the drill of the dungeon right now (0 while it stands), for a course move that keeps pace with it.
    public bool HasPace;
    public float PaceSpeed;
    // A route flown once has reached its last point and the unit has stopped there (the routeDone condition).
    public bool RouteDone;
}

// A summon the AI asks for: the caller creates "Count" units of the type near the summoner.
public sealed class AiSummonOrder
{
    public string Type = "";
    public int Count;
    public string Ai = "";
    public string Role = "";
    public string Place = "behind";
    // The formation point a thrown unit lands on ("" = none).
    public string To = "";
    public float Distance = 5f;
    public float Angle;
    // ring: Angle counts from the summoner's nose (AiSummonEntry.Relative).
    public bool Relative;
    // At most alive of the line: the slots of a ring (0 = none).
    public int Max;
    public string Facing = "";
    public float Turn;
    // front, behind, left and right: degrees between two units (0 = 40), AiSummonEntry.SideAngle.
    public float Gap;

    // The order a summon line gives (a state's line, or a line the unit leaves where it dies).
    public static AiSummonOrder From(AiSummonEntry line)
    {
        return new AiSummonOrder
        {
            Type = line.Unit,
            Count = line.Count,
            Ai = line.Ai,
            Role = line.Role,
            Place = line.Place.Length == 0 ? "behind" : line.Place,
            To = line.To ?? "",
            Distance = AiSummonEntry.LineDistance(line.Place, line.Distance),
            Angle = line.Angle,
            Relative = line.Relative,
            Max = line.Max,
            Facing = line.Facing ?? "",
            Turn = line.Turn,
            Gap = line.Gap
        };
    }
}

// What the AI decided this tick. The caller turns toward (TargetX, TargetY), speeds toward TargetVel (AiMotion.Steer) and
// shoots following the Fire* fields.
public sealed class AiOutput
{
    public float TargetX, TargetY, TargetVel;
    public bool Hold;

    public bool FireEnabled = true;
    public int[] Guns = Array.Empty<int>();
    public float RateMult = 1f;
    public float Range;
    // Shoots all the time: no player needed, Range is not read (AiFire.Always).
    public bool AlwaysFire;
    // Negative = use the aim lead of the unit type.
    public float AimLead = -1f;
    // A state entered this tick asks its guns to start over (AiFire.Reload). The caller reloads the guns the current state fires.
    public bool ReloadGuns;
    // AiFire.Burst and AiFire.BurstGuns.
    public int Burst;
    public int[] BurstGuns = Array.Empty<int>();

    // How many shots a mount fires before its cooldown: the state's number, or the gun's own.
    public int BurstOf(int gunIndex, int own) =>
        Math.Max(1, Burst > 0 && (BurstGuns.Length == 0 || Array.IndexOf(BurstGuns, gunIndex) >= 0) ? Burst : own);

    // AiFire.TracerGuns: harmless mounts the state shoots too.
    public int[] TracerGuns = Array.Empty<int>();
    public bool IsTracer(int gunIndex) => Array.IndexOf(TracerGuns, gunIndex) >= 0;
    // AiFire.HarmlessGuns: harmless mounts the state fires as ordinary shots (warnings, markers).
    public int[] HarmlessGuns = Array.Empty<int>();
    public bool IsHarmless(int gunIndex) => Array.IndexOf(HarmlessGuns, gunIndex) >= 0;

    // Short effect to play on the unit this tick (AiStateFile.Warning). Empty most of the time.
    public string Warning = "";
    // The AI's own repeated effect, when it plays this tick (AiBrainFile.LoopEffect). Empty most of the time.
    public string LoopEffect = "";
    // The guns take turns (AiFire.OneAtATime, AiGunTurns); TurnSeconds is the longest turn, 0 = the whole burst.
    public bool OneAtATime;
    public float TurnSeconds;
    // AiFire.Sweep: every gun waits its own start offset from the beginning of the state.
    public bool Sweep;

    // The unit must blow up now (contact with the player, or a state with selfDestruct).
    public bool Explode;
    // A state with "despawn" was entered: the unit vanishes now.
    public bool Despawn;
    // A course move: nothing holds the unit (no room limit, walls or separation). Course is the heading it flies on.
    public bool Free;
    public float Course;
    // The body turns at least this fast (degrees per second), so it keeps up with the curve of a course move. 0 = as it can.
    public float MinTurn;
    // The contact circle of the state (0 = none), and the one for pilots of a unit that attacks another unit.
    public float ExplodeRadius, PilotRadius;

    public AiCompiledState State = null!;
    // The state changed this tick: PreviousState is the one it came from.
    public bool Entered;
    public AiCompiledState? PreviousState;
    // Every state entered this tick, in order (more than one when transitions chain: a big hit that crosses two health limits).
    // The caller applies the "on enter" parts of each (message, bark, look, homing bullets).
    public readonly List<AiCompiledState> EnteredStates = new List<AiCompiledState>();
    // The last state entered this tick that turns the unit into another unit (AiCompiledState.Becomes). The caller swaps the body
    // and starts the other AI; null most of the time. A state entered at birth with it makes the unit be born as the other one.
    public AiCompiledState? BecomeState;

    // The state asks for the unit's built-in flight (mode "builtin"): Builtin is its name ("" = the unit type's own).
    public bool UseBuiltin;
    public string Builtin = "";
    public float SpeedMult = 1f;
    public float TurnMult = 1f;
    // When set, replaces the unit's own top speed for this tick (a unit the game gives speed 0 can still move).
    public float TopSpeed;
    // Units per second each second the unit gains or loses speed (move.accel). 0 = the usual rule of AiMotion.
    public float Accel;
    // Slide: moves straight to the destination while the body turns on its own (AiMotion.Slide).
    public bool Slide;
    public float SpinRate;
    // Absolute heading the body turns toward. NaN = spin at SpinRate instead.
    public float FaceRot = float.NaN;
    // toss: the unit is in the air. The caller puts it at (ThrowX, ThrowY) as it is, moving at ThrowSpeed along ThrowDir, with
    // no steering, separation or walls (AiMotion.Thrown).
    public bool Thrown;
    public float ThrowX, ThrowY, ThrowSpeed, ThrowDir;

    // The shield of the state is up now (ShieldEffect = the look while it lasts, "" = the default one).
    public bool ShieldOn;
    public string ShieldEffect = "";
    // Engine plume of the state that is running now ("" = none). Stays for the whole state.
    public string Trail = "";
    // The move of the state says a glued formation piece flies it itself instead of sitting in its place (AiMove.LeavePlace).
    public bool LeavePlace;

    // Units to summon this tick (empty most of the time).
    public readonly List<AiSummonOrder> Summons = new List<AiSummonOrder>();
}

// The running AI of one unit: the state it is in and what it needs to remember. Create one per unit.
public sealed partial class AiRuntime
{
    private const int MaxChainedTransitions = 8;
    private static readonly AiCompiledState EmptyState = new AiCompiledState();

    private readonly Random rng;
    private bool started;
    private int stateIndex = -1;
    private double enteredAt;
    private float[][] rolled = Array.Empty<float[]>();

    // wander: the destination is kept as an offset from the place it wanders around (home, the player, the summoner or the leader),
    // so it follows that place when it moves. With AiMove.Absolute it is an offset from where that place was when the point was
    // picked (patrolCX, patrolCY), so the point stays where it is on the map.
    private float patrolDX, patrolDY;
    private float patrolCX, patrolCY;
    private double nextPatrol;
    private bool needPatrol = true;

    // summons and shield of the current state (one clock per summon line)
    private double[] summonAt = Array.Empty<double>();
    // Next summon time of lines with KeepTimer, kept when the state is left. The value is an absolute time (AiSense.Now),
    // so time spent outside the state still counts. Keyed by state id.
    private readonly Dictionary<string, SummonMemory> summonMemory = new(AiCatalog.StateIdComparer);

    // Next summon time of the lines that name a timer (AiSummonEntry.Timer), shared by every state. Absolute time too.
    private readonly Dictionary<string, double> sharedTimers = new(StringComparer.OrdinalIgnoreCase);

    private sealed class SummonMemory
    {
        public readonly double[] Next;
        public readonly bool[] Started;
        public SummonMemory(int count)
        {
            Next = new double[count];
            Started = new bool[count];
        }
    }
    private double shieldUntil;
    // While a state with DespawnSummons starts, that state: its lines do not count the units that are about to go (with
    // DespawnSummonsUnit, only the lines of that unit). Null otherwise.
    private AiCompiledState? cleanSlate;
    // When the state's short effect (Warning) plays next.
    private double warnAt;
    // When the AI's repeated effect (LoopEffect) plays next. No state starts it over.
    private double loopEffectAt = double.MinValue;
    // State the caller asked for (GoTo), entered at the start of the next tick. -1 = none.
    private int asked = -1;
    private int pathIndex;
    // path: the point the current leg flies to and when that leg gives up. A point the unit cannot reach (past the arena square
    // the server keeps it in, or behind a wall) counts as reached once the leg has taken twice its time, so the path goes on.
    private int pathLegIndex = -1;
    private double pathLegDeadline;
    // Zigzag dashes finished in this state, and the path points reached, for legsDone.
    private int legsDone;
    public int LegsDone => legsDone;
    private int legsEver;
    private bool needLeg = true;
    private bool pausing;
    private bool paused;
    private double pauseUntil;
    private double legDeadline;
    private float legX, legY, legHeading;
    private float zigSide = 1f;
    // steps: 0 pick the first step, 1 walking it, 2 stopped at the corner while the body turns.
    private int stepPhase;
    private float cornerX, cornerY;
    private float nextHeading;
    private double turnDeadline;
    private bool cornerDropped;
    // orbit lock: the slot on the circle, kept relative to the summoner's facing.
    // orbit lock with steady: how far ahead of itself the place is aimed at, one server tick (Enemies.cs TickInterval and the simulator).
    private const float SteadyLead = 0.05f;
    private float lockAngle = float.NaN;
    // orbit lock: the radius and the time when that slot was taken (Revolve, CloseSeconds count from them).
    private float lockRadius;
    private double lockedAt;
    // orbit lock with arc: how far the slot moves from where the unit was when the state started to its place on the arc, in
    // closeSeconds (at once without them).
    private float lockArcShift;
    // orbit lock: where the center was last tick, to follow a center that moves (NaN = not seen yet in this state).
    private float lockCenterX = float.NaN, lockCenterY;
    // orbit lock with no revolve: the summoner's heading last tick, to follow a body that turns (lockBaseRot).
    private float lockBaseRot = float.NaN;
    private float lastSummonerRot = float.NaN;
    // The states that have started at least once in the unit's life (the visited condition).
    private readonly HashSet<string> statesStarted = new(AiCatalog.StateIdComparer);
    // path with frame "entry": where the unit was and the way it pointed when the state started.
    private float pathFromX, pathFromY, pathFromRot;
    // orbit lock with absolute: where the center was when the first such state in a row started (NaN = not taken yet), and around what.
    private float fixedCenterX = float.NaN, fixedCenterY;
    private string fixedAround = "";
    private float summonerTurn = 1f;
    // arc: the heading the unit is flying on, and the side it turns to. hold: the heading it turns to (NaN = none yet).
    private float arcHeading = float.NaN;
    private float arcSide = 1f;
    private float wantedHeading = float.NaN;
    // dash: the heading locked when the state started. NaN until then.
    private float dashHeading = float.NaN;
    // course: the heading flown now and the one it curves to (NaN = not on a course).
    private float courseNow = float.NaN;
    private float courseGoal = float.NaN;
    // toss: the flight chosen when the state started.
    private float tossFromX, tossFromY, tossToX, tossToY, tossHeading;

    // 1 clockwise, -1 counter-clockwise (when the move does not say).
    private readonly float defaultSpin;
    // The state the AI starts in when it is not the brain's first one (a unit that became another unit). Empty = the first.
    private readonly string startState;

    public AiRuntime(AiBrain brain, Random rng, string startState = "")
    {
        Brain = brain;
        this.rng = rng;
        this.startState = startState ?? "";
        defaultSpin = rng.Next(2) == 0 ? -1f : 1f;
        stateIndex = StartIndex();
        Out.State = State;
    }

    // The index of the state the AI starts in: the one asked for when the brain has it, else the brain's first.
    private int StartIndex()
    {
        if (startState.Length > 0)
        {
            int named = Array.FindIndex(Brain.States, st => st.Id == startState);
            if (named >= 0) return named;
        }
        return Brain.States.Length > 0 && Brain.Initial >= 0 && Brain.Initial < Brain.States.Length ? Brain.Initial : -1;
    }

    public AiBrain Brain { get; private set; }
    public AiOutput Out { get; } = new AiOutput();
    public AiCompiledState State => stateIndex >= 0 && stateIndex < Brain.States.Length ? Brain.States[stateIndex] : EmptyState;
    public double StateTime(double now) => now - enteredAt;
    // The player a state with lockTarget holds on to (null = none): the caller aims the guns at that one.
    public long? LockedPlayer { get; private set; }

    // The number a condition of the current state is waiting for (the random time of a timeInState with a max was rolled when the
    // state started). 0 when there is no such condition.
    public float Rolled(int transition, int condition)
    {
        if (transition < 0 || transition >= rolled.Length || condition < 0 || condition >= rolled[transition].Length) return 0f;
        return rolled[transition][condition];
    }

    // The unit goes to this state at the start of its next tick, whatever the transitions say (AiBrain.Downed).
    public void GoTo(int index)
    {
        if (index >= 0 && index < Brain.States.Length) asked = index;
    }

    public AiOutput Step(in AiSense sensed)
    {
        AiSense s = sensed;
        AiOutput o = Out;
        o.Entered = false;
        o.PreviousState = null;
        o.EnteredStates.Clear();
        o.Summons.Clear();
        o.BecomeState = null;
        o.Despawn = false;

        if (stateIndex < 0 || stateIndex >= Brain.States.Length)
        {
            o.State = EmptyState;
            o.TargetX = s.X;
            o.TargetY = s.Y;
            o.TargetVel = 0f;
            o.Hold = true;
            o.FireEnabled = false;
            o.Guns = Array.Empty<int>();
            o.OneAtATime = false;
            o.Sweep = false;
            o.Explode = false;
            o.ExplodeRadius = 0f;
            o.PilotRadius = 0f;
            o.UseBuiltin = false;
            o.Slide = false;
            o.Thrown = false;
            o.TopSpeed = 0f;
            o.ShieldOn = false;
            o.Trail = "";
            o.Warning = "";
            o.LoopEffect = "";
            o.TracerGuns = Array.Empty<int>();
            o.HarmlessGuns = Array.Empty<int>();
            o.LeavePlace = false;
            o.Free = false;
            o.MinTurn = 0f;
            return o;
        }

        HoldLock(ref s);

        if (!started)
        {
            started = true;
            Enter(stateIndex, s);
            o.Entered = true;
        }

        if (asked >= 0)
        {
            if (!o.Entered) o.PreviousState = State;
            Enter(Math.Min(asked, Brain.States.Length - 1), s);
            o.Entered = true;
            asked = -1;
        }

        float dist = s.HasTarget ? AiMath.Distance(s.X, s.Y, s.TargetX, s.TargetY) : float.MaxValue;

        for (int guard = 0; guard < MaxChainedTransitions; guard++)
        {
            AiCompiledState state = Brain.States[stateIndex];
            int next = -1;
            for (int t = 0; t < state.Transitions.Length && next < 0; t++)
            {
                AiCompiledTransition tr = state.Transitions[t];
                if (Brain.States[tr.To].LockTarget && LockedPlayer == null ? MetByAPlayer(tr, t, ref s, ref dist) : Met(tr, t, s, dist, null))
                    next = tr.To;
            }
            if (next < 0) break;
            if (!o.Entered) o.PreviousState = state;
            Enter(next, s);
            o.Entered = true;
        }

        Compute(s, dist);
        return o;
    }

    // The player conditions of a transition: the ones that look at where a player is.
    private static bool IsAboutPlayer(string type) => type is "playerWithin" or "playerBeyond" or "hasTarget" or "facingTarget" or "turned";

    // True when the conditions of a transition are met. aboutPlayer: only the conditions about a player, or only the others (null = all).
    private bool Met(AiCompiledTransition tr, int index, in AiSense s, float dist, bool? aboutPlayer)
    {
        for (int c = 0; c < tr.When.Length; c++)
        {
            if (aboutPlayer.HasValue && IsAboutPlayer(tr.When[c].Type) != aboutPlayer.Value) continue;
            if (!Evaluate(tr.When[c], rolled[index][c], s, dist)) return false;
        }
        return true;
    }

    // A transition into a state with lockTarget: any live player may be the one that meets the conditions, the nearest first, and one
    // player has to meet them all. That player becomes the target, so the state that starts locks on them. The other conditions (time,
    // health, chance) do not depend on the player and are read once.
    private bool MetByAPlayer(AiCompiledTransition tr, int index, ref AiSense s, ref float dist)
    {
        if (!Met(tr, index, s, dist, false)) return false;
        if (Met(tr, index, s, dist, true)) return true;
        if (s.Players == null) return false;
        float best = float.MaxValue;
        AiSense found = s;
        foreach (AiPlayerSense player in s.Players)
        {
            float d = AiMath.Distance(s.X, s.Y, player.X, player.Y);
            if (d >= best) continue;
            AiSense seen = s;
            LookAt(ref seen, player);
            if (!Met(tr, index, seen, d, true)) continue;
            best = d;
            found = seen;
        }
        if (best == float.MaxValue) return false;
        s = found;
        dist = best;
        return true;
    }

    private static void LookAt(ref AiSense s, in AiPlayerSense player)
    {
        s.HasTarget = true;
        s.TargetKey = player.Key;
        s.TargetX = player.X;
        s.TargetY = player.Y;
        s.TargetVX = player.VX;
        s.TargetVY = player.VY;
    }

    // Before a tick: a state with lockTarget looks at its player, not at the one the caller picked. A locked player who is gone is no
    // target at all for this tick; on the next one the state, when it still runs, locks on the player the caller picks (the nearest).
    private void HoldLock(ref AiSense s)
    {
        if (!State.LockTarget)
        {
            LockedPlayer = null;
            return;
        }
        if (LockedPlayer == null)
        {
            if (s.HasTarget) LockedPlayer = s.TargetKey;
            return;
        }
        if (s.HasTarget && s.TargetKey == LockedPlayer.Value) return;
        if (s.Players != null)
        {
            foreach (AiPlayerSense player in s.Players)
            {
                if (player.Key != LockedPlayer.Value) continue;
                LookAt(ref s, player);
                return;
            }
        }
        LockedPlayer = null;
        s.HasTarget = false;
    }

    private void Enter(int index, in AiSense s)
    {
        double now = s.Now;
        stateIndex = index;
        enteredAt = now;
        needPatrol = true;
        pathIndex = 0;
        pathLegIndex = -1;
        legsDone = 0;
        legsEver = 0;
        needLeg = true;
        pausing = false;
        paused = false;
        stepPhase = 0;
        cornerDropped = false;
        lockAngle = float.NaN;
        lockCenterX = float.NaN;
        lockBaseRot = float.NaN;
        lastSummonerRot = float.NaN;
        summonerTurn = 1f;
        arcHeading = float.NaN;
        wantedHeading = float.NaN;
        dashHeading = float.NaN;

        AiCompiledState state = Brain.States[index];
        statesStarted.Add(state.Id);
        pathFromX = s.X;
        pathFromY = s.Y;
        pathFromRot = s.Rot;
        string fixedNow = state.Move.Mode == "orbit" && state.Move.Lock && state.Move.Absolute ? (state.Move.Around ?? "").Trim().ToLowerInvariant() : "";
        if (fixedNow.Length == 0 || fixedNow != fixedAround) fixedCenterX = float.NaN;
        fixedAround = fixedNow;
        // A state that locks keeps the player of the state before it, when that one locked too (they are this tick's target).
        LockedPlayer = state.LockTarget && s.HasTarget ? s.TargetKey : null;
        Out.EnteredStates.Add(state);
        if (!string.IsNullOrEmpty(state.Becomes)) Out.BecomeState = state;
        if (state.Despawn) Out.Despawn = true;

        AiMove entering = state.Move;
        // course: the heading is chosen now. One course state after another goes on from the heading already flown.
        if (entering.Mode == "course") StartCourse(entering, s);
        else courseNow = courseGoal = float.NaN;
        // arc: the side it turns to (the move's spin, or a coin toss each time the state starts).
        arcSide = entering.Spin > 0 ? 1f : entering.Spin < 0 ? -1f : rng.Next(2) == 0 ? -1f : 1f;
        // hold facing "random": a new heading each time the state starts.
        if (entering.Mode == "hold" && string.Equals(entering.Facing, "random", StringComparison.OrdinalIgnoreCase))
            wantedHeading = AiMath.NormalizeAngle((float)(rng.NextDouble() * 360.0 - 180.0));
        // hold facing "away": the heading is known at once, so "turned" waits for that turn on the tick the state starts too,
        // instead of seeing a unit that still faces the player as already turned.
        if (entering.Mode == "hold" && string.Equals(entering.Facing, "away", StringComparison.OrdinalIgnoreCase) && s.HasTarget)
            wantedHeading = AiMath.Heading(s.TargetX, s.TargetY, s.X, s.Y);
        // dash: lock the heading now. A later transition back into this state locks it again.
        // wantedHeading is what the "turned" condition waits for, the same field a hold state uses.
        if (entering.Mode == "dash")
        {
            dashHeading = DashHeading(entering, s);
            wantedHeading = dashHeading;
        }
        if (entering.Mode == "path" && string.Equals((entering.Facing ?? "").Trim(), "random", StringComparison.OrdinalIgnoreCase))
            wantedHeading = AiMath.NormalizeAngle((float)(rng.NextDouble() * 360.0 - 180.0));
        if (entering.Mode == "toss")
        {
            StartToss(entering, s);
            wantedHeading = tossHeading;
        }

        // Shield: for a number of seconds, or for as long as the state lasts.
        shieldUntil = !state.Shield ? 0.0 : state.ShieldSeconds > 0f ? now + state.ShieldSeconds : double.MaxValue;

        warnAt = state.Warning.Length > 0 ? now : double.MaxValue;

        // Summons: at once when the state starts, then every "every" seconds, each line on its own clock and its own cap.
        // A line with KeepTimer remembers that clock: leaving and coming back does not summon at once and does not start it over.
        // DespawnSummons: what it summoned so far goes away first (the caller does it, Out.EnteredStates), so none of it counts for a cap here,
        // and what a state passed through this very tick asked for never comes.
        cleanSlate = state.DespawnSummons ? state : null;
        if (cleanSlate != null) Out.Summons.RemoveAll(order => state.DespawnsSummon(order.Type));
        ArmSummons(state, now, s);
        cleanSlate = null;

        Roll(state);
    }

    // False = the line waits for the player to be where it wants one (AiSummonEntry.NeedsPlayer): the caller leaves it due.
    private bool QueueSummon(AiSummonEntry line, in AiSense s)
    {
        if ((line.Unit.Length == 0 && !AiSummonEntry.IsMemberPlace(line.Place)) || line.Count <= 0) return true;
        if (line.NeedsPlayer && !PlayerFits(line, s)) return false;
        if (line.Max > 0 && cleanSlate?.DespawnsSummon(line.Unit) != true)
        {
            int alive = s.CountMatching != null ? s.CountMatching(line.Unit, line.Role) : s.SummonsAlive;
            if (alive >= line.Max) return true;
        }
        Out.Summons.Add(AiSummonOrder.From(line));
        return true;
    }

    private static bool PlayerFits(AiSummonEntry line, in AiSense s) =>
        s.HasTarget && line.PlayerFits(AiMath.Distance(s.X, s.Y, s.TargetX, s.TargetY),
            AiMath.AngleDifference(s.Rot, AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY)));

    // One clock per summon line. A line with KeepTimer keeps the time it already chose: coming back does not summon
    // until that time, and time spent in another state still counts. The first entry still summons at once.
    private void ArmSummons(AiCompiledState state, double now, in AiSense s)
    {
        summonAt = new double[state.Summons.Length];
        SummonMemory? memory = null;
        if (!HasKeptSummonClock(state)) summonMemory.Remove(state.Id);
        else if (!summonMemory.TryGetValue(state.Id, out memory) || memory.Next.Length != state.Summons.Length)
        {
            memory = new SummonMemory(state.Summons.Length);
            summonMemory[state.Id] = memory;
        }

        for (int i = 0; i < state.Summons.Length; i++)
        {
            AiSummonEntry line = state.Summons[i];
            // A corner line waits for a steps move to finish a straight step. It is not part of the state's clock.
            if (AiSummonEntry.IsCorner(line.On))
            {
                summonAt[i] = double.MaxValue;
                continue;
            }

            if (line.Timer.Length > 0 && line.Delay > 0f)
            {
                // A delayed line starts its shared timer over: it and the lines of that name in the next states summon when it runs out.
                summonAt[i] = now + line.Delay;
                sharedTimers[line.Timer] = summonAt[i];
                continue;
            }
            if (line.Timer.Length > 0)
            {
                // Due or never started: summon now and start the interval again. Otherwise wait for the time another state chose.
                if (!sharedTimers.TryGetValue(line.Timer, out summonAt[i]) || now + 0.001 >= summonAt[i])
                {
                    summonAt[i] = !QueueSummon(line, s) ? now : line.Every > 0f ? now + line.Every : double.MaxValue;
                    sharedTimers[line.Timer] = summonAt[i];
                }
                continue;
            }

            if (line.KeepTimer && memory != null && memory.Started[i])
            {
                summonAt[i] = memory.Next[i];
                // Already due, including a visit that ends before the next tick: summon once and start the interval again.
                if (line.Every > 0f && now + 0.001 >= summonAt[i])
                {
                    summonAt[i] = QueueSummon(line, s) ? now + line.Every : now;
                }
            }
            else if (line.Delay > 0f)
            {
                // The first summon waits; then "every" goes on from it (Compute).
                summonAt[i] = now + line.Delay;
            }
            else
            {
                summonAt[i] = !QueueSummon(line, s) ? now : line.Every > 0f ? now + line.Every : double.MaxValue;
            }

            if (memory == null) continue;
            if (line.KeepTimer)
            {
                memory.Started[i] = true;
                memory.Next[i] = summonAt[i];
            }
            else memory.Started[i] = false;
        }
    }

    private static bool HasKeptSummonClock(AiCompiledState state)
    {
        for (int i = 0; i < state.Summons.Length; i++)
            if (state.Summons[i].KeepTimer && !AiSummonEntry.IsCorner(state.Summons[i].On)) return true;
        return false;
    }

    private void StoreSummonClock(AiCompiledState state, int index)
    {
        if (state.Summons[index].Timer.Length > 0)
        {
            sharedTimers[state.Summons[index].Timer] = summonAt[index];
            return;
        }
        if (!state.Summons[index].KeepTimer || AiSummonEntry.IsCorner(state.Summons[index].On)) return;
        if (!summonMemory.TryGetValue(state.Id, out SummonMemory? memory) || index >= memory.Next.Length) return;
        memory.Started[index] = true;
        memory.Next[index] = summonAt[index];
    }

    // The numbers the conditions of a state wait for (a timeInState with a maximum is a random time between the two).
    private void Roll(AiCompiledState state)
    {
        rolled = new float[state.Transitions.Length][];
        for (int t = 0; t < state.Transitions.Length; t++)
        {
            AiCondition[] when = state.Transitions[t].When;
            rolled[t] = new float[when.Length];
            for (int c = 0; c < when.Length; c++)
            {
                AiCondition cond = when[c];
                rolled[t][c] = cond.Max.HasValue && cond.Max.Value > cond.Value
                    ? cond.Value + (float)rng.NextDouble() * (cond.Max.Value - cond.Value)
                    : cond.Value;
            }
        }
    }

    // The AI was edited while it runs (the simulator of the editor): the new version takes over without starting again.
    // The unit stays in the state it is in, and keeps the time it has been there, when the new version still has a state
    // with that id; the numbers its conditions wait for are rolled again. Without that state it starts from the initial one.
    public void Rebind(AiBrain next)
    {
        string id = started && stateIndex >= 0 && stateIndex < Brain.States.Length ? Brain.States[stateIndex].Id : "";
        Brain = next;
        rolled = Array.Empty<float[]>();
        summonAt = Array.Empty<double>();
        if (next.States.Length == 0)
        {
            started = false;
            stateIndex = -1;
            shieldUntil = 0.0;
            Out.State = EmptyState;
            return;
        }
        int index = id.Length == 0 ? -1 : Array.FindIndex(next.States, s => s.Id == id);
        if (index < 0)
        {
            started = false;
            shieldUntil = 0.0;
            stateIndex = next.Initial >= 0 && next.Initial < next.States.Length ? next.Initial : -1;
            Out.State = State;
            if (stateIndex >= 0) Roll(next.States[stateIndex]);
            return;
        }
        stateIndex = index;
        Out.State = next.States[index];
        Roll(next.States[index]);
        summonAt = new double[next.States[index].Summons.Length];
        for (int i = 0; i < summonAt.Length; i++) summonAt[i] = double.MaxValue;
        if (!next.States[index].Shield) shieldUntil = 0.0;
    }

    private void StartCourse(AiMove m, in AiSense s)
    {
        float from = float.IsNaN(courseNow) ? s.Rot : courseNow;
        float angle = m.Angle > 0f ? m.Angle : 90f;
        float turn = 0f;
        switch ((m.Side ?? "").Trim().ToLowerInvariant())
        {
            case "left":
                turn = -angle;
                break;
            case "right":
                turn = angle;
                break;
            case "out":
            {
                // The side that leads away from the middle of the room (of where it was born, with no room). Dead center: a coin toss.
                float cx = s.HasRoom ? s.RoomX : s.HomeX;
                float cy = s.HasRoom ? s.RoomY : s.HomeY;
                float right = (from + 90f) * AiMath.Rad;
                float dot = (s.X - cx) * MathF.Sin(right) + (s.Y - cy) * MathF.Cos(right);
                turn = Math.Abs(dot) < 0.5f ? arcSide * angle : dot > 0f ? angle : -angle;
                break;
            }
        }
        courseNow = from;
        courseGoal = AiMath.NormalizeAngle(from + turn);
    }

    private bool Evaluate(AiCondition c, float value, in AiSense s, float dist)
    {
        bool result;
        switch (c.Type)
        {
            case "always":
                result = true;
                break;
            case "timeInState":
                result = s.Now - enteredAt >= value - 0.001;
                break;
            case "playerWithin":
                result = s.HasTarget && dist <= value;
                break;
            case "playerBeyond":
                result = s.HasTarget && dist > value;
                break;
            case "outsideRoom":
                result = s.HasRoom && s.RoomOutside > Math.Max(0f, value);
                break;
            case "routeDone":
                result = s.RouteDone;
                break;
            case "outsideArena":
                result = s.ArenaOutside >= value;
                break;
            case "summonerWithin":
                result = s.HasSummoner && AiMath.Distance(s.X, s.Y, s.SummonerX, s.SummonerY) <= value;
                break;
            case "summonerBeyond":
                result = s.HasSummoner && AiMath.Distance(s.X, s.Y, s.SummonerX, s.SummonerY) > value;
                break;
            case "hasTarget":
                result = s.HasTarget;
                break;
            case "healthBelow":
                result = s.HealthFraction <= value;
                break;
            case "healthAbove":
                result = s.HealthFraction >= value;
                break;
            case "recentlyHit":
                result = s.LastHitAt >= 0 && s.Now - s.LastHitAt <= value;
                break;
            case "recentlyHealed":
                result = s.LastHealedAt > 0 && s.Now - s.LastHealedAt <= value;
                break;
            case "hitInState":
                // Strictly after the state started, so the hit that caused this entry does not fire the transition again
                // on the same tick (LastHitAt and enteredAt are the same "now").
                result = s.LastHitAt > enteredAt;
                break;
            case "facingTarget":
                result = s.HasTarget &&
                    Math.Abs(AiMath.AngleDifference(s.Rot, AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY))) <= value;
                break;
            case "turned":
                // Pointing where the state wants it to point (a hold with a facing): the heading it picked, away from the player, or
                // the player. Without a heading of its own it is the same as facingTarget.
                if (!float.IsNaN(wantedHeading)) result = Math.Abs(AiMath.AngleDifference(s.Rot, wantedHeading)) <= value;
                else result = s.HasTarget && Math.Abs(AiMath.AngleDifference(s.Rot, AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY))) <= value;
                break;
            case "summonerInState":
                result = s.HasSummoner && c.State.Length > 0 && string.Equals(s.SummonerState ?? "", c.State, StringComparison.Ordinal);
                break;
            case "summonInState":
                result = c.State.Length > 0 && s.SummonInState != null && s.SummonInState(c.Unit, c.State);
                break;
            case "summonerDead":
                result = s.SummonerDied;
                break;
            case "signaled":
                result = c.Signal.Length > 0 && s.Signals != null && s.Signals.Contains(c.Signal);
                break;
            case "summonsAtMost":
            {
                int alive = s.SummonsAlive;
                if ((c.Unit.Length > 0 || c.Role.Length > 0) && s.CountMatching != null) alive = s.CountMatching(c.Unit, c.Role);
                result = alive <= value;
                break;
            }
            case "legsDone":
                result = legsDone >= value;
                break;
            case "visited":
                // That state of this AI has started at least once in the unit's life (a breakpoint that must run only once).
                result = statesStarted.Contains((c.State ?? "").Trim());
                break;
            case "siblingWithin":
                result = (s.SiblingDistance?.Invoke((c.Unit ?? "").Trim()) ?? float.MaxValue) <= value;
                break;
            case "siblingsAtMost":
                result = (s.CountSiblings?.Invoke((c.Unit ?? "").Trim()) ?? 0) <= value;
                break;
            case "chance":
                // Probability per second, whatever the tick length.
                result = rng.NextDouble() < 1.0 - Math.Exp(-Math.Max(0f, value) * Math.Max(0f, s.Dt));
                break;
            default:
                result = false;
                break;
        }
        return c.Not ? !result : result;
    }

    // ------------------------------------------------------------------ what the state does

    private static bool OrbitCenter(string around, in AiSense s, out float cx, out float cy)
    {
        switch ((around ?? "").Trim().ToLowerInvariant())
        {
            case "summoner":
                cx = s.SummonerX;
                cy = s.SummonerY;
                return s.HasSummoner;
            case "summonersummoner":
                cx = s.SummonerSummonerX;
                cy = s.SummonerSummonerY;
                return s.HasSummonerSummoner;
            case "home":
                cx = s.HomeX;
                cy = s.HomeY;
                return true;
            case "leader":
                cx = s.LeaderX;
                cy = s.LeaderY;
                return s.HasLeader;
            default:
                cx = s.TargetX;
                cy = s.TargetY;
                return s.HasTarget;
        }
    }

    // The same, for a locked orbit with absolute: where the center was when the first of these states in a row started.
    private bool FixedCenter(AiMove m, in AiSense s, out float cx, out float cy)
    {
        if (float.IsNaN(fixedCenterX))
        {
            if (!OrbitCenter(m.Around, s, out cx, out cy)) return false;
            fixedCenterX = cx;
            fixedCenterY = cy;
        }
        cx = fixedCenterX;
        cy = fixedCenterY;
        return true;
    }

    // path with arriveSeconds: where the unit has to be "elapsed" seconds into the state, going from where it was when the state started
    // through every point at one even pace.
    private void TimedPathPoint(AiMove m, List<AiPoint> points, in AiSense s, float elapsed, out float x, out float y)
    {
        float length = 0f, fromX = pathFromX, fromY = pathFromY;
        foreach (AiPoint point in points)
        {
            PathPoint(m, point, s, out float px, out float py);
            length += AiMath.Distance(fromX, fromY, px, py);
            fromX = px;
            fromY = py;
        }
        x = fromX;
        y = fromY;
        if (elapsed >= m.ArriveSeconds) return;
        float left = length * Math.Max(0f, elapsed) / m.ArriveSeconds;
        fromX = pathFromX;
        fromY = pathFromY;
        foreach (AiPoint point in points)
        {
            PathPoint(m, point, s, out float px, out float py);
            float leg = AiMath.Distance(fromX, fromY, px, py);
            if (left <= leg && leg > 0.0001f)
            {
                x = fromX + (px - fromX) * left / leg;
                y = fromY + (py - fromY) * left / leg;
                return;
            }
            left -= leg;
            fromX = px;
            fromY = py;
        }
    }

    // orbit lock with arc: this unit's place on the arc, relative to baseRot (as lockAngle). The unit and the other units of the same
    // unit its summoner summoned share "arc" degrees of the circle, evenly from end to end, in the order they go round it now. Counted
    // once, when the state starts. On the summoner's body (no revolve) the gap that is left is centered behind the center (180 degrees
    // from baseRot). On a circle that revolves the arc is centered where the group is now, and the order is counted round from one unit
    // of the group (the first in Order), not from a fixed heading: the units of a group may start the state a tick apart and they
    // revolve meanwhile, so a fixed heading could fall between two of them for one and not for the other, and two would take one place.
    // "byOrder" (a fixed center with no revolve): the places go by the order the units were summoned in, whatever their headings, because
    // units still circling something else beside the center pass each other as seen from it, and two that count a moment apart could take
    // one place.
    private static float ArcSlot(float arc, float myAngle, AiSense s, float ox, float oy, float baseRot, bool revolves, bool byOrder)
    {
        static float Wrap(float a) { a %= 360f; return a < 0f ? a + 360f : a; }
        var group = new List<(float Angle, int Order)> { (myAngle, 0) };
        foreach ((float x, float y, int order) in s.SiblingPlaces?.Invoke() ?? Array.Empty<(float, float, int)>())
            group.Add((AiMath.Heading(ox, oy, x, y) - baseRot, order));
        int count = group.Count;
        float step = count > 1 ? arc / (count - 1) : 0f;
        if (!revolves && byOrder)
        {
            int before = 0;
            foreach (var g in group) if (g.Order < 0) before++;
            return AiMath.NormalizeAngle(180f + (360f - arc) / 2f + (count > 1 ? before * step : arc / 2f));
        }
        if (!revolves)
        {
            float mine = Wrap(myAngle - 180f);
            int behind = 0;
            foreach (var g in group) if (Wrap(g.Angle - 180f) < mine) behind++;
            return AiMath.NormalizeAngle(180f + (360f - arc) / 2f + (count > 1 ? behind * step : arc / 2f));
        }
        float anchor = group[0].Angle;
        int first = 0;
        foreach (var g in group) if (g.Order < first) { first = g.Order; anchor = g.Angle; }
        float myOffset = Wrap(myAngle - anchor), sum = 0f;
        int rank = 0;
        foreach (var g in group)
        {
            float offset = Wrap(g.Angle - anchor);
            sum += offset;
            if (offset < myOffset) rank++;
        }
        float middle = anchor + sum / count;
        return AiMath.NormalizeAngle(middle + (rank - (count - 1) / 2f) * step);
    }

    // The place a wander move wanders around: "player", "summoner", "leader" or "home". Empty (and anything else) is home, the way wander
    // always worked. When that place is not there this tick (no player, the summoner or the leader is gone) it is home too.
    private static void WanderCenter(string? around, in AiSense s, out float cx, out float cy)
    {
        string kind = (around ?? "").Trim().ToLowerInvariant();
        if ((kind == "player" && s.HasTarget) || (kind == "summoner" && s.HasSummoner) || (kind == "summonersummoner" && s.HasSummonerSummoner) || (kind == "leader" && s.HasLeader))
        {
            if (kind == "player") { cx = s.TargetX; cy = s.TargetY; }
            else if (kind == "summoner") { cx = s.SummonerX; cy = s.SummonerY; }
            else if (kind == "summonersummoner") { cx = s.SummonerSummonerX; cy = s.SummonerSummonerY; }
            else { cx = s.LeaderX; cy = s.LeaderY; }
            return;
        }
        cx = s.HomeX;
        cy = s.HomeY;
    }

    // Flies to a circle of "radius" around (cx, cy) and goes around it; far from the circle it goes at "farSpeed".
    private void Orbit(in AiSense s, AiMove m, float cx, float cy, float radius, float distance, float speed, float top, AiOutput o)
    {
        float spin = m.Spin > 0 ? 1f : m.Spin < 0 ? -1f : defaultSpin;
        float heading = AiMath.Heading(cx, cy, s.X, s.Y);
        float a = (heading + spin * m.Deviation) * AiMath.Rad;
        o.TargetX = cx + MathF.Sin(a) * radius;
        o.TargetY = cy + MathF.Cos(a) * radius;
        float far = m.FarSpeed ?? speed;
        o.TargetVel = top * (distance > radius * Math.Max(1f, m.FarFactor) ? far : speed);
    }

    // Straight steps of a fixed length, then a turn by a fixed angle. The destination never uses the player.
    // The body stops at the corner and turns before the next step, so the path is the shape and not a rounded corner.
    private void Steps(in AiSense s, AiMove m, float top, float speed, AiOutput o)
    {
        float turn = StepAngle(m);
        float length = Math.Max(0.5f, m.Distance);
        float pace = Math.Max(0.1f, top * speed);
        o.Slide = true;

        if (stepPhase == 0)
        {
            cornerX = s.X;
            cornerY = s.Y;
            legHeading = SnapHeading(s.Rot, turn);
            zigSide = m.Spin < 0 ? -1f : 1f;
            SetStepEnd(length);
            stepPhase = 1;
        }

        if (stepPhase == 1)
        {
            float left = AiMath.Distance(s.X, s.Y, legX, legY);
            if (left >= 0.2f)
            {
                o.TargetX = legX;
                o.TargetY = legY;
                o.TargetVel = pace;
                o.FaceRot = legHeading;
                return;
            }
            legsDone++;
            CornerWarning(Brain.States[stateIndex], o);
            stepPhase = 2;
            cornerDropped = false;
            nextHeading = NextStepHeading(m, turn);
            pauseUntil = s.Now + Math.Max(0f, m.Pause);
            turnDeadline = pauseUntil + 3.0;
        }

        float gap = AiMath.Distance(s.X, s.Y, legX, legY);
        if (gap > 0.08f)
        {
            o.TargetX = legX;
            o.TargetY = legY;
            o.TargetVel = Math.Min(pace, gap * 6f);
            o.FaceRot = nextHeading;
            return;
        }
        if (!cornerDropped)
        {
            cornerDropped = true;
            QueueCornerSummons(s);
        }
        bool facing = Math.Abs(AiMath.AngleDifference(s.Rot, nextHeading)) < 8f;
        bool waited = s.Now >= pauseUntil;
        if ((!facing && s.Now < turnDeadline) || (facing && !waited))
        {
            o.TargetX = legX;
            o.TargetY = legY;
            o.TargetVel = 0f;
            o.FaceRot = nextHeading;
            return;
        }
        cornerX = legX;
        cornerY = legY;
        legHeading = nextHeading;
        SetStepEnd(length);
        stepPhase = 1;
        o.TargetX = legX;
        o.TargetY = legY;
        o.TargetVel = pace;
        o.FaceRot = legHeading;
    }

    private void SetStepEnd(float length)
    {
        float rad = legHeading * AiMath.Rad;
        legX = cornerX + MathF.Sin(rad) * length;
        legY = cornerY + MathF.Cos(rad) * length;
    }

    private static float SnapHeading(float rot, float angle)
    {
        if (angle < 1f) return AiMath.NormalizeAngle(rot);
        return AiMath.NormalizeAngle(MathF.Round(rot / angle) * angle);
    }

    // Degrees turned at each corner. Grid and an empty shape are the 90 degree square; custom reads Angle.
    private static float StepAngle(AiMove m)
    {
        switch ((m.Shape ?? "").Trim().ToLowerInvariant())
        {
            case "hexagon": return 60f;
            case "triangle": return 120f;
            case "octagon": return 45f;
            case "custom":
                return m.Angle >= 1f && m.Angle <= 180f ? m.Angle : 90f;
            default:
                return 90f;
        }
    }

    private float NextStepHeading(AiMove m, float angle)
    {
        string shape = (m.Shape ?? "").Trim().ToLowerInvariant();
        float sign;
        if (shape == "grid") sign = rng.Next(2) == 0 ? -1f : 1f;
        else if (m.Spin < 0) sign = -1f;
        else if (m.Spin > 0 || shape != "custom") sign = 1f;
        else
        {
            zigSide = -zigSide;
            sign = zigSide;
        }
        return AiMath.NormalizeAngle(legHeading + sign * angle);
    }

    // A state whose warning plays at each corner (AiStateFile.WarningOn "corner"): this tick's corner plays it.
    private static void CornerWarning(AiCompiledState state, AiOutput o)
    {
        if (!state.WarningOnCorner || state.Warning.Length == 0) return;
        o.Warning = state.Warning;
    }

    // Where a point of a path is on the map: from where the unit was born, or (frame "entry") from where it was and the way it pointed
    // when the state started, x to its right and y ahead.
    private void PathPoint(AiMove m, AiPoint point, in AiSense s, out float x, out float y)
    {
        if (string.Equals((m.Frame ?? "").Trim(), "entry", StringComparison.OrdinalIgnoreCase))
        {
            float r = pathFromRot * AiMath.Rad;
            float sin = MathF.Sin(r), cos = MathF.Cos(r);
            x = pathFromX + point.X * cos + point.Y * sin;
            y = pathFromY - point.X * sin + point.Y * cos;
            return;
        }
        x = s.HomeX + point.X;
        y = s.HomeY + point.Y;
    }

    private void QueueCornerSummons(in AiSense s)
    {
        foreach (AiSummonEntry line in Brain.States[stateIndex].Summons)
            if (AiSummonEntry.IsCorner(line.On)) QueueSummon(line, s);
    }

    // The heading a dash locks when the state starts. Empty facing keeps the way the unit already points.
    // path with a facing: where the body points while it slides. random holds the heading noted when the state started.
    private float PathFace(string facing, in AiSense s)
    {
        if (facing == "player" && s.HasTarget) return AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY);
        if (facing == "away" && s.HasTarget) return AiMath.Heading(s.TargetX, s.TargetY, s.X, s.Y);
        if (facing == "random" && !float.IsNaN(wantedHeading)) return wantedHeading;
        return pathFromRot;
    }

    private float DashHeading(AiMove m, in AiSense s)
    {
        string facing = (m.Facing ?? "").Trim().ToLowerInvariant();
        if (facing == "random")
            return AiMath.NormalizeAngle((float)(rng.NextDouble() * 360.0 - 180.0));
        if (facing == "away" && s.HasTarget)
            return AiMath.Heading(s.TargetX, s.TargetY, s.X, s.Y);
        if (facing == "player" && s.HasTarget)
            return AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY);
        return s.Rot;
    }

    // Where a toss starts and ends: the spot of the summon line, else Distance along the heading facing picks (as a dash does).
    private void StartToss(AiMove m, in AiSense s)
    {
        tossFromX = s.X;
        tossFromY = s.Y;
        if (s.HasSpot)
        {
            tossToX = s.SpotX;
            tossToY = s.SpotY;
            tossHeading = AiMath.Distance(s.X, s.Y, s.SpotX, s.SpotY) > 0.01f ? AiMath.Heading(s.X, s.Y, s.SpotX, s.SpotY) : s.Rot;
            return;
        }
        tossHeading = DashHeading(m, s);
        float distance = Math.Max(0f, m.Distance);
        tossToX = s.X + MathF.Sin(tossHeading * AiMath.Rad) * distance;
        tossToY = s.Y + MathF.Cos(tossHeading * AiMath.Rad) * distance;
    }

    // The moves that fly toward a point and can sway on the way (waveAngle).
    private static bool SwaysAlong(string mode)
    {
        switch (mode)
        {
            case "orbit":
            case "orbitLeader":
            case "approach":
            case "straight":
            case "wander":
            case "flee":
            case "home":
            case "path":
                return true;
            default:
                return false;
        }
    }

    private void Compute(in AiSense s, float dist)
    {
        AiOutput o = Out;
        if (stateIndex < 0 || stateIndex >= Brain.States.Length)
        {
            o.State = EmptyState;
            o.Hold = true;
            return;
        }
        AiCompiledState state = Brain.States[stateIndex];
        AiMove m = state.Move;
        AiFire f = state.Fire;

        o.State = state;
        o.Hold = false;
        o.LeavePlace = m.LeavePlace;
        o.Thrown = false;
        o.UseBuiltin = false;
        o.Builtin = "";
        o.SpeedMult = 1f;
        o.Free = false;
        o.MinTurn = 0f;

        // Periodic summons of the state, one clock per line.
        for (int i = 0; i < state.Summons.Length && i < summonAt.Length; i++)
        {
            if (AiSummonEntry.IsCorner(state.Summons[i].On)) continue;
            // Counted from the last one gone: while a unit of the line lives, the next summon stays "every" seconds away.
            AiSummonEntry repeat = state.Summons[i];
            if (repeat.AfterGone && s.CountMatching != null && s.CountMatching(repeat.Unit, repeat.Role) > 0)
            {
                if (summonAt[i] < s.Now + repeat.Every)
                {
                    summonAt[i] = s.Now + repeat.Every;
                    StoreSummonClock(state, i);
                }
                continue;
            }
            // A millisecond of slack: with a fixed step (the simulator's 0.05 s) 3 steps of 0.05 s may add up to just under a
            // line's "every" of 0.15 s and make every summon wait one more step.
            // A line with no "every" waits at double.MaxValue after its one summon; a delayed one waits for its first.
            if (s.Now + 0.001 < summonAt[i]) continue;
            if (!QueueSummon(state.Summons[i], s)) continue;
            summonAt[i] = state.Summons[i].Every > 0f ? s.Now + state.Summons[i].Every : double.MaxValue;
            StoreSummonClock(state, i);
        }
        o.ShieldOn = s.Now < shieldUntil;
        o.ShieldEffect = state.ShieldEffect;
        o.Trail = state.Trail;

        o.Warning = "";
        if (state.Warning.Length > 0 && s.Now + 0.001 >= warnAt)
        {
            o.Warning = state.Warning;
                // At each corner instead of on a timer: after the start, CornerWarning plays it.
            warnAt = state.WarningEvery > 0f && !state.WarningOnCorner ? s.Now + state.WarningEvery : double.MaxValue;
        }

        o.LoopEffect = "";
        if (Brain.LoopEffect.Length > 0 && s.Now + 0.001 >= loopEffectAt)
        {
            o.LoopEffect = Brain.LoopEffect;
            // Counted from when it was due, not from this tick: at 0.1 s a late tick would stretch every gap. After a long pause it starts over.
            loopEffectAt += Brain.LoopEffectEvery;
            if (loopEffectAt <= s.Now) loopEffectAt = s.Now + Brain.LoopEffectEvery;
        }

        o.TopSpeed = Math.Max(0f, m.TopSpeed);
        o.Accel = Math.Max(0f, m.Accel);
        float top = o.TopSpeed > 0f ? o.TopSpeed : Math.Max(0f, s.VelMax);
        // spinBelow: the body spins only once health is down to that fraction (Kai from 50% on); above it the move runs without the spin.
        o.SpinRate = m.SpinBelow > 0f && s.HealthFraction > m.SpinBelow ? 0f : m.SpinRate;
        o.Slide = o.SpinRate != 0f;
        o.FaceRot = float.NaN;
        float speed = Math.Max(0f, m.Speed);
        float ahead = 8f;
        float forwardX = s.X + MathF.Sin(s.Rot * AiMath.Rad) * ahead;
        float forwardY = s.Y + MathF.Cos(s.Rot * AiMath.Rad) * ahead;

        switch (m.Mode)
        {
            case "orbit":
                bool lockedOrbit = m.Lock && m.Around.Length > 0 && !m.Around.Equals("player", StringComparison.OrdinalIgnoreCase);
                bool fixedCenter = lockedOrbit && m.Absolute;
                if (fixedCenter ? FixedCenter(m, s, out float ox, out float oy) : OrbitCenter(m.Around, s, out ox, out oy))
                {
                    if (lockedOrbit)
                    {
                        // A fixed place on the circle, turning with the summoner's body.
                        bool revolves = m.Revolve > 0f;
                        float side = m.Spin < 0 ? -1f : 1f;
                        bool onBody = !revolves && !fixedCenter && m.Around.Equals("summoner", StringComparison.OrdinalIgnoreCase) && s.HasSummoner;
                        float baseRot = onBody ? s.SummonerRot : 0f;
                        float radius = Math.Max(1f, m.Distance);
                        if (float.IsNaN(lockAngle))
                        {
                            lockAngle = AiMath.NormalizeAngle(AiMath.Heading(ox, oy, s.X, s.Y) - baseRot);
                            lockRadius = AiMath.Distance(s.X, s.Y, ox, oy);
                            lockedAt = s.Now;
                            lockArcShift = m.Arc > 0f && m.Arc < 360f ? AiMath.AngleDifference(lockAngle, ArcSlot(m.Arc, lockAngle, s, ox, oy, baseRot, revolves, fixedCenter)) : 0f;
                        }
                        // The speed below is four times the gap, so a moving place is aimed at a quarter of a second ahead of itself: the
                        // unit then flies right on it. An even pace (steady) aims one tick ahead instead, so the unit does not slow down
                        // before the end of the spiral and goes on into the next move without a stop.
                        // Seconds the circle takes to reach Distance: closeRate gives the pace, closeSeconds the time.
                        float closeOver = m.CloseRate > 0f ? Math.Abs(radius - lockRadius) / m.CloseRate : Math.Max(0f, m.CloseSeconds);
                        float revolveTo = m.RevolveTo > 0f ? m.RevolveTo : m.Revolve;
                        float RevolvedBy(float time) => revolves ? side * AiMath.Turned(closeOver > 0f ? m.Revolve : revolveTo, revolveTo, closeOver, time) : 0f;
                        bool steady = m.Steady && closeOver > 0f;
                        float lead = steady ? SteadyLead : 0.25f;
                        float elapsed = (float)(s.Now - lockedAt) + (revolves || closeOver > 0f ? lead : 0f);
                        float slot;
                        if (steady)
                        {
                            // One speed all along the spiral: the share of its length gone is the share of its time gone.
                            float sweep = RevolvedBy(closeOver);
                            float along = AiMath.SpiralAt(lockRadius, radius, sweep, Math.Min(1f, elapsed / closeOver));
                            radius = lockRadius + (radius - lockRadius) * along;
                            slot = baseRot + lockAngle + lockArcShift * along + sweep * along;
                        }
                        else
                        {
                            float closed = closeOver > 0f ? Math.Min(1f, elapsed / closeOver) : 1f;
                            if (closeOver > 0f) radius = lockRadius + (radius - lockRadius) * closed;
                            slot = baseRot + lockAngle + lockArcShift * closed + RevolvedBy(elapsed);
                        }
                        // A center that moves (a summoner that flies) is followed where it will be when the unit gets there, so the
                        // unit does not trail it by its speed x the lead. A jump (a teleport, a new center) is not a speed.
                        float centerVX = 0f, centerVY = 0f;
                        if (!float.IsNaN(lockCenterX) && s.Dt > 0f)
                        {
                            centerVX = (ox - lockCenterX) / s.Dt;
                            centerVY = (oy - lockCenterY) / s.Dt;
                            if (centerVX * centerVX + centerVY * centerVY > 60f * 60f) centerVX = centerVY = 0f;
                        }
                        lockCenterX = ox;
                        lockCenterY = oy;
                        // A place on the body of a summoner that turns is aimed where the body will be when the unit gets there too,
                        // so the unit does not trail it by the turn x the lead (a disc held behind a boss that turns to the pilot).
                        if (onBody)
                        {
                            if (!float.IsNaN(lockBaseRot) && s.Dt > 0f)
                            {
                                float turnRate = AiMath.AngleDifference(lockBaseRot, baseRot) / s.Dt;
                                if (Math.Abs(turnRate) <= 720f) slot += turnRate * lead;
                            }
                            lockBaseRot = baseRot;
                        }
                        o.TargetX = ox + centerVX * lead + MathF.Sin(slot * AiMath.Rad) * radius;
                        o.TargetY = oy + centerVY * lead + MathF.Cos(slot * AiMath.Rad) * radius;
                        float gap = AiMath.Distance(s.X, s.Y, o.TargetX, o.TargetY);
                        o.TargetVel = Math.Min(top * Math.Max(0.1f, m.FarSpeed ?? Math.Max(speed, 0.6f)), gap / lead);
                        o.Slide = true;
                        if (revolves)
                        {
                            // Along the circle, the way it goes (faceForward), or with faceOffset from the line out of the center.
                            float at = m.RevolveTo > 0f && !steady ? slot - RevolvedBy(elapsed) + RevolvedBy(Math.Max(0f, elapsed - lead)) : slot - side * m.Revolve * 0.25f;
                            o.FaceRot = AiMath.NormalizeAngle(at + (m.FaceForward || m.FaceOffset == 0f ? 90f * side : m.FaceOffset));
                        }
                        else if (m.FaceForward)
                        {
                            if (!float.IsNaN(lastSummonerRot))
                            {
                                float turned = AiMath.AngleDifference(lastSummonerRot, baseRot);
                                if (Math.Abs(turned) > 0.001f) summonerTurn = turned > 0f ? 1f : -1f;
                            }
                            lastSummonerRot = baseRot;
                            o.FaceRot = AiMath.NormalizeAngle(slot + 90f * summonerTurn);
                        }
                        else o.FaceRot = AiMath.NormalizeAngle(slot + (m.FaceOffset == 0f ? 90f : m.FaceOffset));
                    }
                    else Orbit(s, m, ox, oy, Math.Max(2f, m.Distance), AiMath.Distance(s.X, s.Y, ox, oy), speed, top, o);
                }
                else
                {
                    o.TargetX = forwardX;
                    o.TargetY = forwardY;
                    o.TargetVel = top * speed;
                }
                break;

            case "path":
            {
                // A heading (facing) makes the unit slide along the path with its body held that way, as a spin does but steady.
                string pathFacing = (m.Facing ?? "").Trim().ToLowerInvariant();
                if (pathFacing.Length > 0)
                {
                    o.Slide = true;
                    o.FaceRot = PathFace(pathFacing, s);
                }
                List<AiPoint>? points = m.Points;
                int count = points?.Count ?? 0;
                if (count == 0)
                {
                    o.Hold = true;
                    o.TargetX = forwardX;
                    o.TargetY = forwardY;
                    o.TargetVel = 0f;
                    break;
                }
                if (m.ArriveSeconds > 0f && s.Dt > 0f)
                {
                    // On time: this tick's step ends where the unit has to be by then. It aims a little farther along, so it keeps its speed
                    // (the client draws the flight from it) until the step that reaches the end, which stops it there.
                    float due = (float)(s.Now - enteredAt) + s.Dt;
                    if (due >= m.ArriveSeconds - 0.001f) due = m.ArriveSeconds;
                    TimedPathPoint(m, points!, s, due, out float dueX, out float dueY);
                    TimedPathPoint(m, points!, s, due + 0.25f, out o.TargetX, out o.TargetY);
                    o.TargetVel = AiMath.Distance(s.X, s.Y, dueX, dueY) / s.Dt * (due >= m.ArriveSeconds ? 1.01f : 1f);
                    o.TopSpeed = Math.Max(0.1f, o.TargetVel);
                    o.Accel = 100000f;
                    o.Slide = true;
                    if (pathFacing.Length == 0 && o.SpinRate == 0f)
                        o.FaceRot = o.TargetVel > 0.01f ? AiMath.Heading(s.X, s.Y, o.TargetX, o.TargetY) : s.Rot;
                    break;
                }
                if (pathIndex >= count) pathIndex = m.Loop ? 0 : count - 1;
                AiPoint point = points![pathIndex];
                PathPoint(m, point, s, out float px, out float py);
                float left = AiMath.Distance(s.X, s.Y, px, py);
                bool last = !m.Loop && pathIndex == count - 1;
                float reach = o.Slide ? 0.3f : Math.Max(1.5f, top * speed * 0.35f);
                float pace = Math.Max(0.5f, top * speed);
                if (pathLegIndex != pathIndex)
                {
                    pathLegIndex = pathIndex;
                    pathLegDeadline = s.Now + left / pace * 2f + 0.75f;
                }
                bool gaveUp = s.Now >= pathLegDeadline;
                if (!last && (left < reach || gaveUp))
                {
                    legsDone++;
                    CornerWarning(state, o);
                    pathIndex = (pathIndex + 1) % count;
                    point = points[pathIndex];
                    PathPoint(m, point, s, out px, out py);
                    left = AiMath.Distance(s.X, s.Y, px, py);
                    last = !m.Loop && pathIndex == count - 1;
                    pathLegIndex = pathIndex;
                    pathLegDeadline = s.Now + left / pace * 2f + 0.75f;
                    gaveUp = false;
                }
                if (last && (left < 1f || gaveUp))
                {
                    o.Hold = true;
                    o.TargetX = s.HasTarget ? s.TargetX : forwardX;
                    o.TargetY = s.HasTarget ? s.TargetY : forwardY;
                    o.TargetVel = 0f;
                    break;
                }
                o.TargetX = px;
                o.TargetY = py;
                o.TargetVel = top * speed * (last ? Math.Clamp(left / 4f, 0.25f, 1f) : 1f);
                break;
            }

            case "zigzag":
            {
                // Straight dashes of "distance" units, each "deviation" degrees off the line to the player, then the other side.
                float legLength = Math.Max(0.5f, m.Distance);
                float pace = Math.Max(0.1f, top * speed);
                bool arrived = !needLeg && AiMath.Distance(s.X, s.Y, legX, legY) < 0.3f;
                if (!needLeg && (arrived || s.Now >= legDeadline))
                {
                    legsDone++;
                    CornerWarning(state, o);
                    legsEver++;
                    needLeg = true;
                    paused = false;
                }
                if (needLeg && m.Pause > 0f && legsEver > 0 && !paused)
                {
                    if (!pausing)
                    {
                        pausing = true;
                        pauseUntil = s.Now + m.Pause;
                    }
                    float faceTo = s.HasTarget ? AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY) : s.Rot;
                    bool facing = Math.Abs(AiMath.AngleDifference(s.Rot, faceTo)) < 12f;
                    if (s.Now < pauseUntil || (!facing && s.Now < pauseUntil + 1.0))
                    {
                        o.TargetX = s.X;
                        o.TargetY = s.Y;
                        o.TargetVel = 0f;
                        o.Slide = true;
                        o.FaceRot = faceTo;
                        break;
                    }
                    pausing = false;
                    paused = true;
                }
                if (needLeg)
                {
                    needLeg = false;
                    float toward = s.HasTarget ? AiMath.Heading(s.X, s.Y, s.TargetX, s.TargetY) : s.Rot;
                    float jitter = Math.Max(0f, m.Jitter);
                    float off = Math.Clamp(m.Deviation + (float)(rng.NextDouble() * 2.0 - 1.0) * jitter, 0f, 170f);
                    if (s.HasTarget && dist < legLength * 1.5f)
                    {
                        toward += 90f * defaultSpin;
                        off = Math.Min(off, 35f);
                    }
                    legHeading = AiMath.NormalizeAngle(toward + zigSide * off);
                    zigSide = -zigSide;
                    legX = s.X + MathF.Sin(legHeading * AiMath.Rad) * legLength;
                    legY = s.Y + MathF.Cos(legHeading * AiMath.Rad) * legLength;
                    legDeadline = s.Now + legLength / pace * 2.0 + 0.5;
                }
                o.TargetX = legX;
                o.TargetY = legY;
                o.TargetVel = pace;
                o.Slide = true;
                o.FaceRot = legHeading;
                break;
            }

            case "orbitLeader":
                if (s.HasLeader)
                {
                    // Circles the leader of its group (the escorts of a group in the open world).
                    Orbit(s, m, s.LeaderX, s.LeaderY, Math.Max(2f, m.Distance), AiMath.Distance(s.X, s.Y, s.LeaderX, s.LeaderY), speed, top, o);
                }
                else if (s.HasTarget)
                {
                    // No leader (it died, or the unit has none): goes for the player, on a wider circle than the leader's.
                    Orbit(s, m, s.TargetX, s.TargetY, Math.Max(14f, m.Distance * 2f), dist, speed, top, o);
                }
                else
                {
                    o.TargetX = forwardX;
                    o.TargetY = forwardY;
                    o.TargetVel = top * speed;
                }
                break;

            case "approach":
                if (s.HasTarget)
                {
                    o.TargetX = s.TargetX + s.TargetVX * m.Lead;
                    o.TargetY = s.TargetY + s.TargetVY * m.Lead;
                }
                else
                {
                    o.TargetX = forwardX;
                    o.TargetY = forwardY;
                }
                o.TargetVel = top * speed;
                break;

            case "straight":
                o.TargetX = s.X + MathF.Sin(s.Rot * AiMath.Rad) * 20f;
                o.TargetY = s.Y + MathF.Cos(s.Rot * AiMath.Rad) * 20f;
                o.TargetVel = top * speed;
                break;

            case "wander":
            {
                // Around home unless the move says another place. A place that is not there (no player, the summoner died, no leader)
                // is replaced by home, so the unit never stops wandering.
                WanderCenter(m.Around, s, out float wx, out float wy);
                // The point follows the place, unless the move asks for fixed points: then it is measured from where the place was when
                // the point was picked.
                float baseX = m.Absolute ? patrolCX : wx, baseY = m.Absolute ? patrolCY : wy;
                if (needPatrol || s.Now >= nextPatrol || AiMath.Distance(s.X, s.Y, baseX + patrolDX, baseY + patrolDY) < 3f)
                {
                    float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
                    float r = Math.Max(1f, m.Distance) * (0.35f + 0.65f * (float)rng.NextDouble());
                    patrolDX = MathF.Sin(angle) * r;
                    patrolDY = MathF.Cos(angle) * r;
                    patrolCX = baseX = wx;
                    patrolCY = baseY = wy;
                    float interval = Math.Max(0.5f, m.Interval);
                    nextPatrol = s.Now + interval * (0.8 + 0.4 * rng.NextDouble());
                    needPatrol = false;
                }
                o.TargetX = baseX + patrolDX;
                o.TargetY = baseY + patrolDY;
                o.TargetVel = top * speed;
                break;
            }

            case "hold":
            {
                o.Hold = true;
                string facing = (m.Facing ?? "").Trim().ToLowerInvariant();
                if (facing == "random" && !float.IsNaN(wantedHeading))
                {
                    o.TargetX = s.X + MathF.Sin(wantedHeading * AiMath.Rad) * ahead;
                    o.TargetY = s.Y + MathF.Cos(wantedHeading * AiMath.Rad) * ahead;
                }
                else if (facing == "away" && s.HasTarget)
                {
                    wantedHeading = AiMath.Heading(s.TargetX, s.TargetY, s.X, s.Y);
                    o.TargetX = s.X + MathF.Sin(wantedHeading * AiMath.Rad) * ahead;
                    o.TargetY = s.Y + MathF.Cos(wantedHeading * AiMath.Rad) * ahead;
                }
                else if ((facing == "player" || facing.Length == 0 && m.Face) && s.HasTarget)
                {
                    wantedHeading = float.NaN;
                    o.TargetX = s.TargetX;
                    o.TargetY = s.TargetY;
                }
                else
                {
                    o.TargetX = forwardX;
                    o.TargetY = forwardY;
                }
                o.TargetVel = 0f;
                break;
            }

            case "arc":
            {
                // Flies on a heading that keeps turning (a curve of "curve" degrees per second to the side the state picked), from the
                // heading it has when the state starts. The body follows the heading.
                if (float.IsNaN(arcHeading)) arcHeading = s.Rot;
                arcHeading = AiMath.NormalizeAngle(arcHeading + arcSide * Math.Clamp(m.Curve, 0f, 360f) * s.Dt);
                o.TargetX = s.X + MathF.Sin(arcHeading * AiMath.Rad) * 20f;
                o.TargetY = s.Y + MathF.Cos(arcHeading * AiMath.Rad) * 20f;
                o.TargetVel = top * speed;
                o.Slide = true;
                o.FaceRot = arcHeading;
                break;
            }

            case "course":
            {
                if (float.IsNaN(courseNow)) StartCourse(m, s);
                float curve = Math.Clamp(m.Curve, 0f, 360f);
                if (curve <= 0f) courseNow = courseGoal;
                else
                {
                    float step = curve * s.Dt;
                    courseNow = AiMath.NormalizeAngle(courseNow + Math.Clamp(AiMath.AngleDifference(courseNow, courseGoal), -step, step));
                }
                o.TargetX = s.X + MathF.Sin(courseNow * AiMath.Rad) * 40f;
                o.TargetY = s.Y + MathF.Cos(courseNow * AiMath.Rad) * 40f;
                o.TargetVel = m.KeepPace && s.HasPace ? Math.Max(0f, s.PaceSpeed) : top * speed;
                o.Slide = true;
                o.FaceRot = courseNow;
                o.Course = courseNow;
                o.MinTurn = curve <= 0f ? 360f : curve;
                o.Free = true;
                break;
            }

            case "flee":
                if (s.HasTarget)
                {
                    float away = AiMath.Heading(s.TargetX, s.TargetY, s.X, s.Y) * AiMath.Rad;
                    o.TargetX = s.X + MathF.Sin(away) * 20f;
                    o.TargetY = s.Y + MathF.Cos(away) * 20f;
                }
                else
                {
                    o.TargetX = forwardX;
                    o.TargetY = forwardY;
                }
                o.TargetVel = top * speed;
                break;

            case "dash":
            {
                // A point ahead on the locked heading, refreshed every tick, so the unit never arrives and stops. Not too far ahead:
                // the server keeps the destination inside the room, and a point past the wall would bend the dash toward the middle.
                // Slide moves along that line at once; the body turns to face it at its own turn rate.
                float heading = float.IsNaN(dashHeading) ? s.Rot : dashHeading;
                o.TargetX = s.X + MathF.Sin(heading * AiMath.Rad) * 8f;
                o.TargetY = s.Y + MathF.Cos(heading * AiMath.Rad) * 8f;
                o.TargetVel = top * speed;
                o.Slide = true;
                o.FaceRot = heading;
                break;
            }

            case "toss":
            {
                // Ease out: it leaves at twice the average speed and stops on the spot after Duration seconds.
                float duration = Math.Max(0.05f, m.Duration);
                float left = 1f - Math.Clamp((float)(s.Now - enteredAt) / duration, 0f, 1f);
                float done = 1f - left * left;
                o.Thrown = true;
                o.ThrowX = tossFromX + (tossToX - tossFromX) * done;
                o.ThrowY = tossFromY + (tossToY - tossFromY) * done;
                o.ThrowSpeed = AiMath.Distance(tossFromX, tossFromY, tossToX, tossToY) * 2f * left / duration;
                o.ThrowDir = tossHeading;
                o.TargetX = tossToX;
                o.TargetY = tossToY;
                o.TargetVel = o.ThrowSpeed;
                break;
            }

            case "home":
            {
                float toHome = AiMath.Distance(s.X, s.Y, s.HomeX, s.HomeY);
                if (toHome > 3f)
                {
                    o.TargetX = s.HomeX;
                    o.TargetY = s.HomeY;
                }
                else
                {
                    float around = (float)(s.Now * 90.0) * AiMath.Rad;
                    o.TargetX = s.HomeX + MathF.Sin(around) * 3f;
                    o.TargetY = s.HomeY + MathF.Cos(around) * 3f;
                }
                o.TargetVel = top * speed;
                break;
            }

            case "steps":
                Steps(s, m, top, speed, o);
                break;

            case "builtin":
                // The server flies it with its own code (Enemies.Think); the values below only say where to look.
                o.UseBuiltin = true;
                o.Builtin = (m.Builtin ?? "").Trim().ToLowerInvariant();
                o.SpeedMult = m.SpeedMult > 0f ? m.SpeedMult : 1f;
                o.TargetX = s.HasTarget ? s.TargetX : forwardX;
                o.TargetY = s.HasTarget ? s.TargetY : forwardY;
                o.TargetVel = top * 0.7f * o.SpeedMult;
                break;

            default: // "hold" is what a broken state falls back to
                o.Hold = true;
                o.TargetX = forwardX;
                o.TargetY = forwardY;
                o.TargetVel = 0f;
                break;
        }

        if (m.WaveAngle > 0.5f && !o.Hold && !o.UseBuiltin && SwaysAlong(m.Mode))
        {
            // Sway: the line to the destination is swung to one side and the other, so the unit flies a snake.
            float period = Math.Max(0.5f, m.WavePeriod);
            float swing = Math.Min(80f, m.WaveAngle) * MathF.Sin((float)((s.Now - enteredAt) * (Math.PI * 2.0) / period)) * AiMath.Rad;
            float dx = o.TargetX - s.X;
            float dy = o.TargetY - s.Y;
            float length = MathF.Sqrt(dx * dx + dy * dy);
            if (length < 0.001f)
            {
                dx = MathF.Sin(s.Rot * AiMath.Rad);
                dy = MathF.Cos(s.Rot * AiMath.Rad);
                length = 1f;
            }
            // Close to the destination the swing would make the unit circle it: keep the line at least this long.
            float scale = Math.Max(length, 6f) / length;
            dx *= scale;
            dy *= scale;
            float cos = MathF.Cos(swing);
            float sin = MathF.Sin(swing);
            o.TargetX = s.X + dx * cos + dy * sin;
            o.TargetY = s.Y + dy * cos - dx * sin;
        }

        if (m.Mode != "zigzag" && m.Mode != "steps")
        {
            if (m.Pause > 0f && (s.Now % (m.Pause * 2f)) < m.Pause) o.TargetVel = 0f;
            if (m.Jitter > 0f)
            {
                float j = m.Jitter;
                o.TargetX += (float)(rng.NextDouble() * 2.0 - 1.0) * j;
                o.TargetY += (float)(rng.NextDouble() * 2.0 - 1.0) * j;
            }
        }
        o.TurnMult = m.TurnMult > 0f ? m.TurnMult : 1f;
        o.SpeedMult = m.SpeedMult > 0f ? m.SpeedMult : o.SpeedMult;

        o.FireEnabled = f.Enabled;
        o.Guns = f.Guns is { Count: > 0 } ? f.Guns.ToArray() : Array.Empty<int>();
        o.RateMult = f.RateMult > 0f ? f.RateMult : 0f;
        o.Range = Math.Max(0f, f.Range);
        o.AlwaysFire = f.Always;
        o.AimLead = f.AimLead ?? -1f;
        o.ReloadGuns = o.Entered && f.Reload;
        o.TracerGuns = f.TracerGuns is { Count: > 0 } ? f.TracerGuns.ToArray() : Array.Empty<int>();
        o.HarmlessGuns = f.HarmlessGuns is { Count: > 0 } ? f.HarmlessGuns.ToArray() : Array.Empty<int>();
        o.Burst = Math.Max(0, f.Burst);
        o.BurstGuns = f.BurstGuns is { Count: > 0 } ? f.BurstGuns.ToArray() : Array.Empty<int>();
        o.OneAtATime = f.OneAtATime;
        o.TurnSeconds = Math.Max(0f, f.TurnSeconds);
        o.Sweep = f.Sweep;

        float radiusExplode = state.Contact.ExplodeRadius;
        o.ExplodeRadius = radiusExplode;
        o.PilotRadius = state.Contact.PilotRadius;
        o.Explode = state.SelfDestruct && o.Entered ||
                    (radiusExplode > 0f && s.HasTarget && dist <= radiusExplode);
    }
}
