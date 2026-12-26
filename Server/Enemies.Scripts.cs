using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;

// Scripts for the walker tutorial and other scripted rooms: create units by script, group wake-up and removal.
public static partial class Enemies
{
    // ================================================================== scripts (Tutorial)

    // Registers a type in the code. enemies.json, if it has a type with the same key, takes precedence.
    public static void RegisterDefaultType(string key, EnemyType type)
    {
        lock (Game.Lock)
        {
            if (string.IsNullOrWhiteSpace(type.Name)) type.Name = key;
            type.Template ??= "auto:weak";
            type.Behavior = NormalizeBehavior(type.Behavior);
            type.Guns ??= new List<int>();
            defaultTypes[key] = type;
        }
    }

    // Type by key: first enemies.json, then the ones registered in the code.
    public static EnemyType? GetEnemyType(string key)
    {
        lock (Game.Lock)
        {
            if (config.Types.TryGetValue(key, out EnemyType? fromFile)) return fromFile;
            return defaultTypes.TryGetValue(key, out EnemyType? fallback) ? fallback : null;
        }
    }

    // Creates a script unit at (x, y) and sends the SpawnUnitsBatch at once.
    // rotation: degrees (0 = +Y); NaN = facing the player. invulnerable: null = the type's value.
    // Returns the shortId, or 0 if it could not (type without a template in the catalog, unit limit...).
    // companion: a part of a boss already made, which the unit limit does not stop (CreateEnemy).
    public static int CreateFromScript(NetServer server, NetConnection connection, string role, string key, float x, float y,
        float rotation, string group, Ground.Rect? area, bool? invulnerable, double now, Action<string, string> log, bool companion = false)
    {
        lock (Game.Lock)
        {
            EnemyType? type = GetEnemyType(key);
            if (type == null)
            {
                if (reportedFailures.Add("script|" + key))
                    log("ENEMY", "script: the type '" + key + "' does not exist (neither in enemies.json nor in the code)");
                return 0;
            }

            Instance inst = GetInstance(server, connection, role, now);
            spawnLog = log;
            Enemy? enemy = CreateEnemy(inst, key, type, x, y, false, now, log, companion: companion);
            if (enemy == null) return 0;

            enemy.Group = group ?? "";
            enemy.Area = area;
            if (invulnerable.HasValue) enemy.Invulnerable = invulnerable.Value;
            if (!float.IsNaN(rotation)) enemy.Rot = NormalizeAngle(rotation);

            SendSpawns(inst, new List<Enemy> { enemy }, now);
            return enemy.ShortId;
        }
    }

    // A Combat Sim wave unit (or any one-off template) at a world position. fromWave: it counts as a wave enemy and
    // comes for the player at once. Returns the shortId, or 0 when the template cannot be created.
    public static int SpawnTemplate(NetServer server, NetConnection connection, string role, string template, float x, float y,
        bool fromWave, bool boss, double now, Action<string, string> log)
    {
        if (string.IsNullOrWhiteSpace(template)) return 0;
        lock (Game.Lock)
        {
            var type = new EnemyType
            {
                Name = template,
                Template = template,
                Behavior = "chase",
                Ai = SteambirdsShared.DefaultUnitAi.For(template),
                FreeAim = true,
                Boss = boss,
                Team = 2
            };
            Instance inst = GetInstance(server, connection, role, now);
            Enemy? enemy = CreateEnemy(inst, "combatsim:" + template, type, x, y, fromWave, now, log);
            if (enemy == null) return 0;
            SendSpawns(inst, new List<Enemy> { enemy }, now);
            return enemy.ShortId;
        }
    }

