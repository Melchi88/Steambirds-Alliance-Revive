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
    // that formation. Otherwise the one the type names ("ai"). A type with no AI gets the generic AI of its old
    // "behavior" (chase when it has none). null only when that generic file is missing (then the built-in flight runs).
    private static string? EffectiveAi(EnemyType type)
    {
        string formationId = (type.Formation ?? "").Trim();
        if (formationId.Length > 0)
        {
            string leaderAi = (Formations.Library.Get(formationId)?.LeaderAi ?? "").Trim();
            if (leaderAi.Length > 0) return leaderAi;
        }
        if (!string.IsNullOrWhiteSpace(type.Ai)) return type.Ai;
        string generic = "generic_" + NormalizeBehavior(type.Behavior);
        return aiLibrary.Brains.ContainsKey(generic) ? generic : null;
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

    // A gun mount may shoot now: the active AI state decides; without one, the guns of the type.
    private static bool GunAllowed(Enemy enemy, int index)
    {
        int[]? fromBrain = enemy.Ai?.Out.Guns;
        if (fromBrain != null && fromBrain.Length > 0) return Array.IndexOf(fromBrain, index) >= 0;
        return enemy.ActiveGuns.Count == 0 || enemy.ActiveGuns.Contains(index);
    }

    // One tick of the AI of a unit that has a brain: runs the state machine and does what the states ask on the way (message,
    // speech, look, homing bullets, shield, summons). The caller turns the output into flight (Think).
    private static AiOutput BrainStep(Instance inst, Enemy enemy, double now, float dt, float velMin, float velMax, bool validTarget,
        Action<string, string>? log)
    {
        AiRuntime ai = enemy.Ai!;
        var sense = new AiSense
        {
            X = enemy.X, Y = enemy.Y, Rot = enemy.Rot, Vel = enemy.Vel,
            VelMin = velMin, VelMax = velMax,
            HomeX = enemy.HomeX, HomeY = enemy.HomeY,
            HealthFraction = enemy.MaxHp > 0f ? enemy.Health / enemy.MaxHp : 1f,
            HasTarget = validTarget,
            TargetX = inst.PlayerX, TargetY = inst.PlayerY, TargetVX = inst.PlayerVX, TargetVY = inst.PlayerVY,
            HasLeader = enemy.Leader != null && inst.Enemies.ContainsKey(enemy.Leader.ShortId),
            LeaderX = enemy.Leader?.X ?? 0f, LeaderY = enemy.Leader?.Y ?? 0f,
            Now = now, Dt = dt, LastHitAt = enemy.LastDamagedAt,
            SummonsAlive = ai.Brain.NeedsSummonCount ? CountSummons(inst, enemy, "", "") : 0,
            CountMatching = ai.Brain.NeedsSummonCount ? (unit, role) => CountSummons(inst, enemy, unit, role) : null,
            HasSummoner = enemy.Summoner != null && inst.Enemies.ContainsKey(enemy.Summoner.ShortId),
            SummonerX = enemy.Summoner?.X ?? 0f, SummonerY = enemy.Summoner?.Y ?? 0f, SummonerRot = enemy.Summoner?.Rot ?? 0f,
            CountSiblings = name => CountSiblings(inst, enemy, name),
            SummonerState = enemy.Summoner != null && inst.Enemies.ContainsKey(enemy.Summoner.ShortId) ? enemy.Summoner.Ai?.State.Id ?? "" : ""
        };
        AiOutput o = ai.Step(sense);

        if (o.Entered)
        {
            if (log != null)
                log("ENEMY", inst.Role + " " + Describe(enemy) + " AI " + ai.Brain.Id + ": " +
                    (o.PreviousState == null ? "" : o.PreviousState.Id + " -> ") + o.State.Id);
            foreach (AiCompiledState entered in o.EnteredStates)
            {
                if (entered.Message.Length > 0) Warn(inst, entered.Message);
                if (entered.Bark.Length > 0) Speak(inst, enemy, entered.Bark);
                if (entered.Emote.Length > 0) ShowEmote(inst, enemy, entered.Emote);
                if (entered.Homing.HasValue) enemy.Homing = entered.Homing.Value;
                if (entered.Effect.Length > 0)
                {
                    // A new look from this state on (it stays until another state changes it; a shield shows its own meanwhile).
                    enemy.BaseEffect = MonoHash.StatefulEffectId(entered.Effect);
                    if (now >= enemy.ShieldUntil && enemy.EffectId != enemy.BaseEffect)
                    {
                        enemy.EffectId = enemy.BaseEffect;
                        enemy.EffectChanged = true;
                    }
                }
            }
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

    // The one AI in ai\brains\world whose units list names this template (the Ambassador for ufo, the Inquisitor for
    // highmountainhunter). Null when none do, or when more than one does: the host picks among those in the launcher.
    public static string? WorldAiMadeFor(string template) => aiLibrary.WorldAiMadeFor(template);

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
                Ai = "generic_chase",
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
        if (life <= 0f || enemy.Asleep || enemy.Wreck || now < enemy.ActiveAt) return false;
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
                    HealthMultiplier = type.HealthMultiplier, Boss = type.Boss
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
            fresh.Summoner = fromDeath ? null : enemy;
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

    private static void SummonOffset(Enemy enemy, AiSummonOrder order, int index, int count, int ringSlot, int ringSlots, out float x, out float y)
    {
        string place = (order.Place ?? "behind").ToLowerInvariant();
        if (AiSummonEntry.IsRing(place))
        {
            float ringRad = AiSummonEntry.RingAngle(order.Angle, ringSlot, ringSlots) * Rad;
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
        float step = count <= 1 ? 0f : (index - (count - 1) * 0.5f) * 40f;
        float facing = place switch
        {
            "front" => enemy.Rot + step,
            "left" => enemy.Rot - 90f + step,
            "right" => enemy.Rot + 90f + step,
            _ => enemy.Rot + 180f + step
        };
        float rad = facing * Rad;
        x = enemy.X + MathF.Sin(rad) * distance;
        y = enemy.Y + MathF.Cos(rad) * distance;
    }

    // An AI with "killSummonsOnDeath": once its unit is dead (gone from the room, or a wreck playing its death), every unit it summoned
    // blows up "killSummonsAfter" seconds later, with no XP and no loot (like a self-destruct). The clock of each summon starts the
    // first tick its summoner is seen dead. Formation pieces it summoned (member:<id>) are its summons too.
    private static void KillOrphanedSummons(Instance inst, double now, Action<string, string> log)
    {
        List<Enemy>? doomed = null;
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            Enemy? summoner = enemy.Summoner;
            if (summoner?.Ai == null || !summoner.Ai.Brain.KillSummonsOnDeath || enemy.Wreck)
            {
                enemy.SummonerLostAt = -1;
                continue;
            }
            bool summonerAlive = inst.Enemies.TryGetValue(summoner.ShortId, out Enemy? found) && ReferenceEquals(found, summoner) && !summoner.Wreck;
            if (summonerAlive)
            {
                enemy.SummonerLostAt = -1;
                continue;
            }
            if (enemy.SummonerLostAt < 0) enemy.SummonerLostAt = now;
            if (now >= enemy.SummonerLostAt + summoner.Ai.Brain.KillSummonsAfter) (doomed ??= new List<Enemy>()).Add(enemy);
        }
        if (doomed == null) return;
        if (inst.SelfDestructed.Count > 500) inst.SelfDestructed.Clear();
        foreach (Enemy enemy in doomed) inst.SelfDestructed.Add(enemy.ShortId);
        Remove(inst, doomed, ReasonDestroyedByDamage, ResultDamage, now);
        log("ENEMY", inst.Role + " " + doomed.Count + " summon(s) of " + Describe(doomed[0].Summoner!) + " died with their summoner");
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
