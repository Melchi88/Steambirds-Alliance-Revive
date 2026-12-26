using System.Globalization;
using System.Text;
using Lidgren.Network;

// Status effects on the enemies of the server (Slow, Jam, Burn, Silence, Weaken, Sicken, Confuse, Blind, Shielded, Scaled, Lightning, Water,
// Poison, Bash). The rules are the game's own and live in EnemyStatus.cs; this file connects them to the enemies:
//   - a hit a player reports (ServerReportBulletHit, ServerReportUnitDamage) and the chat command /effect put an effect on an enemy;
//   - the enemy's tick takes the burn health, drops what ran out and keeps the icon flags (the client paints them, Enemies.Messages.cs);
//   - the hooks below are the places where the effects act: the speed (Enemies.Ai.cs, after the unit moved), the shooting (Fire), the damage the
//     unit takes (TakeDamage), the weakness to the element (Enemies.Elements.cs) and the regeneration (StatusRegenScale).
// A unit that is immune to an effect (the "effectImmunities" of its unit file: Confuse for the bosses, the tank, the trains...) never gets it.
// Full docs: docs/enemies.md, "Status effects on enemies".
public static partial class Enemies
{
    // How often the burn health is taken (it accumulates in between, so one burning unit is not hurt twenty times a second).
    private const double BurnFlushSeconds = 0.25;

    // Limits for what a client reports (a hit is the client's word): a longer or stronger effect than the game's own weapons have is cut.
    private const float MaxEffectSeconds = 60f;
    private const float MaxEffectAmount = 100f;

    // The client rolls a Jam once per 50 Hz frame of the unit; the server ticks 20 times a second, so a tick is 2.5 of those frames.
    private const double JamFramesPerTick = 2.5;

    // The radius around the player of /effect, in tiles, when the command does not give one.
    private const float EffectCommandRadius = 40f;

    // ================================================================== a hit puts an effect on an enemy

