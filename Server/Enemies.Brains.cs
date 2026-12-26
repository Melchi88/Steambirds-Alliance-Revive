using Lidgren.Network;
using SteambirdsAi;

// Enemy AI files: the folder ai\ (behaviors\*.json and brains\*.json), made in the launcher's "Enemy AI" tab.
// A unit type (enemies.json or the "types" of a map) picks one with "ai": "<brain id>". Without it, the built-in
// "behavior" of the type applies. The files are read again by themselves when they change (new enemies use the new
// version; the ones already flying keep the one they were born with).
// Format and logic: Shared\EnemyAi (compiled into the launcher too, so the simulator runs the same code).
public static partial class Enemies
{
    private static AiLibrary aiLibrary = new AiLibrary();
    private static string aiSignature = "";
    private static bool aiLoaded;
    private static readonly HashSet<string> reportedBrainFailures = new HashSet<string>();

    private static string AiFolder()
    {
        return Path.Combine(Directory.GetCurrentDirectory(), "ai");
    }

    // Reads (or rereads, if a file changed) the ai folder. A file with an error is skipped and reported; the others still work.
    private static void LoadAi(Action<string, string> log)
    {
        try
        {
            string folder = AiFolder();
            string signature = AiLibrary.Signature(folder);
            if (aiLoaded && signature == aiSignature) return;
            aiSignature = signature;
            aiLoaded = true;

            AiLibrary fresh = AiLibrary.Load(folder);
            aiLibrary = fresh;
            Formations.Reload(folder, fresh);
            reportedBrainFailures.Clear();
            log("ENEMY", folder + ": " + fresh.Brains.Count + " AI(s), " + fresh.Behaviors.Count + " behavior(s)");
            foreach (AiProblem problem in fresh.Problems) log("ENEMY", "ai: " + problem);
            foreach (string problem in Formations.Library.Problems) log("ENEMY", "formation: " + problem);
            ValidateAiReferences(log);
        }
        catch (Exception e)
        {
            log("ENEMY", "could not read the ai folder: " + e.GetType().Name + ": " + e.Message);
        }
    }

    // The AI of a new unit, or null when the type does not use one (or the file does not exist: the built-in behavior runs).
    private static AiRuntime? AttachBrain(string typeKey, string? aiId, Action<string, string> log, string startState = "")
    {
        if (string.IsNullOrWhiteSpace(aiId)) return null;
        AiBrain? brain = aiLibrary.Get(aiId);
        if (brain == null)
        {
            if (reportedBrainFailures.Add(AiCatalog.IdOfReference(aiId)))
                log("ENEMY", "type '" + typeKey + "' (and every type that names it) uses the AI '" + aiId + "', which does not exist in the ai folder (see /brains): the built-in behavior is used");
            return null;
        }
        return new AiRuntime(brain, rng, startState);
    }

    // A formation named on the type overrides an AI picked here or anywhere else: the leader runs the AI saved on
    // that formation. Otherwise the one the type names ("ai"). A type with no AI and a behavior other than chase
    // gets generic_<behavior>. Chase, or no AI at all, gets the default AI of Settings > Units. null only when
    // that file is missing (then the built-in flight runs).
    private static string? EffectiveAi(EnemyType type)
    {
        string formationId = (type.Formation ?? "").Trim();
        if (formationId.Length > 0)
        {
            string leaderAi = (Formations.Library.Get(formationId)?.LeaderAi ?? "").Trim();
            if (leaderAi.Length > 0) return leaderAi;
        }
        if (!string.IsNullOrWhiteSpace(type.Ai)) return type.Ai;
        // An old or community type with no AI keeps the generic AI of a behavior other than chase (idle walls, fixed turrets).
        // Chase, or no behavior at all, is the default AI of Settings > Units (generic_chase until the host picks another).
        string behavior = (type.Behavior ?? "").Trim();
        if (behavior.Length > 0 && !behavior.Equals("chase", StringComparison.OrdinalIgnoreCase))
        {
            string generic = "generic_" + NormalizeBehavior(behavior);
            if (aiLibrary.Brains.ContainsKey(generic)) return generic;
        }
        string chosen = SteambirdsShared.DefaultUnitAi.For(FirstTemplate(type.Template));
        if (aiLibrary.Brains.ContainsKey(chosen)) return chosen;
        string fallback = "generic_" + NormalizeBehavior(type.Behavior);
        return aiLibrary.Brains.ContainsKey(fallback) ? fallback : null;
    }

