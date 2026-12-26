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
    // The world around the unit (markers, words, the units near, its family), given only to an AI that uses it (AiBrain.NeedsWorld).
    public IAiWorldView? World;
    // The home leash: farther than this from home the unit goes back (AiRuntime.World.cs). 0 = no leash.
    public float LeashRange;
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
public sealed partial class AiOutput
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

    // The number a condition of the current state is waiting for: with a "max", the one rolled when the state started (the random time
    // of a timeInState), else its value, also before the first tick, when nothing is rolled yet. 0 when there is no such condition.
    public float Rolled(int transition, int condition)
    {
        if (transition >= 0 && transition < rolled.Length && condition >= 0 && condition < rolled[transition].Length)
            return rolled[transition][condition];
        if (transition < 0 || transition >= State.Transitions.Length) return 0f;
        AiCondition[] when = State.Transitions[transition].When;
        return condition >= 0 && condition < when.Length ? when[condition].Value : 0f;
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
            CombatIdle(o);
            LookIdle(o);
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

        // The delayed actions of the state and the home leash; while the unit flies home its states wait.
        bool goingHome = WorldTick(s, o);

        float dist = s.HasTarget ? AiMath.Distance(s.X, s.Y, s.TargetX, s.TargetY) : float.MaxValue;

        for (int guard = 0; guard < MaxChainedTransitions && !goingHome; guard++)
        {
            AiCompiledState state = Brain.States[stateIndex];
            int next = -1;
            // A state with a thinkTime looks at its ways out only now and then (it reacts that slowly).
            bool thinks = Thinks(state, s.Now);
            for (int t = 0; t < state.Transitions.Length && next < 0 && thinks; t++)
            {
                AiCompiledTransition tr = state.Transitions[t];
                // A random way out (options) picks its state by weight now that the conditions are met.
                if (Brain.States[tr.To].LockTarget && LockedPlayer == null ? MetByAPlayer(tr, t, ref s, ref dist) : Met(tr, t, s, dist, null))
                    next = tr.Pick(rng);
            }
            if (next < 0) break;
            if (!o.Entered) o.PreviousState = state;
            Enter(next, s);
            o.Entered = true;
        }

        Compute(s, dist);
        if (goingHome) LeashOutput(s, o);
        return o;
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
        EnterWorld(state, s);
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
        EnterCombat(state, s);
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
}
