using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lidgren.Network;

// Enemies: damage taken by units (a hit, an area).
public static partial class Enemies
{
    // Game calls it on receiving ServerReportBulletHit or ServerReportUnitDamage.
    // Returns null if the target is not a server enemy; otherwise, a short text for the hit's log.
    public static string? TakeDamage(NetConnection? connection, int target, float damage, double now, Action<string, string> log)
    {
        if (connection == null) return null;

        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return null;
            if (!inst.Enemies.TryGetValue(target, out Enemy? enemy)) return null;

            if (!float.IsFinite(damage) || damage <= 0f) return "enemy " + Describe(enemy) + " no damage";

            // A shot at someone who was waiting: the whole group wakes up.
            if (enemy.Asleep) WakeGroupInternal(inst, enemy, now);
            // A shot at a unit frozen far from the pilots wakes its family and keeps it awake a while (Enemies.Freeze.cs).
            WakeFamilyOnHit(inst, enemy, now);

            // Chest: the first hit starts opening it; health does not change (UpdateInstance opens it at the right time).
            // A chest whose AI keeps a shield up (the game's own treasures: shielded until a pilot is near) takes the hit for nothing.
            if (enemy.Type.OpensAfterHitSeconds > 0f)
            {
                if (now < enemy.ShieldUntil) return "chest " + Describe(enemy) + " with a shield";
                if (enemy.HitAt < 0)
                {
                    enemy.HitAt = now;
                    log("ENEMY", inst.Role + " " + Describe(enemy) + " hit: opens in " + Num(enemy.Type.OpensAfterHitSeconds) + "s");
                }
                return "chest " + Describe(enemy) + " opening";
            }

            if (enemy.Invulnerable) return "enemy " + Describe(enemy) + " invulnerable";
            if (now < enemy.ShieldUntil) return "enemy " + Describe(enemy) + " with a shield";
            if (Untouchable(enemy, now)) return "enemy " + Describe(enemy) + " in its spawn protection";
            // Shielded (a status effect): only the part of the damage the shield lets through.
            if (enemy.Status != null)
            {
                float taken = StatusDamageTaken(enemy, now);
                if (taken <= 0f) return "enemy " + Describe(enemy) + " with a shield";
                damage *= taken;
            }
            // The share of the damage the AI state lets through (AiStateFile.DamageTaken): none at all ends the hit here.
            damage *= DamageShare(enemy);
            // Crowd resistance: the more pilots near it, the less of each hit (Settings > Units; Enemies.Resistance.cs).
            damage *= ResistanceShare(inst, enemy, now);
            if (damage <= 0f) return "enemy " + Describe(enemy) + " takes no damage in its state";
            // Difficulty scaling (Enemies.Difficulty.cs): more pilots near it, less of each hit gets through. 1 when it is off.
            damage *= DifficultyDamageShare(inst, enemy, now);

            // Only the health that was really left counts (the last shot does not get credit for overkill).
            float dealt = Math.Min(damage, Math.Max(0f, enemy.Health));
            long attacker = connection.RemoteUniqueIdentifier;
            enemy.DamageBy[attacker] = (enemy.DamageBy.TryGetValue(attacker, out float before) ? before : 0f) + dealt;

            enemy.Health -= damage;
            enemy.LastDamagedAt = now;
            enemy.HealthChanged = true;
            NoteHit(enemy, dealt, now);

            if (enemy.Health <= 0f && GoDown(enemy, now))
            {
                log("ENEMY", inst.Role + " " + Describe(enemy) + " shot down: goes to its downed state instead of dying");
                return "enemy " + Describe(enemy) + " shot down, its AI keeps it";
            }

            if (enemy.Health <= 0f)
            {
                enemy.Health = 0f;
                if (enemy.Team == EnemyTeam && enemy.IsCountable) inst.Kills++;
                if (!string.IsNullOrWhiteSpace(enemy.Type.DeathUnit)) LeaveWreck(inst, enemy, now, log);
                Remove(inst, new List<Enemy> { enemy }, ReasonDestroyedByDamage, ResultDamage, now);
                log("ENEMY", inst.Role + " " + Describe(enemy) + " destroyed at (" + Num(enemy.X) + ", " + Num(enemy.Y) +
                    ") after " + enemy.Shots + " shot(s) | kills: " + inst.Kills +
                    ", left " + inst.Enemies.Count);
                if (enemy.Boss)
                {
                    Warn(inst, enemy.Type.Name + " was defeated!");
                    foreach (NetConnection member in inst.Members.ToList()) ScreenEffects.BossDeathShake(inst.Server, member);
                }
                // Progression (Progression/PilotProgression.Kills.cs): plane XP, "on kill" skills and the after-fight text
                // of the bosses. Only real enemies (the AI's team); script allies give no XP.
                // With several players in the instance, every one of them gets the XP and their own loot bags.
                if (enemy.Team == EnemyTeam)
                {
                    // Open world: the kill may drop a dungeon carrier (World/WorldServer.CarrierDrops.cs), once per enemy.
                    if (inst.Role.Trim('[', ']') == WorldServer.Role)
                        WorldServer.EnemyKilled(connection, enemy.X, enemy.Y, enemy.Boss || enemy.Model.Boss, enemy.Model.Wall,
                            enemy.Summoner != null, now, log);
                    float totalDamage = enemy.DamageBy.Values.Sum();
                    foreach (NetConnection member in inst.Members.ToList())
                    {
                        // This player's share of the damage taken by the enemy (the killer gets all of it if nothing was recorded).
                        float share = totalDamage > 0f
                            ? (enemy.DamageBy.TryGetValue(member.RemoteUniqueIdentifier, out float mine) ? mine : 0f) / totalDamage
                            : (member == connection ? 1f : 0f);
                        bool lootAllowed = PilotProgression.EnemyKilled(inst.Server, member, inst.Role.Trim('[', ']'), enemy.Model.Name, enemy.Model.Hash,
                            enemy.Model.Tier, enemy.Model.MaxHp, enemy.Boss || enemy.Model.Boss, enemy.ShortId, enemy.X, enemy.Y, share, now);
                        // Loot (Items/LootDrops.cs and the loot_tables folder): bags where the enemy fell.
                        // A boss only drops loot for players who did at least the minimum share of the damage.
                        if (lootAllowed)
                        {
                            LootDrops.EnemyKilled(inst.Server, member, inst.Role.Trim('[', ']'), enemy.Model.Name, enemy.Model.Tier,
                                enemy.IsBoss, enemy.X, enemy.Y, now, log, enemy.IsBossMinion);
                            // Pub quests (Quests/QuestHandler.cs): kill goals and the items of collect goals.
                            QuestHandler.EnemyKilled(inst.Server, member, enemy.Model.Name, enemy.X, enemy.Y, now, inst.Members);
                        }
                    }
                }
                // Formation links (a train's tip taking the rest with it, a shield dropping) run on the next tick: UpdateFormations.
                return "enemy " + Describe(enemy) + " DESTROYED";
            }

            return "enemy " + Describe(enemy) + " health " + Num(enemy.Health) + "/" + Num(enemy.MaxHp);
        }
    }

    // Area damage of a skill cloud (Skills/CloudDamage.cs): every enemy of the instance of this player whose body touches
    // the circle loses "damage" health. Returns how many enemies were hit. The kill, XP and loot go through TakeDamage.
    // beforeHit(enemy id, x, y, dies) comes before the damage of each enemy that takes it (not the shielded ones).
    public static int DamageArea(NetConnection? connection, float x, float y, float radius, float damage, double now,
        Action<string, string> log, Action<int, float, float, bool>? beforeHit = null)
    {
        if (connection == null || damage <= 0f) return 0;

        List<(int Id, float X, float Y, bool Takes, bool Dies)> targets;
        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 0;
            targets = new List<(int, float, float, bool, bool)>();
            foreach (Enemy enemy in inst.Enemies.Values)
            {
                if (enemy.Team != EnemyTeam || enemy.Invulnerable || enemy.Type.OpensAfterHitSeconds > 0f) continue;   // chests do not open by poison
                float dx = enemy.X - x;
                float dy = enemy.Y - y;
                float reach = radius + Math.Max(0f, enemy.Model.Radius);
                if (dx * dx + dy * dy <= reach * reach) targets.Add((enemy.ShortId, enemy.X, enemy.Y,
                    now >= enemy.ShieldUntil && !Untouchable(enemy, now) && StatusDamageTaken(enemy, now) > 0f && DamageShare(enemy) > 0f, enemy.Health <= damage));
            }
        }

        int hit = 0;
        foreach (var target in targets)
        {
            if (target.Takes) beforeHit?.Invoke(target.Id, target.X, target.Y, target.Dies);
            if (TakeDamage(connection, target.Id, damage, now, log) != null) hit++;
        }
        return hit;
    }
}