    // Effect of a bullet hit (or a maneuver) reported by a client. Returns a short text for the log, or null when nothing happened.
    private static string? ApplyStatusFromHit(NetConnection? connection, int target, int effect, float effectAmount, float effectTime, double now,
        Action<string, string> log)
    {
        if (connection == null || effect == 0) return null;

        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return null;
            if (!inst.Enemies.TryGetValue(target, out Enemy? enemy)) return null;
            return ApplyStatus(inst, enemy, effect, effectAmount, effectTime, now, connection.RemoteUniqueIdentifier, log);
        }
    }

    // One effect on one enemy: the single way in (the hit, the chat command, the blast of a mine). owner = the connection id the damage
    // of a burn counts for. Returns a short text, or null when the unit cannot have an effect or the effect did not take.
    private static string? ApplyStatus(Instance inst, Enemy enemy, int effect, float amount, float seconds, double now, long owner,
        Action<string, string> log)
    {
        if (!EnemyStatus.IsEffect(effect) || !float.IsFinite(amount) || !float.IsFinite(seconds)) return null;
        // Only the enemies of the game: not the allies of a script, walls, chests, or a unit that is already blowing up.
        if (enemy.Team != EnemyTeam || enemy.Invulnerable || enemy.Model.Wall || enemy.Type.OpensAfterHitSeconds > 0f ||
            enemy.DiesAt >= 0 || enemy.Wreck) return null;

        if (effect == EnemyStatus.Confuse)
        {
            // The stun: three seconds when the hit gives none, never more than the host's limit, and a boss only for the boss limit.
            seconds = seconds > 0.05f ? seconds : DefaultStunSeconds;
            seconds = Math.Clamp(seconds, 0.5f, Math.Max(0.5f, MaxStunSeconds));
            if (enemy.Boss || enemy.Model.Boss) seconds = Math.Min(seconds, BossStunSeconds);
        }
        else
        {
            seconds = Math.Min(seconds, MaxEffectSeconds);
        }
        amount = Math.Min(amount, MaxEffectAmount);

        EnemyStatus status = enemy.Status ??= new EnemyStatus();
        status.Immunities = ImmunityMaskOf(enemy);
        if (effect == EnemyStatus.Burn) status.BurnSusceptibility = config.ElementalSusceptibility ? ElementSusceptibility.Of(enemy.Model.Name, effect) : 1f;

        bool wasOn = status.IsOn(effect, now);
        EnemyStatus.Result result = status.Apply(effect, amount, seconds, now, owner);
        if (result == EnemyStatus.Result.Immune) return "immune to " + CopperReader.EffectName(effect);
        if (result != EnemyStatus.Result.Applied) return null;

        if (effect == EnemyStatus.Confuse) SyncStun(enemy, status, now);
        if (!status.Listed)
        {
            status.Listed = true;
            (inst.Statused ??= new List<Enemy>()).Add(enemy);
        }
        if (!wasOn && seconds >= 0.5f)
        {
            log("ENEMY", inst.Role + " " + Describe(enemy) + ": " + CopperReader.EffectName(effect) + " " + Num(amount) + " for " + Num(seconds) + "s");
        }
        return CopperReader.EffectName(effect).ToLowerInvariant() + " " + Num(seconds) + "s";
    }

    // A Confuse at full strength stops the unit completely: the tick does not even think for it (StunUntil, Enemies.Ai.cs). A weaker one
    // slows it and stops its shooting (ScaleStatusMove, Fire).
    private static void SyncStun(Enemy enemy, EnemyStatus status, double now)
    {
        bool full = status.Strength(EnemyStatus.Confuse, now) >= 0.999f;
        enemy.StunUntil = full ? status.UntilOf(EnemyStatus.Confuse) : 0.0;
        if (full) enemy.Vel = 0f;
    }

    // ================================================================== the tick

    // Takes the burn health, drops the effects that ran out and the units that have none. Called every tick before the flags are made.
    private static void TickStatusEffects(Instance inst, double now, Action<string, string> log)
    {
        List<Enemy>? list = inst.Statused;
        if (list == null || list.Count == 0) return;

        for (int i = list.Count - 1; i >= 0; i--)
        {
            Enemy enemy = list[i];
            EnemyStatus? status = enemy.Status;
            if (status == null || !inst.Enemies.TryGetValue(enemy.ShortId, out Enemy? alive) || alive != enemy)
            {
                if (status != null) status.Listed = false;
                SwapRemove(list, i);
                continue;
            }

            if (status.HasBurnPending(now) && (now - status.LastBurnDrain >= BurnFlushSeconds || !status.BurnIsOn(now)))
            {
                float damage = status.DrainBurn(now);
                if (damage > 0f) BurnDamage(inst, enemy, status, damage, now, log);
                if (!inst.Enemies.ContainsKey(enemy.ShortId))
                {
                    status.Listed = false;
                    SwapRemove(list, i);
                    continue;
                }
            }

            if (status.AnyOn(now)) continue;

            // Nothing left: the unit is free again. The object stays for the next effect.
            status.Listed = false;
            enemy.VelScale = 1f;
            if (enemy.StunUntil > 0.0 && now >= enemy.StunUntil) enemy.StunUntil = 0.0;
            SwapRemove(list, i);
        }
    }

    private static void SwapRemove(List<Enemy> list, int index)
    {
        int last = list.Count - 1;
        list[index] = list[last];
        list.RemoveAt(last);
    }

    // The burn health goes through TakeDamage so a unit that burns to death gives its kill, its XP and its loot to the player who set it
    // on fire (or to the first player when that one left).
    private static void BurnDamage(Instance inst, Enemy enemy, EnemyStatus status, float damage, double now, Action<string, string> log)
    {
        NetConnection? credit = null;
        foreach (NetConnection member in inst.Members)
        {
            if (member.RemoteUniqueIdentifier == status.BurnOwner)
            {
                credit = member;
                break;
            }
        }
        credit ??= inst.Connection;
        if (credit != null) TakeDamage(credit, enemy.ShortId, damage, now, log);
    }

    // ================================================================== what the effects do (the hooks)

    // Slow and Confuse: the unit moved this tick as its AI wanted; only (1 - strength) of that distance counts. The speed it tells the clients
    // is scaled too (Enemy.VelScale), while the speed the AI keeps for itself is not, so the AI does not brake twice.
    // A jump of more than a few tiles in one tick is a teleport or a dash start of the AI and is left alone.
    private static void ScaleStatusMove(Enemy enemy, float wasX, float wasY, double now)
    {
        EnemyStatus status = enemy.Status!;
        float scale = status.Listed ? status.SpeedScale(now) : 1f;
        // A piece glued to its leader goes where the formation puts it (UpdateFormations): only the leader's speed counts.
        if (enemy.Formation != null && enemy.PartIndex >= 0 && !LeftFormationPlace(enemy)) scale = 1f;
        if (scale >= 0.999f)
        {
            enemy.VelScale = 1f;
            return;
        }
        float dx = enemy.X - wasX;
        float dy = enemy.Y - wasY;
        if (dx * dx + dy * dy <= 144f)
        {
            enemy.X = wasX + dx * scale;
            enemy.Y = wasY + dy * scale;
        }
        enemy.VelScale = scale;
    }

    // Confuse: no shots at any strength.
    private static bool StatusCannotShoot(Enemy enemy, double now)
    {
        return enemy.Status != null && enemy.Status.CannotShoot(now);
    }

    // Weaken: the factor of the rate of fire.
    private static float StatusFireRate(Enemy enemy, double now)
    {
        return enemy.Status == null ? 1f : enemy.Status.FireRateScale(now);
    }

    // Jam: this attempt to shoot fails.
    private static bool StatusJams(Enemy enemy, double now)
    {
        EnemyStatus? status = enemy.Status;
        if (status == null) return false;
        float chance = status.JamChance(now);
        return chance > 0f && rng.NextDouble() < Math.Pow(chance, JamFramesPerTick);
    }

    // Blind (a reconstruction: the client only paints it): the unit does not see its target, so it does not aim at a pilot.
    private static bool StatusBlind(Enemy enemy, double now)
    {
        return enemy.Status != null && enemy.Status.IsBlind(now);
    }

    // Shielded: the part of the damage that gets through (1 = all of it).
    private static float StatusDamageTaken(Enemy enemy, double now)
    {
        return enemy.Status == null ? 1f : enemy.Status.DamageTaken(now);
    }

    // Sicken: the factor of the health regeneration. The code that regenerates a unit multiplies its health per second by this.
    private static float StatusRegenScale(Enemy enemy, double now)
    {
        return enemy.Status == null ? 1f : enemy.Status.RegenScale(now);
    }

    // The icon bits of the effects that are on (UnitScript.UpdateFlags), added to the unit's flags (Enemies.Messages.cs).
    private static uint StatusFlagBits(Enemy enemy, double now)
    {
        return enemy.Status == null ? 0u : enemy.Status.FlagBits(now);
    }

    // The weakness to an element while an effect is on (UnitScript.GetElementSusceptibility): Water on a unit makes Lightning hurt twice as much,
    // a burning unit takes double Water and half Lightning, and so on (the "...Secondary" tables of namedSusceptibilities).
    private static float StatusElementFactor(Enemy enemy, int element, double now)
    {
        EnemyStatus? status = enemy.Status;
        if (status == null) return 1f;
        for (int active = status.NextOn(0, now); active != 0; active = status.NextOn(active, now))
        {
            if (ElementSusceptibility.TrySecondary(active, element, out float factor)) return factor;
        }
        return 1f;
    }

    // ================================================================== /effect

    // The strength and the seconds the game's own weapons use most, when the command does not give them.
    private static void EffectDefaults(int effect, out float amount, out float seconds)
    {
        seconds = 5f;
        switch (effect)
        {
            case EnemyStatus.Slow: amount = 0.5f; break;
            case EnemyStatus.Burn: amount = 3f; break;
            case EnemyStatus.Confuse: amount = 1f; seconds = 3f; break;
            case EnemyStatus.Silence: amount = 0.2f; break;
            case EnemyStatus.Blind: amount = 1f; break;
            case EnemyStatus.Shielded: amount = 0.5f; break;
            case EnemyStatus.Scaled: amount = 1f; break;
            case EnemyStatus.Lightning:
            case EnemyStatus.Water:
            case EnemyStatus.Poison: amount = 0.3f; seconds = 3f; break;
            default: amount = 0.5f; break;   // Jam, Weaken, Sicken, Bash
        }
    }

    // /effect NAME [amount] [seconds] [radius]: puts a status effect on the enemies near you, to see what it does.
    // /effect clear [radius] takes them off; /effect list tells what the enemies near you have.
    private static void StatusCommand(Instance inst, NetConnection connection, List<string> pieces, double now, Action<string, string> log)
    {
        if (pieces.Count < 2 || string.IsNullOrWhiteSpace(pieces[1]))
        {
            Reply(inst, "Use /effect NAME [amount] [seconds] [radius]: slow, jam, burn, silence, weaken, sicken, confuse (stun), blind, shielded, scaled, " +
                "lightning, water, poison, bash, or a preset of the game (" + string.Join(", ", NamedEffects.PresetNames().Take(10)) + "). " +
                "/effect clear [radius] takes them off, /effect list tells what the enemies near you have. Radius in tiles (default " +
                Num(EffectCommandRadius) + ").");
            return;
        }

        string word = pieces[1].Trim();
        float x = inst.PlayerX;
        float y = inst.PlayerY;
        if (inst.Tracks.TryGetValue(connection.RemoteUniqueIdentifier, out PlayerTrack? track) && track.Has)
        {
            x = track.X;
            y = track.Y;
        }

        bool clear = word.Equals("clear", StringComparison.OrdinalIgnoreCase) || word.Equals("off", StringComparison.OrdinalIgnoreCase);
        bool list = word.Equals("list", StringComparison.OrdinalIgnoreCase);
        int effect = 0;
        float amount = 0f;
        float seconds = 0f;
        int at = 2;
        if (!clear && !list)
        {
            if (NamedEffects.TryGet(word, out NamedEffects.Preset preset))
            {
                effect = preset.Effect;
                amount = preset.Amount;
                seconds = preset.Seconds;
            }
            else
            {
                effect = NamedEffects.NumberOf(word);
                if (effect == 0)
                {
                    Reply(inst, "'" + word + "' is not a status effect. Try /effect (no words) to see the names.");
                    return;
                }
                EffectDefaults(effect, out amount, out seconds);
            }
            if (pieces.Count > at && TryNumber(pieces[at], out float givenAmount)) { amount = givenAmount; at++; }
            if (pieces.Count > at && TryNumber(pieces[at], out float givenSeconds)) { seconds = givenSeconds; at++; }
        }

        float radius = EffectCommandRadius;
        if (pieces.Count > at && TryNumber(pieces[at], out float givenRadius)) radius = Math.Clamp(givenRadius, 1f, 400f);

        int touched = 0;
        int refused = 0;
        var text = new StringBuilder();
        foreach (Enemy enemy in inst.Enemies.Values.ToList())
        {
            if (enemy.Team != EnemyTeam || Distance(enemy.X, enemy.Y, x, y) > radius + Math.Max(0f, enemy.Model.Radius)) continue;

            if (list)
            {
                if (enemy.Status == null || !enemy.Status.AnyOn(now)) continue;
                if (touched++ < 8) text.Append(touched > 1 ? "; " : "").Append(Describe(enemy)).Append(": ").Append(StatusText(enemy.Status, now));
                continue;
            }
            if (clear)
            {
                if (enemy.Status == null || !enemy.Status.AnyOn(now)) continue;
                enemy.Status.ClearAll(now);
                enemy.StunUntil = 0.0;
                touched++;
                continue;
            }

            string? done = ApplyStatus(inst, enemy, effect, amount, seconds, now, connection.RemoteUniqueIdentifier, log);
            if (done == null || done.StartsWith("immune", StringComparison.Ordinal)) refused++;
            else touched++;
        }

        if (list) Reply(inst, touched == 0 ? "No enemy within " + Num(radius) + " tiles has an effect." : touched + " enemy(ies) with an effect: " + text);
        else if (clear) Reply(inst, "Cleared the effects of " + touched + " enemy(ies) within " + Num(radius) + " tiles.");
        else
            Reply(inst, CopperReader.EffectName(effect) + " (strength " + Num(amount) + ", " + Num(seconds) + " s) on " + touched + " enemy(ies) within " +
                Num(radius) + " tiles" + (refused > 0 ? "; " + refused + " immune or not able to have it" : "") + ".");
    }

    private static bool TryNumber(string text, out float value)
    {
        return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
    }

    // "burn 3 (2.1s), slow 0.5 (4s)" for /effect list.
    private static string StatusText(EnemyStatus status, double now)
    {
        var text = new StringBuilder();
        for (int effect = status.NextOn(0, now); effect != 0; effect = status.NextOn(effect, now))
        {
            if (text.Length > 0) text.Append(", ");
            text.Append(CopperReader.EffectName(effect).ToLowerInvariant()).Append(' ').Append(Num(status.Strength(effect, now))).Append(" (")
                .Append(Num((float)(status.UntilOf(effect) - now))).Append("s)");
        }
        return text.ToString();
    }
}
