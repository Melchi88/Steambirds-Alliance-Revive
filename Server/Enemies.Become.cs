using Lidgren.Network;
using SteambirdsAi;

// A unit that turns into another game unit (the "becomes" of an AI state): the small Pufferfish swells into the big one. The client
// builds a unit from the template it was spawned with and has no message that changes it, so the old body is taken away from every
// client (a "vanished" kill, the same one the open world's view radius uses) and, a moment later, the same unit is shown again
// with the new template. It keeps its short id, its place, heading, health fraction, group, summoner, leader and formation, so
// nothing that holds its id (a spawn site, a room, a script, a quest pointer) loses it.
//
// A state with "becomes" that is the FIRST state of a unit (the one it is born in) is a birth instead: CreateEnemy makes the other
// unit right away and nobody ever sees this one.
public static partial class Enemies
{
    // Seconds nobody knows the unit between the old body and the new one: long enough for the client to drop the old one before it
    // is told about the new one (the two messages carry the same short id), short enough to read as a swap.
    private const double BecomeGapSeconds = 0.25;

    // How many units a birth may hand over to another one in a row (a "becomes" that points back would never end).
    private const int MaxBirthBecomes = 4;

    // The unit a state sends this one to, when this unit is being created: null when the state does not turn it into another one
    // (or the type it names does not exist).
    private static EnemyType? BirthBecomes(string typeKey, EnemyType owner, string? aiId, string startState, Action<string, string> log,
        out string key, out AiCompiledState? state)
    {
        key = "";
        state = null;
        AiBrain? brain = string.IsNullOrWhiteSpace(aiId) ? null : aiLibrary.Get(aiId);
        if (brain == null || brain.States.Length == 0) return null;
        int index = startState.Length > 0 ? brain.IndexOf(startState) : -1;
        if (index < 0) index = brain.Initial;
        if (index < 0 || index >= brain.States.Length) return null;
        AiCompiledState first = brain.States[index];
        if (first.Becomes.Length == 0) return null;
        EnemyType? other = FindSummonType(typeKey, first.Becomes, out key);
        if (other == null)
        {
            if (reportedBrainFailures.Add("becomes|" + typeKey + "|" + first.Becomes))
                log("ENEMY", "the AI '" + brain.Id + "' turns the unit into '" + first.Becomes + "', which does not exist");
            return null;
        }
        state = first;
        return InheritFrom(owner, other, ref key);
    }

    // The type of the unit a swap makes. A type the host made for it (enemies.json) is used as it is. Without one the unit is the game's
    // own (FindSummonType registers "summon/<unit>" with the default numbers), and it keeps what the old type says about how tough and
    // fast the whole thing is: the health, speed, turn and fire rate multipliers. The open world's enemy health multiplier is one of
    // them (WorldServer.EnsureType puts it on the type), so a Pufferfish keeps the health the host asked for after it swells.
    private static EnemyType InheritFrom(EnemyType owner, EnemyType made, ref string key)
    {
        if (!key.StartsWith("summon/", StringComparison.Ordinal)) return made;
        float health = Positive(owner.HealthMultiplier), speed = Positive(owner.SpeedMultiplier);
        float turn = Positive(owner.TurnMultiplier), rate = Positive(owner.FireRateMultiplier);
        if (health == 1f && speed == 1f && turn == 1f && rate == 1f) return made;

        // One registered type for each set of numbers ("summon/pufferfish~x1.5-1-1-1"), so units made later reuse it.
        string inherited = key.Split('~')[0] + "~x" + string.Join("-", new[] { health, speed, turn, rate }
            .Select(v => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));
        EnemyType? known = GetEnemyType(inherited);
        if (known == null)
        {
            known = new EnemyType
            {
                Name = made.Name,
                Template = made.Template,
                Ai = made.Ai,
                FreeRoam = made.FreeRoam,
                HealthMultiplier = health,
                SpeedMultiplier = speed,
                TurnMultiplier = turn,
                FireRateMultiplier = rate
            };
            RegisterDefaultType(inherited, known);
        }
        key = inherited;
        return known;
    }