    // The first real game unit of a template ("a|auto:weak|b" is a).
    private static string FirstTemplate(string? template)
    {
        foreach (string raw in (template ?? "").Split('|'))
        {
            string option = raw.Trim();
            if (option.Length > 0 && !option.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) return option;
        }
        return (template ?? "").Trim();
    }

    // The flight a unit type starts with: the built-in flight named by the first state of its AI (the generic_* AIs, which
    // replace the plain "behavior" field), otherwise its "behavior". Decides idle (walls, crates) and fixed (cannons) units.
    public static string TypeFlight(EnemyType type)
    {
        string? aiId = EffectiveAi(type);
        if (!string.IsNullOrWhiteSpace(aiId))
        {
            AiBrain? brain = aiLibrary.Get(aiId);
            if (brain != null && brain.Initial >= 0 && brain.Initial < brain.States.Length)
            {
                AiMove move = brain.States[brain.Initial].Move;
                if (string.Equals(move.Mode, "builtin", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(move.Builtin))
                    return NormalizeBehavior(move.Builtin);
            }
        }
        return NormalizeBehavior(type.Behavior);
    }

    // A fixed cannon fires straight out of its gun mouth and never turns, with or without an AI that flies it with the
    // built-in flight (the generic_fixed AI).
    private static bool IsFixedGun(Enemy enemy)
    {
        return enemy.Behavior == "fixed" && (enemy.Ai == null || enemy.Ai.Out.UseBuiltin);
    }

    // A state with fire.reload just started: the guns it fires start over, as when the unit wakes (TickMounts): empty, and ready after
    // the syncOffset of a mount that follows another (0 for the others). The launcher's simulator does the same (AiSimUnit.ReloadGuns).
    private static void ReloadStateGuns(Enemy enemy, AiOutput o, double now)
    {
        SteambirdsAi.MountSyncPlan? plan = SyncPlanOf(enemy);
        for (int i = 0; i < enemy.Guns.Count; i++)
        {
            GunState gun = enemy.Guns[i];
            int index = gun.Model.Index;
            bool fires = o.Guns.Length > 0 ? Array.IndexOf(o.Guns, index) >= 0 : enemy.ActiveGuns.Count == 0 || enemy.ActiveGuns.Contains(index);
            if (!fires) continue;
            gun.Ammo = 0;
            gun.NextShot = now;
            gun.ReloadUntil = now + (plan != null && i < plan.Offset.Length ? plan.Offset[i] : 0f);
        }
    }

    // A gun mount may shoot now: the active AI state decides; without one, the guns of the type.
    private static bool GunAllowed(Enemy enemy, int index)
    {
        int[]? fromBrain = enemy.Ai?.Out.Guns;
        if (fromBrain != null && fromBrain.Length > 0) return Array.IndexOf(fromBrain, index) >= 0;
        return enemy.ActiveGuns.Count == 0 || enemy.ActiveGuns.Contains(index);
    }

    // A repair drone's shot: the AI named this mount, and the dungeon is paying health for the shots. The mount itself
    // deals no damage (the heal is the shot). A mount the state did not name stays quiet, including one parked off the map.
    private static bool ListedHealGun(Enemy enemy, int index) =>
        enemy.ShotHealPerSecond > 0f && enemy.Ai?.Out.Guns is { Length: > 0 } guns && Array.IndexOf(guns, index) >= 0;

    // One tick of the AI of a unit that has a brain: runs the state machine and does what the states ask on the way (message,
    // speech, look, homing bullets, shield, summons). The caller turns the output into flight (Think).
    private static AiOutput BrainStep(Instance inst, Enemy enemy, double now, float dt, float velMin, float velMax, bool validTarget,
        Action<string, string>? log)
    {
        AiRuntime ai = enemy.Ai!;
        // The room, for the outsideRoom condition and the "out" turn of a course move; the drill, for a move that keeps pace with it.
        float roomX = 0f, roomY = 0f, roomOutside = 0f;
        if (enemy.Area is Ground.Rect room)
        {
            Ground.ToWorld(room.CenterA, room.CenterB, out roomX, out roomY);
            Ground.ToGrid(enemy.X, enemy.Y, out float a, out float b);
            float da = Math.Max(0f, Math.Max(room.MinA - a, a - room.MaxA));
            float db = Math.Max(0f, Math.Max(room.MinB - b, b - room.MaxB));
            roomOutside = MathF.Sqrt(da * da + db * db) * Ground.CellSize;
        }
        // outsideArena: the room's edge with a room, else the arena square (the same limit Think holds other units in).
        float arenaLimit = Math.Max(5f, config.Arena.Limit);
        float arenaOutside = enemy.Area.HasValue ? roomOutside
            : Math.Max(Math.Abs(enemy.X - config.Arena.CenterX), Math.Abs(enemy.Y - config.Arena.CenterY)) - arenaLimit;
        Enemy? drill = ai.Brain.NeedsPace ? DrillOf(inst) : null;
        if (enemy.SiblingCounter == null) MakeSenseQuestions(inst, enemy);
        var sense = new AiSense
        {
            HasRoom = enemy.Area.HasValue, RoomX = roomX, RoomY = roomY, RoomOutside = roomOutside, ArenaOutside = arenaOutside,
            HasPace = drill != null, PaceSpeed = drill?.Vel ?? 0f,
            RouteDone = enemy.RouteDone,
            X = enemy.X, Y = enemy.Y, Rot = enemy.Rot, Vel = enemy.Vel,
            VelMin = velMin, VelMax = velMax,
            HomeX = enemy.HomeX, HomeY = enemy.HomeY,
            HealthFraction = enemy.MaxHp > 0f ? enemy.Health / enemy.MaxHp : 1f,
            HasTarget = validTarget,
            TargetX = inst.PlayerX, TargetY = inst.PlayerY, TargetVX = inst.PlayerVX, TargetVY = inst.PlayerVY,
            TargetKey = inst.FocusPeer, Players = ai.Brain.LocksTarget || ai.Brain.NeedsPlayers ? PlayersInSight(inst) : null,
            HasLeader = enemy.Leader != null && inst.Enemies.ContainsKey(enemy.Leader.ShortId),
            LeaderX = enemy.Leader?.X ?? 0f, LeaderY = enemy.Leader?.Y ?? 0f,
            Now = now, Dt = dt, LastHitAt = enemy.LastDamagedAt, LastHealedAt = enemy.LastHealedAt,
            SummonsAlive = ai.Brain.NeedsSummonCount ? CountSummons(inst, enemy, "", "") : 0,
            CountMatching = ai.Brain.NeedsSummonCount ? enemy.SummonCounter : null,
            SummonInState = enemy.SummonStateCheck,
            HasSummoner = enemy.Summoner != null && inst.Enemies.ContainsKey(enemy.Summoner.ShortId),
            SummonerX = enemy.Summoner?.X ?? 0f, SummonerY = enemy.Summoner?.Y ?? 0f, SummonerRot = enemy.Summoner?.Rot ?? 0f,
            HasSummonerSummoner = enemy.Summoner?.Summoner != null && inst.Enemies.ContainsKey(enemy.Summoner.ShortId) &&
                inst.Enemies.ContainsKey(enemy.Summoner.Summoner.ShortId),
            SummonerSummonerX = enemy.Summoner?.Summoner?.X ?? 0f, SummonerSummonerY = enemy.Summoner?.Summoner?.Y ?? 0f,
            CountSiblings = enemy.SiblingCounter,
            SiblingDistance = enemy.SiblingGap,
            SiblingPlaces = enemy.SiblingSpots,
            SummonerState = enemy.Summoner != null && inst.Enemies.ContainsKey(enemy.Summoner.ShortId) ? enemy.Summoner.Ai?.State.Id ?? "" : "",
            SummonerDied = SummonerIsGone(inst, enemy),
            HasSpot = enemy.HasSpot, SpotX = enemy.SpotX, SpotY = enemy.SpotY,
            Signals = enemy.Signals,
            World = ai.Brain.NeedsWorld ? ViewOf(inst, enemy, now) : null,
            LeashRange = LeashRangeOf(inst, enemy)
        };
        AiOutput o = ai.Step(sense);
        ApplyWorldOutput(inst, enemy, o, now);
        // A state that just locked on a player: the rest of this tick (its guns) looks at that one.
        if (inst.Members.Count >= 2) FocusLocked(inst, enemy);

        if (o.Entered)
        {
            if (log != null)
                log("ENEMY", inst.Role + " " + Describe(enemy) + " AI " + ai.Brain.Id + ": " +
                    (o.PreviousState == null ? "" : o.PreviousState.Id + " -> ") + o.State.Id);
            foreach (AiCompiledState entered in o.EnteredStates)
            {
                if (entered.Message.Length > 0) Warn(inst, entered.Message);
                if (entered.Bark.Length > 0)
                {
                    Enemy? speaker = entered.BarkBy.Length == 0 ? enemy : SiblingOfType(inst, enemy, entered.BarkBy);
                    if (speaker != null) Speak(inst, speaker, entered.Bark);
                }
                if (entered.Emote.Length > 0) ShowEmote(inst, enemy, entered.Emote);
                if (entered.Homing.HasValue) enemy.Homing = entered.Homing.Value;
                // Before the summons of this tick are made (below), so a state can send its old escort away and call a new one.
                if (entered.DespawnSummons) DoomSummons(inst, enemy, entered);
                if (entered.Heal > 0f && enemy.MaxHp > 0f)
                {
                    enemy.LastHealedAt = now;
                    enemy.Health = Math.Min(enemy.MaxHp, enemy.Health + enemy.MaxHp * entered.Heal);
                    enemy.HealthChanged = true;
                }
                ApplyCombatEntry(inst, enemy, entered, o, now, log);
                if (entered.Effect2.Length > 0 || entered.ClearEffect)
                {
                    short second = entered.Effect2.Length > 0 ? MonoHash.StatefulEffectId(entered.Effect2) : (short)0;
                    if (second != enemy.EffectId2)
                    {
                        enemy.EffectId2 = second;
                        enemy.Effect2Changed = true;
                    }
                }
                if (entered.Effect.Length > 0 || entered.ClearEffect)
                {
                    // A new look from this state on (it stays until another state changes it; a shield shows its own meanwhile, when it has one).
                    // "none" (or clearEffect) takes the look away.
                    enemy.BaseEffect = entered.Effect.Length == 0 || entered.Effect.Equals("none", StringComparison.OrdinalIgnoreCase)
                        ? (short)0 : MonoHash.StatefulEffectId(entered.Effect);
                    bool bareShield = o.ShieldOn && o.ShieldEffect.Length == 0;
                    if ((now >= enemy.ShieldUntil || bareShield) && enemy.EffectId != enemy.BaseEffect)
                    {
                        enemy.EffectId = enemy.BaseEffect;
                        enemy.EffectChanged = true;
                    }
                }
            }
            if (o.ReloadGuns) ReloadStateGuns(enemy, o, now);
        }

        // Shield: renewed every tick while the state asks for it; UpdateInstance puts the normal look back when it stops.
        if (o.ShieldOn && !enemy.ShieldSuppressed)
        {
            enemy.ShieldUntil = now + 0.35;
            // Empty look: no extra bubble. The shield paint (flag shielded) is sent while ShieldUntil is in the future.
            // tankShield is the player tank's bubble.
            if (o.ShieldEffect.Length > 0)
            {
                short effect = MonoHash.StatefulEffectId(o.ShieldEffect);
                if (effect != enemy.EffectId)
                {
                    enemy.EffectId = effect;
                    enemy.EffectChanged = true;
                }
            }
        }

        // A state that turns the unit into another unit: the body, the look and the AI change (Enemies.Become.cs). The old AI's
        // output is what is left of this tick, so it is made harmless: the unit stands still and does nothing until it is back.
        if (o.BecomeState != null && BecomeUnit(inst, enemy, o.BecomeState, now, log))
        {
            o.Hold = true;
            o.TargetX = enemy.X;
            o.TargetY = enemy.Y;
            o.TargetVel = 0f;
            o.FireEnabled = false;
            o.AlwaysFire = false;
            o.Explode = false;
            o.UseBuiltin = false;
            o.Summons.Clear();
            return o;
        }

        if (o.Warning.Length > 0) SendInstantEffect(inst, enemy, o.Warning);
        if (o.LoopEffect.Length > 0) SendInstantEffect(inst, enemy, o.LoopEffect, ai.Brain.LoopEffectX, ai.Brain.LoopEffectY);
        foreach (AiSummonOrder order in o.Summons) SummonUnits(inst, enemy, order, now, log);
        return o;
    }

    // A unit whose first AI state is shielded is protected from the moment it exists. Its AI only starts when the spawn delay
    // ends (Think returns before), and the state's own shield is renewed from the first AI tick on: without this, a strong
    // weapon could hurt the unit in that gap, before its shield went up.
    private static void HoldSpawnShield(Enemy enemy, double now)
    {
        AiRuntime? ai = enemy.Ai;
        if (ai == null || enemy.ShieldSuppressed) return;
        if (ai.Brain.Initial < 0 || ai.Brain.Initial >= ai.Brain.States.Length) return; // an AI with no states
        // The state the AI starts in: the first one, or the one a unit that became another unit was told to start in.
        AiCompiledState first = ai.State;
        if (!first.Shield) return;
        enemy.ShieldUntil = now + 0.35;
        if (first.ShieldEffect.Length == 0) return;
        short effect = MonoHash.StatefulEffectId(first.ShieldEffect);
        if (effect == enemy.EffectId) return;
        enemy.EffectId = effect;
        enemy.EffectChanged = true;
    }

    private sealed partial class Enemy
    {
        // The questions an AI asks about the family around it (AiSense.CountSiblings, SiblingDistance, CountMatching): one delegate each per
        // unit, made the first time it asks, instead of three new objects on every tick of every unit with an AI.
        public Func<string, int>? SiblingCounter;
        public Func<string, float>? SiblingGap;
        public Func<string, string, int>? SummonCounter;
        public Func<string, string, bool>? SummonStateCheck;
        public Func<IReadOnlyList<(float X, float Y, int Order)>>? SiblingSpots;
        // The units alive in the instance that this one summoned or brought into its formation (their Summoner is this unit). SetSummoner
        // puts a unit here and Remove takes it out, so counting a summoner's units reads this set and not every unit of the instance.
        public HashSet<Enemy>? Summoned;
    }

    private static readonly HashSet<Enemy> NoUnits = new HashSet<Enemy>();

    // The three questions the AI asks about the family around it, made once per unit (a lambda inside BrainStep would make the compiler
    // allocate its closure on every call, one per unit per tick).
    private static void MakeSenseQuestions(Instance inst, Enemy enemy)
    {
        enemy.SiblingCounter = name => CountSiblings(inst, enemy, name);
        enemy.SiblingGap = name => SiblingDistance(inst, enemy, name);
        enemy.SummonCounter = (unit, role) => CountSummons(inst, enemy, unit, role);
        enemy.SummonStateCheck = (unit, state) => SummonInState(inst, enemy, unit, state);
        enemy.SiblingSpots = () => SiblingPlaces(inst, enemy);
    }

    // A unit made by another one (a summon, a piece of its formation): its summoner knows it from now on, until it leaves the instance.
    private static void SetSummoner(Enemy child, Enemy summoner)
    {
        child.Summoner = summoner;
        (summoner.Summoned ??= new HashSet<Enemy>(ReferenceEqualityComparer.Instance)).Add(child);
    }

    private static int CountSummons(Instance inst, Enemy enemy, string unit, string role)
    {
        if (enemy.Summoned == null) return 0;
        int alive = 0;
        foreach (Enemy other in enemy.Summoned)
        {
            if (unit.Length > 0 && !other.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            if (role.Length > 0 && !other.SummonRole.Equals(role, StringComparison.OrdinalIgnoreCase)) continue;
            alive++;
        }
        return alive;
    }

    // A live summon of this unit (of that unit name; "" = any) has its AI in that state (the summonInState condition).
    private static bool SummonInState(Instance inst, Enemy enemy, string unit, string state)
    {
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (!ReferenceEquals(other.Summoner, enemy) || other.Wreck) continue;
            if (unit.Length > 0 && !other.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(other.Ai?.State.Id ?? "", state, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    // The unit was summoned and its summoner is no longer in the room, or is only a wreck playing its death (the summonerDead condition).
    // A unit nobody summoned never has a summoner to lose.
    private static bool SummonerIsGone(Instance inst, Enemy enemy)
    {
        Enemy? summoner = enemy.Summoner;
        if (summoner == null) return false;
        bool alive = inst.Enemies.TryGetValue(summoner.ShortId, out Enemy? found) && ReferenceEquals(found, summoner) && !summoner.Wreck;
        return !alive;
    }

    private static int CountSiblings(Instance inst, Enemy enemy, string unit)
    {
        if (enemy.Summoner?.Summoned == null) return 0;
        int alive = 0;
        foreach (Enemy other in enemy.Summoner.Summoned)
        {
            if (ReferenceEquals(other, enemy)) continue;
            if (unit.Length > 0 && !other.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            alive++;
        }
        return alive;
    }

    // "barkBy": a live summon of the same summoner, of that type.
    private static Enemy? SiblingOfType(Instance inst, Enemy enemy, string unit) => enemy.Summoner == null ? null :
        inst.Enemies.Values.FirstOrDefault(other => !ReferenceEquals(other, enemy) && ReferenceEquals(other.Summoner, enemy.Summoner) &&
            other.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase));

    // siblingWithin: the nearest other live summon of the same summoner (of that type), not one gone down. float.MaxValue: none.
    private static float SiblingDistance(Instance inst, Enemy enemy, string unit)
    {
        if (enemy.Summoner?.Summoned == null) return float.MaxValue;
        float best = float.MaxValue;
        foreach (Enemy other in enemy.Summoner.Summoned)
        {
            if (ReferenceEquals(other, enemy) || other.Downed || other.DiesAt >= 0) continue;
            if (unit.Length > 0 && !other.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            best = Math.Min(best, Distance(enemy.X, enemy.Y, other.X, other.Y));
        }
        return best;
    }

    // Seconds between waking up and the first shot: the AI's firstShotDelay when it sets one, else the unit type's.
    private static float FirstShotDelay(Enemy enemy)
    {
        float? fromAi = enemy.Ai?.Brain.FirstShotDelay;
        return Math.Max(0f, fromAi ?? enemy.Type.FirstShotDelay);
    }

    // /brains: the AIs of the folder and the state of the ones flying now.
    private static void ReplyBrains(Instance inst)
    {
        if (aiLibrary.Brains.Count == 0)
        {
            Reply(inst, "No AI in " + AiFolder() + " (make one in the launcher's Enemy AI tab).");
            return;
        }
        Reply(inst, aiLibrary.Brains.Count + " AI(s), " + aiLibrary.Behaviors.Count + " behavior(s), " +
            aiLibrary.Problems.Count(p => p.Error) + " error(s): " + string.Join(", ", aiLibrary.Brains.Keys.Take(12)));
        foreach (Enemy enemy in inst.Enemies.Values.Where(e => e.Ai != null).Take(8))
            Reply(inst, Describe(enemy) + ": AI " + enemy.Ai!.Brain.Id + ", state " + enemy.Ai.State.Id + " (" +
                Num((float)enemy.Ai.StateTime(NowFor(inst))) + "s)");
    }

    private static double NowFor(Instance inst)
    {
        return inst.LastTick;
    }

    // Types of enemies.json that name an AI that is not in the folder (reported when the files are read).
    private static void ValidateAiReferences(Action<string, string> log)
    {
        foreach (KeyValuePair<string, EnemyType> pair in config.Types)
        {
            string id = pair.Value.Ai;
            if (id.Length > 0 && aiLibrary.Get(id) == null)
                log("ENEMY", "enemies.json: the type '" + pair.Key + "' uses the AI '" + id + "', which does not exist");
        }
    }
}
