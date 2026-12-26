using SteambirdsShared;

namespace SteambirdsAi;

// A simulated unit: its life (spawn, damage, death, death guns).
public sealed partial class AiSimUnit
{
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
        StartSpawnProtection();
        Dead = false;
        Exploded = false;
        Signals.Clear();
        DiedAt = -1;
        respawnAt = -1;
        lastHitAt = -1;
        lastHealedAt = -1;
        diesAt = -1;
        Downed = false;
        deathShots.Clear();
        activeAt = world.Time + AiBirth.Sleep(Unit.PodSeconds);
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
        if (runtime != null) Log(Msg.F("start in state \"{0}\"", runtime.State.Id));
        if (Unit.PodSeconds > 0f) Vel = 0f;
        ShowFirstState();
    }

    // What shows of the first state while the unit still sleeps: its look and its shield, as on the server (Enemies.HoldSpawnShield).
    private void ShowFirstState()
    {
        if (runtime == null) return;
        AiCompiledState first = runtime.State;
        if (!first.Effect.Equals("none", StringComparison.OrdinalIgnoreCase)) VisualEffect = first.Effect;
        if (first.Shield) SetAiShield(true, first.ShieldEffect);
    }

    private void ResetGuns()
    {
        guns.Clear();
        strayNumbers = null;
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
            Log(Msg.F("it should become '{0}', which is not known here: it stays as it is", state.Becomes));
            return false;
        }
        AiBrain? brain = setup.Brain;
        if (state.BecomesAi.Length > 0)
        {
            AiBrain? picked = world.BrainResolver?.Invoke(AiCatalog.IdOfReference(state.BecomesAi));
            if (picked != null) brain = picked;
            else Log(Msg.F("the AI '{0}' for '{1}' is not known here: the unit's own AI runs", state.BecomesAi, state.Becomes));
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
        StartSpawnProtection();
        Vel = Math.Min(Vel, Unit.VelMax * Math.Max(0.01f, Tuning.SpeedMult));
        aiWantsShield = false;
        PublishShield();
        VisualEffect = "";
        VisualEffect2 = "";
        Homing = false;
        activeAt = world.Time + AiBirth.BecomeGapSeconds + AiBirth.SleepSeconds;
        ResetGuns();
        runtime = brain == null ? null : new AiRuntime(brain, world.Rng, startState);
        ShowFirstState();
        string was = from.Length > 0 ? " " + Msg.F("(was {0})", from) : "";
        string ai = ", " + (runtime != null ? Msg.F("AI {0} in state \"{1}\"", brain!.Id, runtime.State.Id) : Msg.T("no AI"));
        Log(Msg.F("became {0}{1}{2}", Unit.Name, was, ai));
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
            if (fraction >= 0.02f) Log(Msg.T("hit ignored: shield"));
            return;
        }
        if (fraction > 0f && SpawnProtected)
        {
            if (fraction >= 0.02f) Log(Msg.T("hit ignored: spawn protection"));
            return;
        }
        // A hit takes only the share the AI state lets through (AiStateFile.DamageTaken). 2 and more is a kill order (a link of a
        // formation), not a hit.
        if (fraction > 0f && fraction < 2f && runtime != null && runtime.Out.DamageTaken != 1f)
        {
            float share = Math.Max(0f, runtime.Out.DamageTaken);
            if (share <= 0f)
            {
                if (fraction >= 0.02f) Log(Msg.T("hit ignored: takes no damage in this state"));
                return;
            }
            fraction *= share;
        }
        float before = Health;
        Health = Math.Clamp(Health - MaxHealth * fraction, 0f, MaxHealth);
        if (fraction > 0f)
        {
            lastHitAt = world.Time;
            runtime?.RecordDamage(before - Health, MaxHealth, world.Time);
        }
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
        Log(Msg.T("shot down: goes to its downed state instead of dying"));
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
        Log(Msg.T("fires its death guns"));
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
        Log(silent ? Msg.T("vanished") : exploded ? Msg.T("exploded") : Msg.T("destroyed"));
        if (!silent && leavesSummons && !noDeathGuns) world.QueueDeathSummons(this);
        if (!silent && !noDeathGuns && Brain != null && Brain.DeathBark.Length > 0)
            Log(Brain.DeathBarkPortrait.Length > 0 ? Msg.F("dialogue box: {0}, portrait {1}", Brain.DeathBark, Brain.DeathBarkPortrait) : Msg.F("dialogue box: {0}", Brain.DeathBark));
    }

    private void Log(string text) => world.Log(IsMain ? text : Label + ": " + text);
}