    // Turns a living unit into the unit the state names (AiCompiledState.Becomes). False when it cannot (the type does not exist, or
    // the unit is a wreck or an ally): the unit then goes on as it was.
    private static bool BecomeUnit(Instance inst, Enemy enemy, AiCompiledState state, double now, Action<string, string>? log)
    {
        if (enemy.Wreck || enemy.AllyKind != 0 || state.Becomes.Length == 0) return false;
        EnemyType? type = FindSummonType(enemy.TypeKey, state.Becomes, out string key);
        if (type == null)
        {
            if (log != null && reportedBrainFailures.Add("becomes|" + enemy.TypeKey + "|" + state.Becomes))
                log("ENEMY", "the AI of '" + enemy.TypeKey + "' turns the unit into '" + state.Becomes + "', which does not exist");
            return false;
        }
        type = InheritFrom(enemy.Type, type, ref key);
        GameUnit? model = Resolver(type, out string reason);
        if (model == null)
        {
            if (log != null && reportedFailures.Add(key + "|" + type.Template + "|" + catalog.Count))
                log("ENEMY", "type '" + key + "' (template '" + type.Template + "') could not replace '" + enemy.TypeKey + "': " + reason);
            return false;
        }

        string before = Describe(enemy);
        Action<string, string> say = log ?? ((_, _) => { });

        // The clients forget the old body (only the ones who knew it when the instance filters by distance or room).
        var one = new List<Enemy> { enemy };
        if (!inst.Filtering) SendKills(inst, null, one, ReasonVanished, ResultNone, now);
        else
        {
            foreach (NetConnection member in inst.Members.ToList())
                if (inst.Known.TryGetValue(member.RemoteUniqueIdentifier, out HashSet<int>? known) && known.Contains(enemy.ShortId))
                    SendKills(inst, member, one, ReasonVanished, ResultNone, now);
        }
        foreach (HashSet<int> known in inst.Known.Values) known.Remove(enemy.ShortId);

        // The new body: what CreateEnemy works out from the type, with the health the unit has left as a fraction.
        float fraction = enemy.MaxHp > 0f ? Math.Clamp(enemy.Health / enemy.MaxHp, 0.001f, 1f) : 1f;
        enemy.TypeKey = key;
        enemy.Type = type;
        enemy.Model = model;
        enemy.Boss = type.Boss;
        enemy.Behavior = TypeFlight(type);
        enemy.Aggro = true;
        enemy.FreeRoam = enemy.FreeRoam || type.FreeRoam;
        enemy.Invulnerable = enemy.Invulnerable || type.Invulnerable;
        enemy.Homing = type.HomingBullets;

        float health = type.Health > 0f ? type.Health : model.MaxHp;
        if (health <= 0f) health = 100f;
        health *= Positive(type.HealthMultiplier) * Positive(config.GlobalHealthMultiplier);
        if (type.MaxHealth > 0f) health = Math.Min(health, type.MaxHealth);
        enemy.MaxHp = Math.Max(1f, health);
        enemy.Health = Math.Max(1f, enemy.MaxHp * fraction);
        enemy.HealthChanged = true;

        enemy.VelMax = Math.Max(0f, model.VelMax) * Positive(type.SpeedMultiplier);
        enemy.VelMin = Math.Clamp(model.VelMin * Positive(type.SpeedMultiplier), 0f, enemy.VelMax);
        enemy.MaxTurn = (model.Turn > 1f ? model.Turn : 120f) * Positive(type.TurnMultiplier);
        enemy.Vel = Math.Min(enemy.Vel, enemy.VelMax);

        enemy.Guns.Clear();
        foreach (GameGun gun in model.Guns)
            enemy.Guns.Add(new GunState { Model = gun, Ammo = Math.Max(1, gun.Burst) });
        enemy.ActiveGuns = new List<int>(type.Guns ?? new List<int>());
        enemy.MountsSynced = false;

        enemy.BaseEffect = MonoHash.StatefulEffectId(type.VisualEffect);
        enemy.EffectId = enemy.BaseEffect;
        enemy.EffectChanged = true;
        enemy.StatusFlags = StatusFlagsOf(type.StatusEffect);
        enemy.FlagsChanged = true;
        enemy.ShieldUntil = 0.0;

        string aiId = state.BecomesAi.Length > 0 ? state.BecomesAi : EffectiveAi(type) ?? "";
        enemy.Ai = AttachBrain(key, aiId, say, state.BecomesState);

        // Hidden for a moment, then shown as the new unit; it does nothing while the new body is not there (Think waits for ActiveAt).
        enemy.HiddenUntil = now + BecomeGapSeconds;
        enemy.RespawnPending = true;
        enemy.ActiveAt = enemy.HiddenUntil + 0.3;
        HoldSpawnShield(enemy, now);
        if (enemy.ShieldUntil > now) enemy.StatusFlags |= FlagShielded;

        SendBossCount(inst);
        log?.Invoke("ENEMY", inst.Role + " " + before + " became " + Describe(enemy) + (enemy.Ai != null ? " (AI " + enemy.Ai.Brain.Id + ")" : ""));
        return true;
    }

    // Tells the clients about the units whose new body is ready (the open world's view radius does it by itself, UpdateInterest).
    private static void ShowBecomeUnits(Instance inst, double now)
    {
        List<Enemy>? due = null;
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (!enemy.RespawnPending || now < enemy.HiddenUntil) continue;
            enemy.RespawnPending = false;
            (due ??= new List<Enemy>()).Add(enemy);
        }
        if (due != null && !inst.Filtering) SendSpawnBatches(inst, due, now, null);
    }
}
