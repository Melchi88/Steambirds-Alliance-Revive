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
public sealed class AiSimUnit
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
    private double bornAt;
    private double lastHitAt = -1;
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
        Log(Shielded ? "shield up" + (shieldEffect.Length > 0 ? " (" + shieldEffect + ")" : "") : "shield down");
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
    public double StateTime => runtime == null ? 0 : runtime.StateTime(world.Time);
    public float RolledValue(int transition, int condition) => runtime == null ? 0f : runtime.Rolled(transition, condition);

    // How far a gun reaches now (the state's range, the unit type's, or the gun's own).
    public float WeaponRange(AiGunStats m)
    {
        AiOutput? o = Last;
        return o != null && o.Range > 0f ? o.Range : (Tuning.ShotRange > 0f ? Tuning.ShotRange : AiGunAim.Range(m.Speed, m.Duration, m.Range));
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

    // ------------------------------------------------------------------ life

    // Puts the unit (alive, full health, a new AI run) at a point.
    public void Spawn(float x, float y)
    {
        // Born as what it was set up as; an AI whose first state turns it into another unit makes it that one at once.
        becameUnit = null;
        becameTuning = null;
        becameBrain = null;
        startState = "";
        for (int depth = 0; depth < 4 && Brain != null; depth++)
        {
            AiCompiledState? first = StartStateOf(Brain, startState);
            if (first == null || first.Becomes.Length == 0 || !ApplyBecome(first, true)) break;
        }

        X = x;
        Y = y;
        SpawnX = x;
        SpawnY = y;
        HomeX = x;
        HomeY = y;
        HasSpot = false;
        Thrown = false;
        // A steps path and a fixed pattern face up the map, not the player. An aimed gun still tracks on its mount.
        Rot = Brain != null && Brain.BodyIgnoresPlayer() ? 0f : AiMath.Heading(x, y, world.PlayerX, world.PlayerY);
        MaxHealth = Math.Max(1f, Unit.MaxHealth * Math.Max(0.01f, Tuning.HealthMult));
        Health = MaxHealth;
        Dead = false;
        Exploded = false;
        Signals.Clear();
        DiedAt = -1;
        respawnAt = -1;
        lastHitAt = -1;
        diesAt = -1;
        Downed = false;
        deathShots.Clear();
        bornAt = world.Time;
        Shielded = false;
        aiWantsShield = false;
        formationWantsShield = false;
        shieldEffect = "";
        VisualEffect = "";
        VisualEffect2 = "";
        Homing = false;
        Vel = AiMotion.BirthSpeed(Brain == null ? null : StartStateOf(Brain, startState),
            (Unit.VelMin + Unit.VelMax) * 0.5f * Math.Max(0.01f, Tuning.SpeedMult));

        ResetGuns();
        runtime = Brain == null ? null : new AiRuntime(Brain, world.Rng, startState);
        if (runtime != null) Log("start in state \"" + runtime.State.Id + "\"");
    }

    private void ResetGuns()
    {
        guns.Clear();
        foreach (AiGunStats g in Unit.Guns) guns.Add(new SimGun { Model = g, Ammo = Math.Max(1, g.Burst) });
        // The mounts that follow another one (the game's syncTo): their clocks start when the unit wakes (TickMounts).
        mountsSynced = false;
        syncPlan = null;
        turns.Reset();
        if (Tuning.SyncMounts)
        {
            MountSyncPlan plan = MountSyncPlan.Build(Unit.Guns.Select(g => g.Name).ToList(), Unit.Guns.Select(g => g.Pattern).ToList());
            if (plan.Any) syncPlan = plan;
        }
    }

    // The state an AI starts in: the one asked for, else its first.
    private static AiCompiledState? StartStateOf(AiBrain brain, string wanted)
    {
        int index = wanted.Length > 0 ? brain.IndexOf(wanted) : -1;
        if (index < 0) index = brain.Initial;
        return index >= 0 && index < brain.States.Length ? brain.States[index] : null;
    }

    // The state turns the unit into another game unit (AiCompiledState.Becomes): its stats, its settings and its AI (becomesAi, else
    // the AI its type names) from the state becomesState. At birth nothing else changes; later the unit keeps its place, heading and
    // the fraction of health it has left. False when the other unit is not known to the simulator (the unit goes on as it is).
    private bool ApplyBecome(AiCompiledState state, bool birth)
    {
        AiSimSetup? setup = world.SummonResolver?.Invoke(state.Becomes);
        if (setup == null)
        {
            Log("it should become '" + state.Becomes + "', which is not known here: it stays as it is");
            return false;
        }
        AiBrain? brain = setup.Brain;
        if (state.BecomesAi.Length > 0)
        {
            AiBrain? picked = world.BrainResolver?.Invoke(AiCatalog.IdOfReference(state.BecomesAi));
            if (picked != null) brain = picked;
            else Log("the AI '" + state.BecomesAi + "' for '" + state.Becomes + "' is not known here: the unit's own AI runs");
        }
        float fraction = MaxHealth > 0f ? Math.Clamp(Health / MaxHealth, 0.001f, 1f) : 1f;
        string from = Unit.Name;
        becameUnit = setup.Unit;
        becameTuning = setup.Tuning;
        becameBrain = brain;
        startState = state.BecomesState;
        if (birth) return true;

        MaxHealth = Math.Max(1f, Unit.MaxHealth * Math.Max(0.01f, Tuning.HealthMult));
        Health = Math.Max(1f, MaxHealth * fraction);
        Vel = Math.Min(Vel, Unit.VelMax * Math.Max(0.01f, Tuning.SpeedMult));
        aiWantsShield = false;
        PublishShield();
        VisualEffect = "";
        VisualEffect2 = "";
        Homing = false;
        bornAt = world.Time;
        ResetGuns();
        runtime = brain == null ? null : new AiRuntime(brain, world.Rng, startState);
        Log("became " + Unit.Name + (from.Length > 0 ? " (was " + from + ")" : "") +
            (runtime != null ? ", AI " + brain!.Id + " in state \"" + runtime.State.Id + "\"" : ", no AI"));
        return true;
    }

    // The AI was edited: the new version takes over and the unit goes on from where it is.
    public void ReplaceBrain(AiBrain brain)
    {
        if (Brain == null || runtime == null || becameBrain != null)
        {
            // A unit that became another unit runs that unit's AI: the edited one starts again from the beginning.
            Brain = brain;
            Spawn(SpawnX, SpawnY);
            return;
        }
        Brain = brain;
        runtime.Rebind(brain);
    }

    // A fraction of the maximum health (negative = heal). A shield ignores damage, as it does on the server.
    public void Damage(float fraction)
    {
        if (Dead || diesAt >= 0) return;
        if (Shielded && fraction > 0f)
        {
            if (fraction >= 0.02f) Log("hit ignored: shield");
            return;
        }
        Health = Math.Clamp(Health - MaxHealth * fraction, 0f, MaxHealth);
        if (fraction > 0f) lastHitAt = world.Time;
        if (Health <= 0f && !GoDown()) Die(false);
    }

    // The first time the health runs out, an AI with a downedState goes there instead of dying. Same rule as the server (Enemies.GoDown).
    internal bool GoDown()
    {
        if (Downed || runtime == null || Brain == null || Brain.Downed < 0 || ShieldSuppressed) return false;
        Downed = true;
        Health = MaxHealth * AiDeathGuns.HealthLeft;
        runtime.GoTo(Brain.Downed);
        if (Brain.States[Brain.Downed].Shield) SetAiShield(true, "");
        Log("shot down: goes to its downed state instead of dying");
        return true;
    }

    // A unit that dies with guns to fire first stays a moment longer. Same rule as the server (Enemies.HoldForDeathGuns).
    private bool HoldForDeathGuns(bool exploded)
    {
        if (diesAt >= 0) return true;
        int[] wanted = Downed || noDeathGuns ? Array.Empty<int>() : Brain?.DeathGuns ?? Array.Empty<int>();
        double last = world.Time;
        for (int i = 0; i < guns.Count; i++)
        {
            if (Array.IndexOf(wanted, guns[i].Model.Index) < 0) continue;
            double at = world.Time + AiDeathGuns.DelayOf(syncPlan, i);
            deathShots.Add((at, guns[i]));
            last = Math.Max(last, at);
        }
        if (deathShots.Count == 0) return false;
        diesAt = last + AiDeathGuns.EndSeconds;
        dyingExploded = exploded;
        Vel = 0f;
        Log("fires its death guns");
        return true;
    }

    private void StepDeathGuns()
    {
        double now = world.Time;
        foreach ((double at, SimGun gun) in deathShots.OrderBy(s => s.At).ToList())
        {
            if (now < at) continue;
            deathShots.Remove((at, gun));
            AiGunStats m = gun.Model;
            bool canAim = world.PlayerAlive && world.PlayerVisible;
            float relative = canAim ? AiMath.AngleDifference(Rot, AiMath.Heading(X, Y, world.PlayerX, world.PlayerY)) : m.Angle;
            if (!AiGunAim.TryAim(m.Mode, m.Angle, m.Arc, 1, gun.Ammo, ref gun.Turn, ref gun.Reverse, Tuning.FreeAim, relative, now,
                    out float rotation, AiGunAim.IsAnyDirection(m.Mode, m.Arc, m.Name), m.Pattern, m.Multi)) rotation = m.Angle;
            Shoot(m, rotation);
            ShotsFired++;
        }
        if (now >= diesAt && deathShots.Count == 0) Finish(dyingExploded);
    }

    internal void Die(bool exploded)
    {
        if (!HoldForDeathGuns(exploded)) Finish(exploded);
    }

    // Blows up with no death guns and no death summons: a state with selfDestruct and noDeathGuns, or sent away by its summoner when its
    // AI has explodeOnDespawn. Same rule as the server (Enemy.NoDeathGuns).
    private bool noDeathGuns;

    internal void BlowUpQuietly()
    {
        noDeathGuns = true;
        deathShots.Clear();
        Finish(true, false, false);
        if (!IsMain) respawnAt = -1;
    }

    // Goes away without an explosion, death guns or death summons (taken away by its summoner, or a state with despawn). Same rule
    // as the server (KillReason.Fizzled).
    internal void Vanish()
    {
        deathShots.Clear();
        Finish(false, true);
        // Only the edited unit comes back: a formation piece sent away stays gone (Finish would bring it back like a death).
        if (!IsMain) respawnAt = -1;
    }

    private void Finish(bool exploded, bool silent = false, bool leavesSummons = true)
    {
        diesAt = -1;
        Dead = true;
        Exploded = exploded;
        Vel = 0f;
        DiedAt = world.Time;
        respawnAt = world.Time + 1.5;
        Log(silent ? "vanished" : exploded ? "exploded" : "destroyed");
        if (!silent && leavesSummons && !noDeathGuns) world.QueueDeathSummons(this);
        if (!silent && !noDeathGuns && Brain != null && Brain.DeathBark.Length > 0)
            Log("dialogue box: " + Brain.DeathBark + (Brain.DeathBarkPortrait.Length > 0 ? ", portrait " + Brain.DeathBarkPortrait : ""));
    }

    private void Log(string text) => world.Log(IsMain ? text : Label + ": " + text);

    // ------------------------------------------------------------------ step

    internal void Step(float dt)
    {
        if (Dead)
        {
            if (world.AutoRespawn && !IsSummon && respawnAt >= 0 && world.Time >= respawnAt)
            {
                Spawn(SpawnX, SpawnY);
                if (IsMain)
                {
                    world.ClearSummons();
                    world.RespawnFormation();
                }
            }
            return;
        }
        if (diesAt >= 0)
        {
            StepDeathGuns();
            return;
        }
        if (HealthDrainPerSecond > 0f) Damage(HealthDrainPerSecond * dt);
        if (!Dead && diesAt < 0) StepBody(dt);
    }

    private const float SimRoomHalf = 15f;   // half the side of the square that stands for the room (outsideRoom)
    private const float SimArenaHalf = 40f;   // the arena square of enemies.json (outsideArena), around the main unit's birth

    private bool IsSummon => Role == RoleSummon;

    private void StepBody(float dt)
    {
        bool hasTarget = world.PlayerAlive && world.PlayerVisible;
        float speedMult = Math.Max(0.01f, Tuning.SpeedMult);
        float velMax = Unit.VelMax * speedMult;
        float velMin = Math.Min(Unit.VelMin * speedMult, velMax);
        float maxTurn = (Unit.Turn > 1f ? Unit.Turn : 120f) * Math.Max(0.01f, Tuning.TurnMult);

        AiOutput? o = null;
        if (runtime != null)
        {
            bool hasLeader = Leader != null && !Leader.Dead;
            var sense = new AiSense
            {
                X = X, Y = Y, Rot = Rot, Vel = Vel, VelMin = velMin, VelMax = velMax,
                HomeX = HomeX, HomeY = HomeY, HealthFraction = Health / MaxHealth,
                HasTarget = hasTarget, TargetX = world.PlayerX, TargetY = world.PlayerY, TargetVX = world.PlayerVX, TargetVY = world.PlayerVY,
                HasLeader = hasLeader, LeaderX = hasLeader ? Leader!.X : 0f, LeaderY = hasLeader ? Leader!.Y : 0f,
                Now = world.Time, Dt = dt, LastHitAt = lastHitAt, SummonsAlive = world.CountSummons(this),
                CountMatching = (unit, role) => world.CountMatching(this, unit, role),
                SummonInState = (unit, state) => world.SummonInState(this, unit, state),
                HasSummoner = Summoner != null && !Summoner.Dead,
                SummonerX = Summoner != null ? Summoner.X : 0f, SummonerY = Summoner != null ? Summoner.Y : 0f,
                SummonerRot = Summoner != null ? Summoner.Rot : 0f,
                HasSummonerSummoner = Summoner is { Dead: false, Summoner.Dead: false },
                SummonerSummonerX = Summoner?.Summoner?.X ?? 0f, SummonerSummonerY = Summoner?.Summoner?.Y ?? 0f,
                CountSiblings = name => world.CountSiblings(this, name),
                SiblingDistance = name => world.SiblingDistance(this, name),
                SiblingPlaces = () => world.SiblingPlaces(this),
                SummonerState = Summoner != null && !Summoner.Dead ? Summoner.StateId : "",
                SummonerDied = Summoner != null && Summoner.Dead,
                HasSpot = HasSpot, SpotX = SpotX, SpotY = SpotY, Signals = Signals,
                // The simulator has no rooms: a square around where the unit was born stands for one.
                HasRoom = true, RoomX = HomeX, RoomY = HomeY,
                RoomOutside = AiMath.Distance(0f, 0f, Math.Max(0f, Math.Abs(X - HomeX) - SimRoomHalf), Math.Max(0f, Math.Abs(Y - HomeY) - SimRoomHalf)),
                ArenaOutside = Math.Max(Math.Abs(X - world.Main.HomeX), Math.Abs(Y - world.Main.HomeY)) - SimArenaHalf
            };
            o = runtime.Step(sense);
            // Every second or so: the log names it once.
            if (o.LoopEffect.Length > 0 && !loopEffectLogged)
            {
                loopEffectLogged = true;
                Log("repeated effect: " + o.LoopEffect + ", every " + runtime.Brain.LoopEffectEvery.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " s");
            }
            if (o.Entered)
            {
                Log((o.PreviousState == null ? "state \"" : "state \"" + o.PreviousState.Id + "\" -> \"") + o.State.Id + "\"" +
                    (o.State.BehaviorId.Length > 0 ? "  (behavior " + o.State.BehaviorId + ")" : ""));
                foreach (AiCompiledState entered in o.EnteredStates)
                {
                    if (entered.Message.Length > 0) Log("message: " + entered.Message);
                    if (entered.Bark.Length > 0)
                    {
                        if (entered.BarkBy.Length == 0) Log("bark: " + entered.Bark);
                        else if (world.CountSiblings(this, entered.BarkBy) > 0) Log("bark: " + entered.Bark + ", said by " + entered.BarkBy);
                        else Log("bark not said: no " + entered.BarkBy);
                    }
                    if (entered.Emote.Length > 0)
                    {
                        Log("icon over its head: " + entered.Emote);
                        Emote = entered.Emote;
                        EmoteUntil = world.Time + AiCatalog.EmoteSeconds(entered.Emote);
                    }
                    // "none" takes the look off, the same as the server. Any other name stays until another state changes it.
                    if (entered.Effect.Length > 0)
                        VisualEffect = entered.Effect.Equals("none", StringComparison.OrdinalIgnoreCase) ? "" : entered.Effect;
                    else if (entered.ClearEffect) VisualEffect = "";
                    if (entered.Effect2.Length > 0) VisualEffect2 = entered.Effect2;
                    else if (entered.ClearEffect) VisualEffect2 = "";
                    if (entered.Warning.Length > 0) Log("warning: " + entered.Warning);
                    if (entered.Trail.Length > 0) Log("engine trail: " + entered.Trail);
                    if (entered.Homing.HasValue) Homing = entered.Homing.Value;
                    if (entered.DespawnSummons)
                    {
                        int gone = world.DespawnSummons(this, entered);
                        if (gone > 0) Log(gone + " summon(s) vanish");
                    }
                    if (entered.Heal > 0f)
                    {
                        Damage(-entered.Heal);
                        Log("heals " + (entered.Heal * 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "% of its health");
                    }
                }
                if (o.ReloadGuns)
                {
                    ReloadGuns(o, world.Time);
                    Log("guns reloaded");
                }
            }
            // A state with "despawn": the unit leaves. It comes back like a dead one when the simulator brings units back.
            if (o.Despawn)
            {
                Log("leaves");
                Vanish();
                respawnAt = world.Time + 1.5;
                return;
            }
            // A state that turns the unit into another unit: the new body and AI start next tick.
            if (o.BecomeState != null && ApplyBecome(o.BecomeState, false)) return;
            foreach (AiSummonOrder order in o.Summons)
            {
                Log("summons " + order.Count + " x " + order.Type);
                TotalSummoned += order.Count;
                world.Summon(this, order);
            }
            SetAiShield(o.ShieldOn, o.ShieldEffect);
            if (o.Explode)
            {
                if (o.State.SelfDestruct) world.Blast(this, o.State);
                if (o.State.SelfDestruct && o.State.NoDeathGuns) noDeathGuns = true;
                Die(true);
                return;
            }
            // The AI's durationSeconds, counted from the moment the unit wakes (0.3 s after it is born, as on the server).
            if (Brain != null && Brain.DurationSeconds > 0f && !Downed && world.Time >= bornAt + 0.3 + Brain.DurationSeconds)
            {
                Log("lived its " + Brain.DurationSeconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " s");
                Die(true);
                return;
            }
            if (o.UseBuiltin) ApproximateBuiltin(o, velMax, hasTarget);

            // The user flies the unit (the leader): to a point, or not at all. The AI still decides the state and the shooting.
            if (Control == AiSimControl.Goal)
            {
                o.Hold = false;
                o.TargetX = GoalX;
                o.TargetY = GoalY;
                o.TargetVel = AiMath.Distance(X, Y, GoalX, GoalY) < 1.5f ? 0f : velMax * 0.8f;
            }
            else if (Control == AiSimControl.Still)
            {
                o.Hold = true;
                o.TargetVel = 0f;
            }
        }

        bool placed = (Glued && !LeftPlace) || Control == AiSimControl.Driven;
        if (o != null && !placed && o.Thrown && Control == AiSimControl.Ai)
        {
            // Thrown (the toss move), as the server applies it.
            Thrown = true;
            AiMotion.Thrown(ref X, ref Y, ref Rot, ref Vel, o, AiMotion.ScaledSpin(o.SpinRate, o.TurnMult, Tuning.TurnMult), dt);
        }
        else if (o != null && !placed)
        {
            if (Thrown)
            {
                Thrown = false;
                Vel = 0f;
            }
            if (o.TopSpeed > 0f)
            {
                velMax = o.TopSpeed;
                velMin = Math.Min(velMin, velMax);
            }
            float turn = Math.Max(maxTurn * Math.Max(0.05f, o.TurnMult), o.MinTurn);
            float homeLimit = Brain?.HomeLimit ?? 0f;
            AiMath.HoldNearHome(ref o.TargetX, ref o.TargetY, HomeX, HomeY, homeLimit);
            if (o.Slide)
                AiMotion.Slide(ref X, ref Y, ref Rot, ref Vel, out _, o.TargetX, o.TargetY, o.Hold ? 0f : o.TargetVel, velMax, turn,
                    AiMotion.ScaledSpin(o.SpinRate, o.TurnMult, Tuning.TurnMult), o.FaceRot, dt, o.Accel);
            else
                AiMotion.Steer(ref X, ref Y, ref Rot, ref Vel, o.TargetX, o.TargetY, o.TargetVel, velMin, velMax, turn, o.Hold, dt, o.Accel);
            AiMath.HoldNearHome(ref X, ref Y, HomeX, HomeY, homeLimit);
        }

        Fire(o, hasTarget);
    }

    // The server's built-in flights are not in the shared core: the simulator only draws something close, so a state that
    // uses one can still be tried (circle and chase orbit, charge goes straight at the player, turrets stand still).
    private void ApproximateBuiltin(AiOutput o, float velMax, bool hasTarget)
    {
        string flight = o.Builtin.Length > 0 ? o.Builtin : Tuning.Builtin;
        o.Hold = false;
        switch (flight)
        {
            case "turret":
                o.Hold = true;
                o.TargetVel = 0f;
                break;
            case "fixed":
            case "idle":
            case "mine":
                // Stand where it was placed. The builtin case above aims the target at the player, and Steer would
                // turn the body that way even with no speed (the Laser Fence must keep its pattern, not look at the player).
                o.Hold = true;
                o.Slide = true;
                o.FaceRot = Rot;
                o.TargetX = X;
                o.TargetY = Y;
                o.TargetVel = 0f;
                break;
            case "charge":
            case "kamikaze":
                o.TargetVel = velMax * o.SpeedMult;
                break;
            case "circle":
            case "chase":
            default:
            {
                if (hasTarget)
                {
                    float heading = AiMath.Heading(world.PlayerX, world.PlayerY, X, Y);
                    float a = (heading + (flight == "circle" ? 75f : 30f)) * AiMath.Rad;
                    o.TargetX = world.PlayerX + MathF.Sin(a) * 12f;
                    o.TargetY = world.PlayerY + MathF.Cos(a) * 12f;
                }
                o.TargetVel = velMax * 0.75f * o.SpeedMult;
                break;
            }
        }
    }

    // The mount clocks of the game (GunMountInfo.Sync / MaybeReload), for a unit whose mounts follow each other (the server does the same,
    // Enemies.TickMounts): when the unit wakes, every mount starts empty and reloads its syncOffset later; whenever a mount reloads, the
    // mounts that follow it are emptied and reload their syncOffset later, so their bursts start in step with it.
    private void TickMounts(double now)
    {
        MountSyncPlan? plan = syncPlan;
        if (plan == null || plan.Parent.Length != guns.Count) return;
        if (!mountsSynced)
        {
            mountsSynced = true;
            for (int i = 0; i < guns.Count; i++)
            {
                guns[i].Ammo = 0;
                guns[i].NextShot = now;
                guns[i].ReloadUntil = now + plan.Offset[i];
            }
        }
        for (int i = 0; i < guns.Count; i++)
        {
            SimGun gun = guns[i];
            if (gun.Ammo > 0 || now < gun.ReloadUntil) continue;
            gun.Ammo = Math.Max(1, gun.Model.Burst);
            foreach (int child in plan.Children[i])
            {
                guns[child].Ammo = 0;
                guns[child].NextShot = now;
                guns[child].ReloadUntil = now + plan.Offset[child];
            }
        }
    }

    // A state with fire.reload just started: the guns it fires start over, empty and ready after their syncOffset (0 for a mount that
    // follows none). Same rule as the server (Enemies.ReloadStateGuns).
    private void ReloadGuns(AiOutput o, double now)
    {
        MountSyncPlan? plan = syncPlan;
        for (int i = 0; i < guns.Count; i++)
        {
            SimGun gun = guns[i];
            if (o.Guns.Length > 0 && Array.IndexOf(o.Guns, gun.Model.Index) < 0) continue;
            gun.Ammo = 0;
            gun.NextShot = now;
            gun.ReloadUntil = now + (plan != null && i < plan.Offset.Length ? plan.Offset[i] : 0f);
        }
    }

    // The bullets of one shot are centered on the mount direction and GunPattern.MultiSpread degrees apart (a 360 degree
    // mount with several bullets throws a ring). A speed of 0 stays put: the trail the Worker Bee leaves behind.
    private void Shoot(AiGunStats m, float rotation, bool tracer = false)
    {
        int bullets = Math.Max(1, m.Multi);
        float bulletGap = GunPattern.Spread(m.Pattern, bullets, m.Arc);
        float shotSpeed = m.Speed <= 0.05f ? 0f : m.Speed;
        // Where the client makes each bullet (GunWielder.CreateBullets): the mount's place on the unit and the side by side
        // step of a shot, both turned with the unit, then the length of the barrel along the bullet's own way.
        float facing = Rot * AiMath.Rad;
        float sin = MathF.Sin(facing), cos = MathF.Cos(facing);
        float barrel = m.Pattern?.FlashOffset ?? 0f;
        for (int i = 0; i < bullets; i++)
        {
            float place = i - (bullets - 1) * 0.5f;
            float spread = place * bulletGap;
            float degrees = Rot + rotation + spread;
            float heading = degrees * AiMath.Rad;
            float right = m.OffsetX + place * (m.Pattern?.MultiOffsetX ?? 0f);
            float ahead = m.OffsetY + place * (m.Pattern?.MultiOffsetY ?? 0f);
            float x = X + right * cos + ahead * sin + MathF.Sin(heading) * barrel;
            float y = Y - right * sin + ahead * cos + MathF.Cos(heading) * barrel;
            var shot = new AiSimBullet
            {
                X = x, Y = y,
                VX = MathF.Sin(heading) * shotSpeed,
                VY = MathF.Cos(heading) * shotSpeed,
                Life = m.Duration > 0.05f ? m.Duration : 1.5f,
                Gun = m.Index,
                Source = m,
                Heading = degrees,
                Multiple = Math.Clamp(Tuning.DamageMultiple, 1, 10),
                Harmless = tracer,
                StartX = x, StartY = y,
                DirX = MathF.Sin(heading), DirY = MathF.Cos(heading),
                Speed = tracer && bullets == 1 ? shotSpeed : 0f
            };
            world.Bullets.Add(shot);
            if (m.Look == null || m.Look.Flash) world.AddEffect(AiSimFxKind.Muzzle, shot);
        }
    }

    // Same rules as Enemies.Fire of the server: burst of shots at the fire rate, then the reload.
    private void Fire(AiOutput? o, bool hasTarget)
    {
        double now = world.Time;
        // The AI's own delay wins over the unit type's when it sets one (the server's Enemies.FirstShotDelay).
        if (now < bornAt + 0.3 + Math.Max(0f, Brain?.FirstShotDelay ?? Tuning.FirstShotDelay)) return;
        // Guns that take turns (fire.oneAtATime), the same rule as the server. It takes two guns to take turns.
        bool oneAtATime = o != null && o.OneAtATime && ActiveGuns().Take(2).Count() > 1;
        // The mounts' own clocks run whether or not the unit shoots now (the client ticks every mount every frame). Guns that take
        // turns follow no clock but their own.
        if (!oneAtATime) TickMounts(now);
        if (o == null || !o.FireEnabled) return;
        // Always fire: no player needed and the range is not read. Same rule as the server (Enemies.Fire).
        bool always = o.AlwaysFire;
        if (!hasTarget && !always) return;

        float rateMult = Tuning.FireRateMult > 0f ? Tuning.FireRateMult : 1f;
        rateMult *= o.RateMult > 0f ? o.RateMult : 0.0001f;
        float lead = o.AimLead >= 0f ? o.AimLead : Tuning.AimLead;

        if (oneAtATime && !turns.Ready(now)) return;
        for (int step = 0; step < guns.Count; step++)
        {
            // Every gun in order, or (one at a time) from the gun that holds the turn until one takes it.
            int at = oneAtATime ? turns.Gun(step, guns.Count) : step;
            SimGun gun = guns[at];
            AiGunStats m = gun.Model;
            bool tracer = m.Damage <= 0f && o.IsTracer(m.Index);
            bool plain = m.Damage <= 0f && !tracer && o.IsHarmless(m.Index);
            if (!tracer && !plain && o.Guns.Length > 0 && Array.IndexOf(o.Guns, m.Index) < 0) continue;
            if (m.Damage <= 0f && !tracer && !plain) continue;
            if (tracer && !hasTarget) continue;
            // fire.sweep, the same rule as the server.
            if (o.Sweep && m.Pattern != null && StateTime < m.Pattern.SyncOffset) continue;

            int burst = o.BurstOf(m.Index, m.Burst);
            if (gun.Ammo <= 0 && now >= gun.ReloadUntil) gun.Ammo = burst;
            // Loaded with the gun's own burst (at birth, by a mount it follows, in another state): the state's number is the limit.
            else if (gun.Ammo > burst) gun.Ammo = burst;
            if (gun.Ammo <= 0) continue;    // cooling down (with turns: the next gun may have it)
            // Between two shots of its burst: with turns, the others wait for it.
            if (now < gun.NextShot)
            {
                if (!oneAtATime) continue;
                turns.Hold(at);
                return;
            }

            float tx = world.PlayerX;
            float ty = world.PlayerY;
            float dist = AiMath.Distance(X, Y, tx, ty);
            float range = o.Range > 0f ? o.Range : (Tuning.ShotRange > 0f ? Tuning.ShotRange : AiGunAim.Range(m.Speed, m.Duration, m.Range));
            // Same rule as the server: a bullet that does not travel is a marker left on the path (the Worker Bee's trail, the
            // Ghost Train's track).
            bool marker = AiGunAim.IsMarker(m.Mode, m.Arc, m.Speed);
            if (!marker && (!always || tracer) && dist > range) continue;

            if (hasTarget && lead > 0f && m.Speed > 0.5f)
            {
                float t = dist / m.Speed * lead;
                tx += world.PlayerVX * t;
                ty += world.PlayerVY * t;
            }
            bool fixedMouth = o.UseBuiltin && (o.Builtin == "fixed" || o.Builtin == "mine" || o.Builtin == "idle");
            // With no player to aim at, an always-firing gun aims along its own mount.
            float relative = hasTarget ? AiMath.AngleDifference(Rot, AiMath.Heading(X, Y, tx, ty)) : m.Angle;
            float rotation;
            if (fixedMouth || marker) rotation = m.Angle;
            else if (!AiGunAim.TryAim(m.Mode, m.Angle, m.Arc, burst, gun.Ammo, ref gun.Turn, ref gun.Reverse, Tuning.FreeAim, relative, now,
                    out rotation, AiGunAim.IsAnyDirection(m.Mode, m.Arc, m.Name), m.Pattern, m.Multi))
            {
                // The player is outside the gun's arc: an always-firing gun shoots out of its mouth anyway.
                if (!always || tracer) continue;
                rotation = m.Angle;
            }

            Shoot(m, rotation, tracer);
            ShotsFired++;
            gun.Ammo--;

            float fireRate = (m.FireRate > 0.05f ? m.FireRate : 2f) * rateMult;
            double between = 1.0 / Math.Max(0.05f, fireRate);
            gun.NextShot = now + between;
            double reload = Math.Max(0f, m.Reload) / Math.Max(0.05f, rateMult);
            gun.ReloadUntil = now + Math.Max(reload, between);
            if (!oneAtATime) continue;
            turns.Hold(at);
            if (turns.Fired(burst, gun.Ammo, fireRate, o.TurnSeconds, gun.NextShot)) gun.Ammo = 0;
            return;
        }
    }
}
