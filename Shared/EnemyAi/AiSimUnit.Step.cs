using SteambirdsShared;

namespace SteambirdsAi;

// A simulated unit: the step of each tick (motion, flight, built-in behaviors).
public sealed partial class AiSimUnit
{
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
        if (Unit.RegenPerSecond > 0f) Regenerate(dt);
        if (HealthDrainPerSecond > 0f) Damage(HealthDrainPerSecond * dt);
        if (!Dead && diesAt < 0) StepBody(dt);
    }

    private const float SimRoomHalf = 15f;   // half the side of the square that stands for the room (outsideRoom)
    private const float SimArenaHalf = 40f;   // the arena square of enemies.json (outsideArena), around the main unit's birth

    private bool IsSummon => Role == RoleSummon;

    // What the AI of this unit senses now: what a tick gives its runtime, and what a display asks the conditions about (Holds).
    private AiSense Sense(float dt)
    {
        float speedMult = Math.Max(0.01f, Tuning.SpeedMult);
        float velMax = Unit.VelMax * speedMult;
        bool hasLeader = Leader != null && !Leader.Dead;
        return new AiSense
        {
            X = X, Y = Y, Rot = Rot, Vel = Vel, VelMin = Math.Min(Unit.VelMin * speedMult, velMax), VelMax = velMax,
            HomeX = HomeX, HomeY = HomeY, HealthFraction = Health / MaxHealth,
            HasTarget = world.PlayerAlive && world.PlayerVisible,
            TargetX = world.PlayerX, TargetY = world.PlayerY, TargetVX = world.PlayerVX, TargetVY = world.PlayerVY,
            HasLeader = hasLeader, LeaderX = hasLeader ? Leader!.X : 0f, LeaderY = hasLeader ? Leader!.Y : 0f,
            Now = world.Time, Dt = dt, LastHitAt = lastHitAt, LastHealedAt = lastHealedAt, SummonsAlive = world.CountSummons(this),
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
            ArenaOutside = Math.Max(Math.Abs(X - world.Main.HomeX), Math.Abs(Y - world.Main.HomeY)) - SimArenaHalf,
            World = ViewForBrain(), LeashRange = LeashRangeNow()
        };
    }

    private void StepBody(float dt)
    {
        // A new unit sleeps for a moment, as on the server: no AI, flight or guns.
        if (Sleeping) return;
        AiSense sense = Sense(dt);
        bool hasTarget = sense.HasTarget;
        float velMax = sense.VelMax;
        float velMin = sense.VelMin;
        float maxTurn = (Unit.Turn > 1f ? Unit.Turn : 120f) * Math.Max(0.01f, Tuning.TurnMult);

        AiOutput? o = null;
        if (runtime != null)
        {
            o = runtime.Step(sense);
            StepLook(o);
            ApplyWorldOutput(o);
            // Every second or so: the log names it once.
            if (o.LoopEffect.Length > 0 && !loopEffectLogged)
            {
                loopEffectLogged = true;
                Log(Msg.F("repeated effect: {0}, every {1} s", o.LoopEffect, runtime.Brain.LoopEffectEvery.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
            }
            if (o.Entered)
            {
                string behaviorNote = o.State.BehaviorId.Length > 0 ? "  " + Msg.F("(behavior {0})", o.State.BehaviorId) : "";
                Log((o.PreviousState == null ? Msg.F("state \"{0}\"", o.State.Id) : Msg.F("state \"{0}\" -> \"{1}\"", o.PreviousState.Id, o.State.Id)) + behaviorNote);
                foreach (AiCompiledState entered in o.EnteredStates)
                {
                    if (entered.Message.Length > 0) Log(Msg.F("message: {0}", entered.Message));
                    if (entered.Bark.Length > 0)
                    {
                        if (entered.BarkBy.Length == 0) Log(Msg.F("bark: {0}", entered.Bark));
                        else if (world.CountSiblings(this, entered.BarkBy) > 0) Log(Msg.F("bark: {0}, said by {1}", entered.Bark, entered.BarkBy));
                        else Log(Msg.F("bark not said: no {0}", entered.BarkBy));
                    }
                    if (entered.Emote.Length > 0)
                    {
                        Log(Msg.F("icon over its head: {0}", entered.Emote));
                        Emote = entered.Emote;
                        EmoteUntil = world.Time + AiCatalog.EmoteSeconds(entered.Emote);
                    }
                    // "none" takes the look off, the same as the server. Any other name stays until another state changes it.
                    if (entered.Effect.Length > 0)
                        VisualEffect = entered.Effect.Equals("none", StringComparison.OrdinalIgnoreCase) ? "" : entered.Effect;
                    else if (entered.ClearEffect) VisualEffect = "";
                    if (entered.Effect2.Length > 0) VisualEffect2 = entered.Effect2;
                    else if (entered.ClearEffect) VisualEffect2 = "";
                    if (entered.Warning.Length > 0) Log(Msg.F("warning: {0}", entered.Warning));
                    if (entered.Trail.Length > 0) Log(Msg.F("engine trail: {0}", entered.Trail));
                    if (entered.Homing.HasValue) Homing = entered.Homing.Value;
                    if (entered.DespawnSummons)
                    {
                        int gone = world.DespawnSummons(this, entered);
                        if (gone > 0) Log(Msg.F("{0} summon(s) vanish", gone));
                    }
                    if (entered.Heal > 0f)
                    {
                        lastHealedAt = world.Time;
                        Damage(-entered.Heal);
                        Log(Msg.F("heals {0}% of its health", (entered.Heal * 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
                    }
                    ApplyCombatEntry(entered, o);
                }
                if (o.ReloadGuns)
                {
                    ReloadGuns(o, world.Time);
                    Log(Msg.T("guns reloaded"));
                }
            }
            // A state with "despawn": the unit leaves. It comes back like a dead one when the simulator brings units back.
            if (o.Despawn)
            {
                Log(Msg.T("leaves"));
                Vanish();
                respawnAt = world.Time + 1.5;
                return;
            }
            // A state that turns the unit into another unit: the new body and AI start next tick.
            if (o.BecomeState != null && ApplyBecome(o.BecomeState, false)) return;
            foreach (AiSummonOrder order in o.Summons)
            {
                Log(Msg.F("summons {0} x {1}", order.Count, order.Type));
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
            // The AI's durationSeconds, counted from the moment the unit wakes (AiBirth, as on the server).
            if (Brain != null && Brain.DurationSeconds > 0f && !Downed && world.Time >= activeAt + Brain.DurationSeconds)
            {
                Log(Msg.F("lived its {0} s", Brain.DurationSeconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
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
            // A state's own minimum speed and turn rate replace the unit's (AiMove.MinSpeed, TurnRate).
            if (o.MinSpeed > 0f) velMin = Math.Min(o.MinSpeed, velMax);
            if (o.TurnRate > 0f) maxTurn = o.TurnRate;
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
}