    // A unit a map script or a dungeon made for another one (both by shortId): it is a summon for the loot (Enemy.MadeByOther), and
    // when the maker is a boss or a boss's minion, so is this one (Enemy.FromBoss).
    public static void SetMaker(NetConnection connection, int unitId, int makerId)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Enemies.TryGetValue(unitId, out Enemy? unit) || !inst.Enemies.TryGetValue(makerId, out Enemy? maker) || unit == maker) return;
            unit.MadeByOther = true;
            if (maker.FromBoss || maker.IsBoss) unit.FromBoss = true;
            // Its formation was born with it, before the maker was known: its pieces are summons too.
            if (unit.Formation != null && ReferenceEquals(unit.Formation.Leader, unit))
            {
                foreach (Enemy part in unit.Formation.Parts)
                {
                    part.MadeByOther = true;
                    if (unit.FromBoss) part.FromBoss = true;
                }
            }
        }
    }

    // How many of these short ids are still alive in the player's instance.
    public static int CountAlive(NetConnection connection, IReadOnlyList<int> ids)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            int alive = 0;
            foreach (int id in ids)
            {
                if (inst.Enemies.ContainsKey(id)) alive++;
            }
            return alive;
        }
    }

    // Makes a unit the escort of another one (both by shortId): an AI with the "orbitLeader" move circles its leader.
    public static void SetLeader(NetConnection connection, int followerId, int leaderId)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (inst.Enemies.TryGetValue(followerId, out Enemy? follower) && inst.Enemies.TryGetValue(leaderId, out Enemy? leader) && follower != leader)
                follower.Leader = leader;
        }
    }

    // How many units of the group still exist on this connection.
    public static int CountAlive(NetConnection connection, string group)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            return inst.Enemies.Values.Count(i => i.Group == group);
        }
    }

    // Living units of the group a dungeon room still waits for (to call the next wave or to count as cleared): the units whose AI
    // says excludeFromRoomClear (a shooter a bomb leaves where it died) are not waited for. Scripts count the whole group (CountAlive).
    public static int CountNeededToClear(NetConnection connection, string group)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            return inst.Enemies.Values.Count(i => i.Group == group && !SkipsRoomClear(i));
        }
    }

    private static bool SkipsRoomClear(Enemy enemy) => enemy.Ai != null && enemy.Ai.Brain.ExcludeFromRoomClear;

    // Living units of this template that lead themselves. "visit" receives the id, the position and the formation id
    // forced on the type (empty when the AI or the unit binding decided).
    public static void VisitSoloTemplate(NetConnection connection, string template, Action<int, float, float, string> visit)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Wreck || enemy.AllyKind != 0 || enemy.FormationMemberId.Length > 0) continue;
                string name = enemy.Type.Template ?? "";
                if (name.Length == 0 || name.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) name = enemy.Type.Name ?? "";
                if (!name.Equals(template, StringComparison.OrdinalIgnoreCase)) continue;
                visit(enemy.ShortId, enemy.X, enemy.Y, enemy.Type.Formation ?? "");
            }
        }
    }

    // Living units of this template that lead themselves (not a piece of someone else's formation). "where" can limit them
    // by id and position (a biome, or units that are not already counted on a spawn site).
    public static int CountSoloTemplate(NetConnection connection, string template, Func<int, float, float, bool> where)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            int count = 0;
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Wreck || enemy.AllyKind != 0 || enemy.FormationMemberId.Length > 0) continue;
                string name = enemy.Type.Template ?? "";
                if (name.Length == 0 || name.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) name = enemy.Type.Name ?? "";
                if (!name.Equals(template, StringComparison.OrdinalIgnoreCase)) continue;
                if (!where(enemy.ShortId, enemy.X, enemy.Y)) continue;
                count++;
            }
            return count;
        }
    }

    // The living unit of this template nearest to (x, y), within radius (world units). 0 when there is none.
    public static int NearestOfTemplate(NetConnection connection, string template, float x, float y, float radius,
        out float unitX, out float unitY)
    {
        unitX = 0f;
        unitY = 0f;
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            int best = 0;
            float bestDistance = radius * radius;
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Wreck) continue;
                string name = enemy.Type.Template ?? "";
                if (name.Length == 0 || name.StartsWith("auto:", StringComparison.OrdinalIgnoreCase)) name = enemy.Type.Name ?? "";
                if (!name.Equals(template, StringComparison.OrdinalIgnoreCase)) continue;
                float dx = enemy.X - x, dy = enemy.Y - y;
                float distance = dx * dx + dy * dy;
                if (distance > bestDistance) continue;
                best = enemy.ShortId;
                bestDistance = distance;
                unitX = enemy.X;
                unitY = enemy.Y;
            }
            return best;
        }
    }

    public static bool IsAlive(NetConnection connection, int shortId)
    {
        if (shortId == 0) return false;
        lock (Game.Lock)
        {
            return instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst) && inst.Enemies.ContainsKey(shortId);
        }
    }

    public static bool GetPosition(NetConnection connection, int shortId, out float x, out float y)
    {
        lock (Game.Lock)
        {
            if (instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst) &&
                inst.Enemies.TryGetValue(shortId, out Enemy? enemy))
            {
                x = enemy.X;
                y = enemy.Y;
                return true;
            }
            x = 0f;
            y = 0f;
            return false;
        }
    }

    // Turns the invulnerability of a whole group on or off (walls locked until the room is cleared).
    public static void SetInvulnerable(NetConnection connection, string group, bool val)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Group == group) enemy.Invulnerable = val;
            }
        }
    }

    // Puts the enemy shield paint on a whole group for as long as it lives, or takes it off (the shielded gates). It only paints:
    // what keeps the units from being hurt is their invulnerability.
    public static void SetShieldPaint(NetConnection connection, string group, bool val)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Group == group) enemy.ShieldUntil = val ? double.MaxValue : 0.0;
            }
        }
    }

    // ------------------------------------------------------------------ one unit (dungeon server)

    // Health of one unit as a fraction (0..1). False if the unit does not exist (anymore) for this connection.
    public static bool GetHealth(NetConnection connection, int shortId, out float fraction)
    {
        lock (Game.Lock)
        {
            fraction = 0f;
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return false;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return false;
            fraction = enemy.MaxHp > 0f ? Math.Clamp(enemy.Health / enemy.MaxHp, 0f, 1f) : 0f;
            return true;
        }
    }

    public static void SetUnitInvulnerable(NetConnection connection, int shortId, bool val)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) enemy.Invulnerable = val;
        }
    }

    // Visual effect of one unit (statefulEffects name; null or empty turns it off). Goes in the next UpdateUnitsBatch.
    public static void SetVisualEffect(NetConnection connection, int shortId, string? effect)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return;
            enemy.BaseEffect = MonoHash.StatefulEffectId(effect);
            if (enemy.ShieldUntil > 0) return;   // the shield effect stays until the shield ends
            enemy.EffectId = enemy.BaseEffect;
            enemy.EffectChanged = true;
        }
    }

    // True (once) if the unit went off by itself on a player (a bomb or a mine) instead of being shot or removed.
    public static bool TakeSelfDestruct(NetConnection connection, int shortId)
    {
        lock (Game.Lock)
        {
            return instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst) && inst.SelfDestructed.Remove(shortId);
        }
    }

    // True (once) if the unit left by itself (an AI state with "despawn"): it was not killed.
    public static bool TakeDespawned(NetConnection connection, int shortId)
    {
        lock (Game.Lock)
        {
            return instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst) && inst.Despawned.Remove(shortId);
        }
    }

    // Removes one unit. destroyed = true: explodes (DestroyedFromDamage, no XP); false: disappears (Fizzled).
    public static bool RemoveUnit(NetConnection connection, int shortId, bool destroyed, double now)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return false;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return false;
            var gone = new List<Enemy> { enemy };
            // A leader that is taken away (not killed) takes its pieces with it, the ones summoned later included.
            if (!destroyed && enemy.Formation != null && ReferenceEquals(enemy.Formation.Leader, enemy))
                gone.AddRange(enemy.Formation.Parts.Where(part => inst.Enemies.ContainsKey(part.ShortId)));
            Remove(inst, gone, destroyed ? ReasonDestroyedByDamage : ReasonVanished,
                destroyed ? ResultDamage : ResultNone, now);
            return true;
        }
    }

    // The unit hunts the player from now on, however far away it is (waves and summons: they must not wander off until the
    // player comes within the type's aggro radius).
    public static void ForceAggro(NetConnection connection, int shortId)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return;
            if (!enemy.Asleep) enemy.Aggro = true;
        }
    }

    // True if the type is only a "controller" of the original server: invisible art and no armed gun. The client draws
    // nothing for it but still shows a health bar and lets it count as an enemy, so the dungeon server does not create it.
    public static bool IsControllerOnly(string key)
    {
        lock (Game.Lock)
        {
            EnemyType? type = GetEnemyType(key);
            if (type == null) return false;
            GameUnit? model = Resolver(type, out _);
            if (model == null) return false;
            return model.Art.StartsWith("!EnemyInvisible", StringComparison.OrdinalIgnoreCase) && !model.Armed;
        }
    }

    // Names of the living units of a group (the dungeon tells the player what is still holding a room).
    public static List<string> AliveNamesInGroup(NetConnection connection, string group)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return new List<string>();
            return inst.Enemies.Values.Where(e => e.Group == group && !SkipsRoomClear(e)).Select(e => e.Type.Name).ToList();
        }
    }

    // True if the unit is still waiting (pre-placed and not woken up yet).
    public static bool IsAsleep(NetConnection connection, int shortId)
    {
        lock (Game.Lock)
        {
            return instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst) &&
                inst.Enemies.TryGetValue(shortId, out Enemy? enemy) && enemy.Asleep;
        }
    }

    // Pre-placed: the unit waits idle, with no target. wakeRadius > 0: wakes up when the player gets
    // to that distance (units); 0: only by the script (WakeGroup) or with a hit.
    public static void SetAsleep(NetConnection connection, int shortId, bool asleep, float wakeRadius)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return;
            // The game keeps a unit with deactivationType never or activateOnSpawn running when no player is near: waiting for a player
            // to come within a wake radius is the same distance rule, so it does not apply. A unit a script holds (radius 0) still waits.
            if (asleep && wakeRadius > 0f && enemy.Data?.StaysActive == true) return;
            enemy.Asleep = asleep;
            enemy.WakeRadius = Math.Max(0f, wakeRadius);
            if (asleep)
            {
                enemy.Aggro = false;
                enemy.Vel = 0f;
            }
        }
    }

    // Wakes the whole group (they start aiming at the player). Returns how many woke up now.
    public static int WakeGroup(NetConnection connection, string group, double now)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            int awake = 0;
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Group != group || !enemy.Asleep) continue;
                Wake(enemy, now);
                awake++;
            }
            return awake;
        }
    }

    // Wakes one unit (the script wakes the hangar turrets one after another).
    public static void WakeUnit(NetConnection connection, int shortId, double now)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (inst.Enemies.TryGetValue(shortId, out Enemy? enemy) && enemy.Asleep) Wake(enemy, now);
        }
    }

    // True if anyone in the group already woke up (or if the group has no one left waiting).
    public static bool GroupAwake(NetConnection connection, string group)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return true;
            bool any = false;
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Group != group) continue;
                if (!enemy.Asleep) return true;
                any = true;
            }
            return !any;
        }
    }

    // Whoever was waiting and got provoked (too close or hit) wakes their group.
    private static void WakeGroupInternal(Instance inst, Enemy provoked, double now)
    {
        if (string.IsNullOrEmpty(provoked.Group))
        {
            Wake(provoked, now);
            return;
        }
        foreach (Enemy enemy in inst.Enemies.Values)
        {
            if (enemy.Group == provoked.Group && enemy.Asleep) Wake(enemy, now);
        }
    }

    private static void Wake(Enemy enemy, double now)
    {
        enemy.Asleep = false;
        enemy.Resting = false;
        enemy.Aggro = true;
        // The first shot delay counts from now (nobody fires the instant they wake up).
        if (enemy.ActiveAt < now) enemy.ActiveAt = now;
    }

    // Destination of an "escort" unit (the ally shows the way). active = false: goes back to following the player.
    public static void SetDestination(NetConnection connection, int shortId, float x, float y, bool active)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return;
            enemy.HasDest = active;
            enemy.DestX = x;
            enemy.DestY = y;
        }
    }

    // The unit was created away from its point and flies to (destX, destY), that point, at "speed", slowing down as it gets
    // there (Enemies.Flight.cs). It does not shoot until then.
    public static void BeginArrival(NetConnection connection, int shortId, float destX, float destY, float speed)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return;
            enemy.HomeX = destX;
            enemy.HomeY = destY;
            enemy.DestX = destX;
            enemy.DestY = destY;
            enemy.HasDest = true;
            enemy.Arriving = true;
            enemy.ArriveSpeed = speed;
            enemy.Asleep = false;
            enemy.Aggro = false;
            enemy.ActiveAt = 0;
            enemy.Vel = speed;
            enemy.Rot = HeadingTo(destX - enemy.X, destY - enemy.Y);
        }
    }

    // The rotation that points along (dx, dy): 0 = +Y, clockwise.
    private static float HeadingTo(float dx, float dy) => (MathF.Atan2(dx, dy) * 180f / MathF.PI + 360f) % 360f;

    // The destination of a "drill" unit and whether it stands still now (DungeonServer.Drill.cs sets both every tick).
    public static void SetDrillTarget(NetConnection connection, int shortId, float x, float y, bool hold)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return;
            enemy.HasDest = true;
            enemy.DestX = x;
            enemy.DestY = y;
            enemy.DrillHold = hold;
        }
    }

    // Gives health back to one unit, up to its maximum. False if it does not exist or it was already full.
    public static bool Heal(NetConnection connection, int shortId, float amount)
    {
        if (amount <= 0f) return false;
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return false;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy) || enemy.MaxHp <= 0f) return false;
            if (enemy.Health >= enemy.MaxHp) return false;
            enemy.Health = Math.Min(enemy.MaxHp, enemy.Health + amount);
            enemy.HealthChanged = true;
            return true;
        }
    }

    // Health in points (GetHealth gives only the fraction): the drill digs a wall by taking away a share of its points every tick.
    public static bool GetHealthPoints(NetConnection connection, int shortId, out float health, out float max)
    {
        health = 0f;
        max = 0f;
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return false;
            if (!inst.Enemies.TryGetValue(shortId, out Enemy? enemy)) return false;
            health = enemy.Health;
            max = enemy.MaxHp;
            return true;
        }
    }

    // Removes a whole group. destroyed = true: explodes (DestroyedFromDamage); false: disappears (Fizzled).
    public static int RemoveGroup(NetConnection connection, string group, bool destroyed, double now)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            List<Enemy> ofGroup = inst.Enemies.Values.Where(i => i.Group == group).ToList();
            Remove(inst, ofGroup, destroyed ? ReasonDestroyedByDamage : ReasonVanished, destroyed ? ResultDamage : ResultNone, now);
            return ofGroup.Count;
        }
    }

    // Removes everything of this connection (the script restarted). Waves in progress stop.
    public static int RemoveAll(NetConnection connection, double now)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            int total = inst.Enemies.Count;
            Remove(inst, inst.Enemies.Values.ToList(), ReasonVanished, ResultNone, now);
            inst.Encounter = null;
            inst.CurrentWave = -1;
            inst.WaveScheduled = -1;
            inst.Done = false;
            return total;
        }
    }

    // Most living enemies of this instance at once (140 until this is called). A dungeon asks for what its map places
    // (DungeonServer.DungeonUnitCap) or for the number in its "values": {"maxEnemies": 1000}.
    public static void SetMaxEnemies(NetServer server, NetConnection connection, string role, int count, double now)
    {
        lock (Game.Lock)
        {
            Instance inst = GetInstance(server, connection, role, now);
            inst.MaxEnemies = Math.Clamp(count, 1, 5000);
        }
    }

    // The player's current room: waves and commands (/spawn, /enemy) use this area.
    public static void SetDefaultArea(NetServer server, NetConnection connection, string role, Ground.Rect? area, double now)
    {
        lock (Game.Lock)
        {
            Instance inst = GetInstance(server, connection, role, now);
            inst.DefaultArea = area;
        }
    }

    // The player's plane spawned again: the estimated velocity restarts from zero (lead aim).
    public static void PlayerRespawned(NetConnection connection)
    {
        lock (Game.Lock)
        {
            if (instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) ResetSample(inst, connection);
        }
    }

    // The connection already has an enemy instance, its own or one it shares (Nexus combat: Network\NexusCombat.cs).
    public static bool HasInstance(NetConnection connection)
    {
        lock (Game.Lock)
        {
            return instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst) && inst.Members.Contains(connection);
        }
    }

    // A second (third...) player joins the instance of "primary": from now on everything of the instance goes to them too.
    // Creates the instance if the first player has not made any unit yet.
    public static void AddMember(NetServer server, NetConnection primary, NetConnection joining, string role, double now)
    {
        lock (Game.Lock)
        {
            Instance inst = GetInstance(server, primary, role, now);
            if (!inst.Members.Contains(joining)) inst.Members.Add(joining);
            instances[joining.RemoteUniqueIdentifier] = inst;
        }
    }

    // The new player gets what already exists in the instance (units, gate pieces, boss counter): the others have it.
    public static void SendStateTo(NetConnection connection, double now)
    {
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            SendSpawns(inst, inst.Enemies.Values.ToList(), now, connection);
            SendBossCountTo(inst, connection);
        }
    }

    // Program.cs reports it when the connection drops: this player's enemies are discarded.
    public static void Disconnected(NetConnection? connection, Action<string, string> log)
    {
        if (connection == null) return;
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return;
            if (!inst.Members.Contains(connection)) return;   // older connection of the same client (it already moved to another server)
            instances.Remove(connection.RemoteUniqueIdentifier);
            inst.Members.Remove(connection);
            inst.Tracks.Remove(connection.RemoteUniqueIdentifier);
            inst.Known.Remove(connection.RemoteUniqueIdentifier);
            inst.Hidden.Remove(connection.RemoteUniqueIdentifier);
            inst.Guidance.Remove(connection.RemoteUniqueIdentifier);
            if (inst.Members.Count > 0)
            {
                // Other players stay: the instance goes on with the first of them.
                if (inst.Connection == connection)
                {
                    inst.Connection = inst.Members[0];
                    inst.Peer = inst.Connection.RemoteUniqueIdentifier;
                }
                log("ENEMY", inst.Role + " a player left the instance (" + inst.Members.Count + " left)");
                return;
            }
            log("ENEMY", inst.Role + " session ended: " + inst.Kills + " enemy(ies) killed, " +
                inst.Enemies.Count + " still alive discarded");
        }
    }

}
