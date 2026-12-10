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
    Still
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
    private AiRuntime? runtime;
    public int LegsDone => runtime?.LegsDone ?? 0;
    private double respawnAt = -1;
    private double bornAt;
    private double lastHitAt = -1;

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
    public bool ShieldSuppressed;

    // Where the unit starts, and where it comes back when it dies.
    public float SpawnX, SpawnY;

    // The user takes over the flight: toward a point, or standing still. The AI keeps running (its states, its shooting).
    public AiSimControl Control { get; set; } = AiSimControl.Ai;
    public float GoalX, GoalY;

    public float X, Y, Rot, Vel;
    // Degrees the body is turned on top of the heading its formation gives it (the spinRate of its AI state).
    public float SpinAngle;
    public float HomeX, HomeY;
    public float Health, MaxHealth;
    public bool Dead;
    public bool Exploded;
    public float HealthDrainPerSecond;
    public double DiedAt = -1;
    // When the unit that summoned this one was first seen dead (-1 = it is alive): AiSim.KillOrphanedSummons.
    public double SummonerLostAt = -1;
    public int ShotsFired;

    public bool Shielded { get; private set; }

    // The AI state and the formation each ask for a shield on their own. The unit is shielded while either one still
    // wants it. The log is written only when that result changes: a formation that renews the shield every tick must
    // not look like the shield falling off.
    private bool aiWantsShield;
    private bool formationWantsShield;
    private string shieldEffect = "";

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
        // A steps path and a fixed pattern face up the map, not the player. An aimed gun still tracks on its mount.
        Rot = Brain != null && Brain.BodyIgnoresPlayer() ? 0f : AiMath.Heading(x, y, world.PlayerX, world.PlayerY);
        MaxHealth = Math.Max(1f, Unit.MaxHealth * Math.Max(0.01f, Tuning.HealthMult));
        Health = MaxHealth;
        Dead = false;
        Exploded = false;
        DiedAt = -1;
        respawnAt = -1;
        lastHitAt = -1;
        bornAt = world.Time;
        Shielded = false;
        aiWantsShield = false;
        formationWantsShield = false;
        shieldEffect = "";
        VisualEffect = "";
        Homing = false;
        Vel = (Unit.VelMin + Unit.VelMax) * 0.5f * Math.Max(0.01f, Tuning.SpeedMult);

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
        if (Dead) return;
        if (Shielded && fraction > 0f)
        {
            if (fraction >= 0.02f) Log("hit ignored: shield");
            return;
        }
        Health = Math.Clamp(Health - MaxHealth * fraction, 0f, MaxHealth);
        if (fraction > 0f) lastHitAt = world.Time;
        if (Health <= 0f) Die(false);
    }

    internal void Die(bool exploded)
    {
        Dead = true;
        Exploded = exploded;
        Vel = 0f;
        DiedAt = world.Time;
        respawnAt = world.Time + 1.5;
        Log(exploded ? "exploded" : "destroyed");
        world.QueueDeathSummons(this);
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
        if (HealthDrainPerSecond > 0f) Damage(HealthDrainPerSecond * dt);
        if (!Dead) StepBody(dt);
    }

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
                HasSummoner = Summoner != null && !Summoner.Dead,
                SummonerX = Summoner != null ? Summoner.X : 0f, SummonerY = Summoner != null ? Summoner.Y : 0f,
                SummonerRot = Summoner != null ? Summoner.Rot : 0f,
                CountSiblings = name => world.CountSiblings(this, name),
                SummonerState = Summoner != null && !Summoner.Dead ? Summoner.StateId : ""
            };
            o = runtime.Step(sense);
            if (o.Entered)
            {
                Log((o.PreviousState == null ? "state \"" : "state \"" + o.PreviousState.Id + "\" -> \"") + o.State.Id + "\"" +
                    (o.State.BehaviorId.Length > 0 ? "  (behavior " + o.State.BehaviorId + ")" : ""));
                foreach (AiCompiledState entered in o.EnteredStates)
                {
                    if (entered.Message.Length > 0) Log("message: " + entered.Message);
                    if (entered.Bark.Length > 0) Log("bark: " + entered.Bark);
                    if (entered.Emote.Length > 0)
                    {
                        Log("icon over its head: " + entered.Emote);
                        Emote = entered.Emote;
                        EmoteUntil = world.Time + AiCatalog.EmoteSeconds(entered.Emote);
                    }
                    if (entered.Effect.Length > 0) VisualEffect = entered.Effect;
                    if (entered.Homing.HasValue) Homing = entered.Homing.Value;
                }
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
                Die(true);
                return;
            }
            // The AI's durationSeconds, counted from the moment the unit wakes (0.3 s after it is born, as on the server).
            if (Brain != null && Brain.DurationSeconds > 0f && world.Time >= bornAt + 0.3 + Brain.DurationSeconds)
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

        if (o != null && !Glued)
        {
            if (o.TopSpeed > 0f)
            {
                velMax = o.TopSpeed;
                velMin = Math.Min(velMin, velMax);
            }
            float turn = maxTurn * Math.Max(0.05f, o.TurnMult);
            if (o.Slide)
                AiMotion.Slide(ref X, ref Y, ref Rot, ref Vel, out _, o.TargetX, o.TargetY, o.Hold ? 0f : o.TargetVel, velMax, turn,
                    AiMotion.ScaledSpin(o.SpinRate, o.TurnMult, Tuning.TurnMult), o.FaceRot, dt);
            else
                AiMotion.Steer(ref X, ref Y, ref Rot, ref Vel, o.TargetX, o.TargetY, o.TargetVel, velMin, velMax, turn, o.Hold, dt);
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

    // Same rules as Enemies.Fire of the server: burst of shots at the fire rate, then the reload.
    private void Fire(AiOutput? o, bool hasTarget)
    {
        double now = world.Time;
        // The AI's own delay wins over the unit type's when it sets one (the server's Enemies.FirstShotDelay).
        if (now < bornAt + 0.3 + Math.Max(0f, Brain?.FirstShotDelay ?? Tuning.FirstShotDelay)) return;
        // The mounts' own clocks run whether or not the unit shoots now (the client ticks every mount every frame).
        TickMounts(now);
        if (o == null || !o.FireEnabled) return;
        // Always fire: no player needed and the range is not read. Same rule as the server (Enemies.Fire).
        bool always = o.AlwaysFire;
        if (!hasTarget && !always) return;

        float rateMult = Tuning.FireRateMult > 0f ? Tuning.FireRateMult : 1f;
        rateMult *= o.RateMult > 0f ? o.RateMult : 0.0001f;
        float lead = o.AimLead >= 0f ? o.AimLead : Tuning.AimLead;

        foreach (SimGun gun in guns)
        {
            AiGunStats m = gun.Model;
            if (o.Guns.Length > 0 && Array.IndexOf(o.Guns, m.Index) < 0) continue;
            if (m.Damage <= 0f) continue;

            if (gun.Ammo <= 0)
            {
                if (now < gun.ReloadUntil) continue;
                gun.Ammo = Math.Max(1, m.Burst);
            }
            if (now < gun.NextShot) continue;

            float tx = world.PlayerX;
            float ty = world.PlayerY;
            float dist = AiMath.Distance(X, Y, tx, ty);
            float range = o.Range > 0f ? o.Range : (Tuning.ShotRange > 0f ? Tuning.ShotRange : AiGunAim.Range(m.Speed, m.Duration, m.Range));
            // Same rule as the server: a speed-0 JustShootDammit bullet is a marker left on the path (the Worker Bee's trail).
            bool marker = m.Mode == 7 && m.Speed <= 0.05f;
            if (!marker && !always && dist > range) continue;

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
            else if (!AiGunAim.TryAim(m.Mode, m.Angle, m.Arc, m.Burst, gun.Ammo, ref gun.Turn, ref gun.Reverse, Tuning.FreeAim, relative, now,
                    out rotation, AiGunAim.IsAnyDirection(m.Mode, m.Arc, m.Name), m.Pattern, m.Multi))
            {
                // The player is outside the gun's arc: an always-firing gun shoots out of its mouth anyway.
                if (!always) continue;
                rotation = m.Angle;
            }

            // The bullets of one shot are centered on the mount direction and GunPattern.MultiSpread degrees apart (a 360 degree
            // mount with several bullets throws a ring). A speed of 0 stays put: the trail the Worker Bee leaves behind.
            int bullets = Math.Max(1, m.Multi);
            float bulletGap = GunPattern.Spread(m.Pattern, bullets, m.Arc);
            float shotSpeed = m.Speed <= 0.05f ? 0f : m.Speed;
            for (int i = 0; i < bullets; i++)
            {
                float spread = (i - (bullets - 1) * 0.5f) * bulletGap;
                float heading = (Rot + rotation + spread) * AiMath.Rad;
                world.Bullets.Add(new AiSimBullet
                {
                    X = X, Y = Y,
                    VX = MathF.Sin(heading) * shotSpeed,
                    VY = MathF.Cos(heading) * shotSpeed,
                    Life = m.Duration > 0.05f ? m.Duration : 1.5f,
                    Gun = m.Index
                });
            }
            ShotsFired++;
            gun.Ammo--;

            float fireRate = (m.FireRate > 0.05f ? m.FireRate : 2f) * rateMult;
            double between = 1.0 / Math.Max(0.05f, fireRate);
            gun.NextShot = now + between;
            double reload = Math.Max(0f, m.Reload) / Math.Max(0.05f, rateMult);
            gun.ReloadUntil = now + Math.Max(reload, between);
        }
    }
}
