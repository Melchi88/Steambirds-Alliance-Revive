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
            TargetKey = inst.FocusPeer, Players = ai.Brain.LocksTarget ? PlayersInSight(inst) : null,
            HasLeader = enemy.Leader != null && inst.Enemies.ContainsKey(enemy.Leader.ShortId),
            LeaderX = enemy.Leader?.X ?? 0f, LeaderY = enemy.Leader?.Y ?? 0f,
            Now = now, Dt = dt, LastHitAt = enemy.LastDamagedAt, LastHealedAt = enemy.LastHealedAt,
            SummonsAlive = ai.Brain.NeedsSummonCount ? CountSummons(inst, enemy, "", "") : 0,
            CountMatching = ai.Brain.NeedsSummonCount ? (unit, role) => CountSummons(inst, enemy, unit, role) : null,
            SummonInState = (unit, state) => SummonInState(inst, enemy, unit, state),
            HasSummoner = enemy.Summoner != null && inst.Enemies.ContainsKey(enemy.Summoner.ShortId),
            SummonerX = enemy.Summoner?.X ?? 0f, SummonerY = enemy.Summoner?.Y ?? 0f, SummonerRot = enemy.Summoner?.Rot ?? 0f,
            HasSummonerSummoner = enemy.Summoner?.Summoner != null && inst.Enemies.ContainsKey(enemy.Summoner.ShortId) &&
                inst.Enemies.ContainsKey(enemy.Summoner.Summoner.ShortId),
            SummonerSummonerX = enemy.Summoner?.Summoner?.X ?? 0f, SummonerSummonerY = enemy.Summoner?.Summoner?.Y ?? 0f,
            CountSiblings = name => CountSiblings(inst, enemy, name),
            SiblingDistance = name => SiblingDistance(inst, enemy, name),
            SiblingPlaces = () => SiblingPlaces(inst, enemy),
            SummonerState = enemy.Summoner != null && inst.Enemies.ContainsKey(enemy.Summoner.ShortId) ? enemy.Summoner.Ai?.State.Id ?? "" : "",
            SummonerDied = SummonerIsGone(inst, enemy),
            HasSpot = enemy.HasSpot, SpotX = enemy.SpotX, SpotY = enemy.SpotY,
            Signals = enemy.Signals
        };
        AiOutput o = ai.Step(sense);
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

    private static int CountSummons(Instance inst, Enemy enemy, string unit, string role)
    {
        int alive = 0;
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (!ReferenceEquals(other.Summoner, enemy)) continue;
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
        if (enemy.Summoner == null) return 0;
        int alive = 0;
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (ReferenceEquals(other, enemy) || !ReferenceEquals(other.Summoner, enemy.Summoner)) continue;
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
        if (enemy.Summoner == null) return float.MaxValue;
        float best = float.MaxValue;
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (ReferenceEquals(other, enemy) || !ReferenceEquals(other.Summoner, enemy.Summoner) || other.Downed || other.DiesAt >= 0) continue;
            if (unit.Length > 0 && !other.SummonUnit.Equals(unit, StringComparison.OrdinalIgnoreCase)) continue;
            best = Math.Min(best, Distance(enemy.X, enemy.Y, other.X, other.Y));
        }
        return best;
    }

    // orbit arc: where the other live units of the same summon unit as this one, made by its summoner, are (not the ones gone down).
    private static List<(float X, float Y, int Order)> SiblingPlaces(Instance inst, Enemy enemy)
    {
        var places = new List<(float X, float Y, int Order)>();
        if (enemy.Summoner == null) return places;
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (ReferenceEquals(other, enemy) || !ReferenceEquals(other.Summoner, enemy.Summoner) || other.Downed || other.DiesAt >= 0) continue;
            if (!other.SummonUnit.Equals(enemy.SummonUnit, StringComparison.OrdinalIgnoreCase)) continue;
            places.Add((other.X, other.Y, other.ShortId - enemy.ShortId));
        }
        return places;
    }

    // The one AI in ai\brains\world whose units list names this template (the Ambassador for ufo, the Inquisitor for
    // highmountainhunter). Null when none do, or when more than one does: the host picks among those in the launcher.
    // finishedOnly: AIs that are not finished are passed over (world.json enemies.readyOnly).
    public static string? WorldAiMadeFor(string template, bool finishedOnly = false) => aiLibrary.WorldAiMadeFor(template, finishedOnly);

    // Whether a unit that runs this AI and is born with one of these formations counts as finished.
    public static bool IsFinishedUnit(string? aiId, IEnumerable<FormationFile> formations) => aiLibrary.IsFinishedUnit(aiId, formations);

    // The AI summons its own escorts, so the open world places the unit without the rest of its group ("comesAlone").
    public static bool AiComesAlone(string? aiId) => aiLibrary.Get(aiId)?.ComesAlone ?? false;

    // Game units an AI summons by itself. A boss that runs this AI does not also spawn those as parts.
    public static HashSet<string> TemplatesSummonedBy(string? aiId)
    {
        var templates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AiBrain? brain = aiLibrary.Get(aiId);
        if (brain == null) return templates;
        foreach (AiCompiledState state in brain.States)
        {
            foreach (AiSummonEntry line in state.Summons)
            {
                if (line.Unit.Length == 0) continue;
                EnemyType? type = GetEnemyType(line.Unit);
                string name = type != null && !string.IsNullOrWhiteSpace(type.Template) ? type.Template.Trim() : line.Unit;
                if (name.Length > 0) templates.Add(name);
            }
        }
        return templates;
    }

    // The type a summon names. A dungeon map keeps its types under "<map>/<name>": the summoner's own map is tried first.
    private static EnemyType? FindSummonType(Enemy enemy, string name, out string key) => FindSummonType(enemy.TypeKey, name, out key);

    // ownerKey: the type key of the unit that names the other one (a summon, or a unit that becomes another unit).
    private static EnemyType? FindSummonType(string ownerKey, string name, out string key)
    {
        int slash = ownerKey.LastIndexOf('/');
        if (slash >= 0)
        {
            key = ownerKey.Substring(0, slash + 1) + name;
            EnemyType? local = GetEnemyType(key);
            if (local != null) return local;
        }
        key = name;
        EnemyType? named = GetEnemyType(name);
        if (named != null) return named;
        EnemyType? fromAi = TypeFromAi(name, out key);
        if (fromAi != null) return fromAi;
        UnitSummary? plain = FindUnit(name);
        if (plain == null || plain.Wall || plain.Player)
        {
            key = name;
            return null;
        }
        key = "summon/" + plain.Name;
        if (GetEnemyType(key) == null)
        {
            RegisterDefaultType(key, new EnemyType
            {
                Name = plain.Name,
                Template = plain.Name,
                Ai = SteambirdsShared.DefaultUnitAi.For(plain.Name),
                FreeRoam = true
            });
        }
        return GetEnemyType(key);
    }

    // /enemy and a summon can name an AI file instead of a type in enemies.json. The unit is the first one in that
    // AI's "units" list (so ambassador_cat_outer must list ufosaucermini first). "ai_inquisitor" also finds
    // inquisitor_chase. The type is remembered for the rest of the run; a type of the same key in enemies.json still wins.
    internal static EnemyType? TypeFromAi(string reference, out string key)
    {
        key = "";
        AiBrain? brain = BrainForCommand(reference);
        if (brain == null || !aiLibrary.BrainFiles.TryGetValue(brain.Id, out AiBrainFile? file)) return null;
        string template = file.Units?.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))?.Trim() ?? "";
        if (template.Length == 0) return null;
        UnitSummary? unit = FindUnit(template);
        var type = new EnemyType
        {
            // The name of an AI is its file name (its id).
            Name = brain.Id,
            Template = template,
            Ai = brain.Id,
            Boss = unit?.Boss ?? false,
            DeathUnit = FindUnit(template + "DEATH") != null ? template + "DEATH" : ""
        };
        key = brain.Id;
        RegisterDefaultType(key, type);
        if (!key.StartsWith("ai_", StringComparison.OrdinalIgnoreCase)) RegisterDefaultType("ai_" + key, type);
        return type;
    }

    // /enemy can also name a game unit (clockboss): it runs the AI made for it, chosen as in the open world (the leader AI
    // of the formation bound to the unit, else the one AI in brains\world that lists it), else the default AI of Settings > Units.
    // Null when the unit is not in the catalog. When the unit is that AI's first unit, the type is the AI's own (same as /enemy <ai id>).
    internal static EnemyType? TypeFromUnit(string unitName, out string key)
    {
        key = "";
        UnitSummary? unit = FindUnit(unitName.Trim());
        if (unit == null || unit.Wall || unit.Player) return null;
        string? aiId = Formations.DefaultAi(unit.Name) ?? WorldAiMadeFor(unit.Name);
        if (string.IsNullOrWhiteSpace(aiId) || !aiLibrary.BrainFiles.ContainsKey(aiId))
            aiId = SteambirdsShared.DefaultUnitAi.For(unit.Name);
        if (!aiLibrary.BrainFiles.TryGetValue(aiId, out AiBrainFile? file)) return null;
        string first = file.Units?.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))?.Trim() ?? "";
        if (first.Equals(unit.Name, StringComparison.OrdinalIgnoreCase)) return TypeFromAi(aiId, out key);

        key = "unit:" + unit.Name;
        EnemyType? known = GetEnemyType(key);
        if (known != null) return known;
        RegisterDefaultType(key, new EnemyType
        {
            Name = unit.Name,
            Template = unit.Name,
            Ai = aiId,
            Boss = unit.Boss,
            DeathUnit = FindUnit(unit.Name + "DEATH") != null ? unit.Name + "DEATH" : ""
        });
        return GetEnemyType(key);
    }

    private static AiBrain? BrainForCommand(string reference)
    {
        string id = AiCatalog.IdOfReference(reference);
        if (id.Length == 0) return null;
        if (aiLibrary.Brains.TryGetValue(id, out AiBrain? exact)) return exact;
        string stem = id.StartsWith("ai_", StringComparison.OrdinalIgnoreCase) ? id.Substring(3) : id;
        if (stem.Length > 0 && !stem.Equals(id, StringComparison.OrdinalIgnoreCase) &&
            aiLibrary.Brains.TryGetValue(stem, out AiBrain? stripped)) return stripped;
        AiBrain? prefixed = null;
        foreach (KeyValuePair<string, AiBrain> pair in aiLibrary.Brains)
        {
            if (!pair.Key.Equals(stem, StringComparison.OrdinalIgnoreCase) &&
                !pair.Key.StartsWith(stem + "_", StringComparison.OrdinalIgnoreCase)) continue;
            if (prefixed != null) return null;
            prefixed = pair.Value;
        }
        return prefixed;
    }

    // Seconds between waking up and the first shot: the AI's firstShotDelay when it sets one, else the unit type's.
    private static float FirstShotDelay(Enemy enemy)
    {
        float? fromAi = enemy.Ai?.Brain.FirstShotDelay;
        return Math.Max(0f, fromAi ?? enemy.Type.FirstShotDelay);
    }

    // The AI's durationSeconds is over. The clock starts the first tick the unit is awake and active, so a unit that waits asleep in
    // a room for the players does not run out before they arrive.
    private static bool LifetimeOver(Enemy enemy, double now)
    {
        float life = enemy.Ai?.Brain.DurationSeconds ?? 0f;
        if (life <= 0f || enemy.Downed || (enemy.Asleep && !enemy.Resting) || enemy.Wreck || now < enemy.ActiveAt) return false;
        if (enemy.LifeStartedAt < 0) enemy.LifeStartedAt = now;
        return now >= enemy.LifeStartedAt + life;
    }

    // The units that died since the last tick leave what their AI names in "deathSummons", where they died. These units have no
    // summoner: the dead unit's own summons conditions and killSummonsOnDeath never count them.
    private static void SummonOnDeath(Instance inst, double now, Action<string, string> log)
    {
        if (inst.DeathSummonsDue.Count == 0) return;
        List<Enemy> dead = inst.DeathSummonsDue.ToList();
        inst.DeathSummonsDue.Clear();
        foreach (Enemy enemy in dead)
        {
            AiRuntime? ai = enemy.Ai;
            if (ai == null) continue;
            foreach (AiSummonEntry line in ai.Brain.DeathSummons)
                SummonUnits(inst, enemy, AiSummonOrder.From(line), now, log, fromDeath: true);
        }
    }

    // Creates "count" units behind the summoner (they stay in its group and room, so a script counts them together).
    // fromDeath: the summoner has just died (deathSummons): the units are left on its spot with no summoner and no leader.
    private static void SummonUnits(Instance inst, Enemy enemy, AiSummonOrder order, double now, Action<string, string>? log,
        bool fromDeath = false)
    {
        if (order.Count <= 0) return;
        // "member:<id>": the units take a place of the leader's formation (FormationMember.Summoned) instead of the ones around the summoner.
        if ((order.Place ?? "").StartsWith("member:", StringComparison.OrdinalIgnoreCase))
        {
            SummonIntoFormation(inst, enemy, order, now, log);
            return;
        }
        string typeName = order.Type;
        EnemyType? type = FindSummonType(enemy, typeName, out string key);
        if (type == null)
        {
            if (log != null && reportedBrainFailures.Add("summon|" + enemy.TypeKey + "|" + typeName))
                log("ENEMY", "the AI of '" + enemy.TypeKey + "' summons the type '" + typeName + "', which does not exist");
            return;
        }
        if (order.Ai.Length > 0 && !string.Equals(type.Ai, order.Ai, StringComparison.OrdinalIgnoreCase))
        {
            string alt = key + "~" + order.Ai;
            if (GetEnemyType(alt) == null)
            {
                RegisterDefaultType(alt, new EnemyType
                {
                    Name = type.Name, Template = type.Template, Ai = order.Ai, FreeRoam = type.FreeRoam,
                    HealthMultiplier = type.HealthMultiplier, Boss = type.Boss, Attacks = type.Attacks,
                    TargetDamage = type.TargetDamage, TargetDamageShare = type.TargetDamageShare,
                    DrawsHarmlessGuns = type.DrawsHarmlessGuns
                });
            }
            EnemyType? swapped = GetEnemyType(alt);
            if (swapped != null) { type = swapped; key = alt; }
        }

        var summoned = new List<Enemy>();
        int count = Math.Clamp(order.Count, 1, 30);
        // A ring: the slots the live units of this line already hold (a summon by a death has no summoner, so nothing holds one).
        bool ring = AiSummonEntry.IsRing(order.Place);
        int ringSlots = AiSummonEntry.RingSlots(order.Max, count);
        var heldSlots = new HashSet<int>();
        if (ring && !fromDeath)
        {
            foreach (Enemy other in inst.Enemies.Values)
            {
                if (other.RingSlot < 0 || !ReferenceEquals(other.Summoner, enemy)) continue;
                if (!other.SummonUnit.Equals(typeName, StringComparison.OrdinalIgnoreCase)) continue;
                if (!other.SummonRole.Equals(order.Role ?? "", StringComparison.OrdinalIgnoreCase)) continue;
                heldSlots.Add(other.RingSlot);
            }
        }
        for (int i = 0; i < count; i++)
        {
            int slot = ring ? AiSummonEntry.PickRingSlot(ringSlots, heldSlots.Contains, i) : -1;
            if (ring) heldSlots.Add(slot);
            SummonOffset(enemy, order, i, count, slot, ringSlots, out float x, out float y);
            // A free-roaming summoner (the open world) flies outside the arena square. Clamping the new unit into
            // that square dropped every summon on the starting beach, and a ring of one always on the same point.
            bool roam = enemy.FreeRoam || type.FreeRoam;
            ConfineTo(enemy.Area, roam, ref x, ref y, DestMargin);
            // A unit left on the spot the summoner stands on (the Zookeeper's Laser Fence at each corner) is not left again on top of
            // one of its own kind that is still there: the Zookeeper walks its square again and again, and every lap used to stack
            // another fence on the same corner. A summon by a death is left as asked.
            if (!fromDeath && AiSummonEntry.IsHere(order.Place) && SameKindStandsNear(inst, key, x, y, summoned)) continue;
            Enemy? fresh = CreateEnemy(inst, key, type, x, y, enemy.FromWave, now, log ?? ((_, _) => { }));
            if (fresh == null) continue;
            fresh.Group = enemy.Group;
            fresh.FreeRoam = roam;
            fresh.Area = roam ? null : enemy.Area;
            // "here" is the corner the summoner is standing on. Rotation 0 keeps a fixed four-way gun on the map axes
            // (the Laser Fence's mount is 45 degrees, and four bullets 90 degrees apart then leave on the cardinals).
            if (AiSummonEntry.IsHere(order.Place)) fresh.Rot = 0f;
            // The line's own heading wins over the unit's default (faces the player) and over "here" (up the map).
            float? facing = AiSummonEntry.FacingRot(order.Facing, order.Turn, enemy.Rot, enemy.X, enemy.Y, fresh.X, fresh.Y);
            if (facing.HasValue) fresh.Rot = facing.Value;
            // Where a thrown unit lands: a point beside the summoner as it stands now.
            if (order.To.Length > 0)
            {
                if (SummonAtPoint(enemy, order.To, out float spotX, out float spotY))
                {
                    ConfineTo(enemy.Area, roam, ref spotX, ref spotY, DestMargin);
                    fresh.HasSpot = true;
                    fresh.SpotX = spotX;
                    fresh.SpotY = spotY;
                }
                else if (log != null && reportedBrainFailures.Add("to|" + enemy.TypeKey + "|" + order.To))
                    log("ENEMY", "the AI of '" + enemy.TypeKey + "' throws to '" + order.To + "', which is not a point of its formation");
            }
            fresh.Summoner = fromDeath ? null : enemy;
            fresh.MadeByOther = true;
            fresh.FromBoss |= enemy.FromBoss || enemy.IsBoss;
            fresh.SummonUnit = typeName;
            fresh.SummonRole = order.Role ?? "";
            fresh.RingSlot = slot;
            fresh.Leader = fromDeath ? null : enemy;
            // Left by a death: it fights at once, like a summon of a live unit that is awake.
            if (fromDeath) fresh.Aggro = true;
            summoned.Add(fresh);
        }
        if (summoned.Count == 0) return;
        SendSpawns(inst, summoned, now);
        log?.Invoke("ENEMY", inst.Role + " " + Describe(enemy) + (fromDeath ? " left " : " summoned ") + summoned.Count + " x " + key +
            (fromDeath ? " where it died" : ""));
    }

    // How close (units) a living unit of the same type has to be for a unit left "here" not to be left again.
    private const float SameSpotGap = 2.5f;

    private static bool SameKindStandsNear(Instance inst, string key, float x, float y, List<Enemy> madeNow)
    {
        float gap2 = SameSpotGap * SameSpotGap;
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (other.Wreck || other.AllyKind != 0 || !string.Equals(other.TypeKey, key, StringComparison.Ordinal)) continue;
            if (madeNow.Contains(other)) continue;
            float dx = other.X - x, dy = other.Y - y;
            if (dx * dx + dy * dy <= gap2) return true;
        }
        return false;
    }

    private static void SummonOffset(Enemy enemy, AiSummonOrder order, int index, int count, int ringSlot, int ringSlots, out float x, out float y)
    {
        string place = (order.Place ?? "behind").ToLowerInvariant();
        if (AiSummonEntry.IsRing(place))
        {
            float ringRad = AiSummonEntry.RingAngle(order.Angle + (order.Relative ? enemy.Rot : 0f), ringSlot, ringSlots) * Rad;
            float radius = order.Distance <= 0f ? 5f : order.Distance;
            x = enemy.X + MathF.Sin(ringRad) * radius;
            y = enemy.Y + MathF.Cos(ringRad) * radius;
            return;
        }
        if (AiSummonEntry.IsHere(place))
        {
            x = enemy.X;
            y = enemy.Y;
            return;
        }
        if (AiSummonEntry.IsNear(place))
        {
            AiSummonEntry.Scatter(enemy.X, enemy.Y, Math.Max(0f, order.Distance), rng, out x, out y);
            return;
        }
        if (AiSummonEntry.IsRandom(place))
        {
            AiSummonEntry.Spread(enemy.X, enemy.Y, order.Distance, rng, out x, out y);
            return;
        }
        if (SummonAtPoint(enemy, place, out x, out y)) return;
        float distance = order.Distance <= 0f ? 5f : order.Distance;
        // The same fan as the simulator's (AiSim.SummonPoint).
        float rad = AiSummonEntry.SideAngle(place, enemy.Rot, index, count, order.Gap) * Rad;
        x = enemy.X + MathF.Sin(rad) * distance;
        y = enemy.Y + MathF.Cos(rad) * distance;
    }

    // An AI with "killSummonsOnDeath": once its unit is dead (gone from the room, or a wreck playing its death), every unit it summoned
    // blows up "killSummonsAfter" seconds later, with no XP and no loot (like a self-destruct), or at a time of its own up to
    // "killSummonsAfterMax". The clock of each summon starts the first tick its summoner is seen dead. Formation pieces it summoned
    // (member:<id>) are its summons too.
    private static void KillOrphanedSummons(Instance inst, double now, Action<string, string> log)
    {
        List<Enemy>? doomed = null;
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.DiesAt >= 0) continue;   // dying already (its death guns)
            Enemy? summoner = enemy.Summoner;
            if (summoner?.Ai == null || !summoner.Ai.Brain.KillSummonsOnDeath || enemy.Wreck)
            {
                enemy.OrphanDiesAt = -1;
                continue;
            }
            bool summonerAlive = inst.Enemies.TryGetValue(summoner.ShortId, out Enemy? found) && ReferenceEquals(found, summoner) && !summoner.Wreck;
            if (summonerAlive)
            {
                enemy.OrphanDiesAt = -1;
                continue;
            }
            if (enemy.OrphanDiesAt < 0) enemy.OrphanDiesAt = now + summoner.Ai.Brain.KillSummonsWait(Random.Shared.NextDouble());
            if (now >= enemy.OrphanDiesAt) (doomed ??= new List<Enemy>()).Add(enemy);
        }
        if (doomed == null) return;
        foreach (Enemy enemy in doomed) inst.SelfDestructed.Add(enemy.ShortId);
        Remove(inst, doomed, ReasonDestroyedByDamage, ResultDamage, now);
        log("ENEMY", inst.Role + " " + doomed.Count + " summon(s) of " + Describe(doomed[0].Summoner!) + " died with their summoner");
    }

    // A state with "despawnSummons" started: everything the unit has summoned so far goes away. Only marked here, before the state's own
    // summons are made: the caller is going through the room's units. KillDoomed takes them at the end of the same tick.
    // With despawnSummonsUnit only the summons of that unit go (AiCompiledState.DespawnsSummon): a boss's shots stay.
    private static void DoomSummons(Instance inst, Enemy summoner, AiCompiledState state)
    {
        foreach (Enemy other in inst.Enemies.Values)
        {
            if (!ReferenceEquals(other.Summoner, summoner) || other.Wreck) continue;   // one still firing its death guns goes too
            if (!state.DespawnsSummon(other.SummonUnit)) continue;
            other.Doomed = true;
            other.RingSlot = -1;   // its place on a ring is free for the units the state summons
        }
    }

    // The marked units go away without a sound: no explosion, no XP, no loot, no death guns and no death summons. A phase change can take
    // ten units at once, and that many explosions and bullet rings cost the players their frame rate (Kai's Timed Bombs). A unit whose AI
    // has "explodeOnDespawn" blows up instead, still with no XP, no loot, no death guns and no death summons (Kai's spear missiles).
    private static void KillDoomed(Instance inst, double now, Action<string, string> log)
    {
        List<Enemy>? doomed = null;
        List<Enemy>? blown = null;
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (!enemy.Doomed) continue;
            enemy.Doomed = false;
            if (enemy.Ai?.Brain.ExplodeOnDespawn == true && enemy.DiesAt < 0)
            {
                enemy.NoDeathGuns = true;
                (blown ??= new List<Enemy>()).Add(enemy);
            }
            else (doomed ??= new List<Enemy>()).Add(enemy);
        }
        if (doomed == null && blown == null) return;
        if (doomed != null)
        {
            foreach (Enemy enemy in doomed) inst.SelfDestructed.Add(enemy.ShortId);
            Remove(inst, doomed, ReasonVanished, ResultNone, now);
            log("ENEMY", inst.Role + " " + doomed.Count + " unit(s) vanished with an AI state, " + Describe(doomed[0]) + " first");
        }
        if (blown != null)
        {
            foreach (Enemy enemy in blown) inst.SelfDestructed.Add(enemy.ShortId);
            Remove(inst, blown, ReasonDestroyedByDamage, ResultDamage, now);
            log("ENEMY", inst.Role + " " + blown.Count + " unit(s) blew up with an AI state of their summoner (explodeOnDespawn), " + Describe(blown[0]) + " first");
        }
    }

    // Open world: what a unit summoned stays behind when it dies or is unloaded, and no site keeps track of it. Once its
    // summoner is gone and no player is within "radius", it vanishes, so the world does not fill with them.
    public static int RemoveStrandedSummons(NetConnection connection, IReadOnlyList<(float X, float Y)> players, float radius, double now)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            float radius2 = radius * radius;
            List<Enemy> stranded = inst.Enemies.Values.Where(e => SummonerIsGone(inst, e) &&
                players.All(p => (p.X - e.X) * (p.X - e.X) + (p.Y - e.Y) * (p.Y - e.Y) > radius2)).ToList();
            Remove(inst, stranded, ReasonVanished, ResultNone, now);
            return stranded.Count;
        }
    }

    // A place "point:id" or "point:formation/id" sits on that formation point, in front of and beside the summoner.
    private static bool SummonAtPoint(Enemy enemy, string place, out float x, out float y)
    {
        x = 0f;
        y = 0f;
        if (!place.StartsWith("point:", StringComparison.OrdinalIgnoreCase)) return false;
        string rest = place.Substring(6);
        int slash = rest.IndexOf('/');
        FormationFile? file = slash >= 0 ? Formations.Library.Get(rest.Substring(0, slash)) : ResolveFormation(enemy);
        file ??= ResolveFormation(enemy);
        if (!FormationMotion.TryPointOffset(place, file, out float localX, out float localY)) return false;
        FormationMotion.Pose pose = FormationMotion.Slot(enemy.X, enemy.Y, enemy.Rot, 0f, localX, localY);
        x = pose.X;
        y = pose.Y;
        return true;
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
