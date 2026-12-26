using Lidgren.Network;
using SteambirdsAi;

// The combat vocabulary of the AI files, server side (docs\enemy-ai.md, "Combat vocabulary of the original scripts"): the share of the damage
// a state lets through, the damage count the damage conditions read, and what a state does to the unit and the room when it starts: health set
// or hurt, a gun fired at once, a sound, a buff for the players near. The rules (conditions, compile, the output of a tick) are in
// Shared\EnemyAi\AiRuntime.Combat.cs and AiLibrary.Combat.cs, so the launcher's simulator runs the same ones.
public static partial class Enemies
{
    // The share of the damage the unit takes now: what its state says (1 = all of it, 0 = none). The crowd ladder is not in it: it comes
    // from the host's settings, the AI file or the unit's role (ResistanceShare, Enemies.Resistance.cs).
    private static float DamageShare(Enemy enemy) => enemy.Ai?.Out.StateDamageTaken ?? 1f;

    // A hit took this many points of health: the damage conditions of the unit's AI count it. Free for an AI that has none.
    private static void NoteHit(Enemy enemy, float points, double now) => enemy.Ai?.RecordDamage(points, enemy.MaxHp, now);

    // What a state does when it starts, beyond what the AI itself tracks (the callers loop over every state a tick entered).
    // A hurt that takes all the health blows the unit up like selfDestruct (no XP, no loot): o.Explode is read by UpdateInstance right after.
    private static void ApplyCombatEntry(Instance inst, Enemy enemy, AiCompiledState entered, AiOutput o, double now, Action<string, string>? log)
    {
        if (enemy.MaxHp > 0f && (entered.SetHealth >= 0f || entered.AdjustHealth != 0f))
        {
            if (entered.SetHealth >= 0f) enemy.Health = enemy.MaxHp * entered.SetHealth;
            if (entered.AdjustHealth != 0f)
            {
                if (entered.AdjustHealth > 0f) enemy.LastHealedAt = now;
                enemy.Health = Math.Min(enemy.MaxHp, enemy.Health + enemy.MaxHp * entered.AdjustHealth);
            }
            enemy.HealthChanged = true;
            if (enemy.Health <= 0f)
            {
                enemy.Health = 0f;
                o.Explode = true;
                log?.Invoke("ENEMY", inst.Role + " " + Describe(enemy) + " lost all its health to its own AI (" + entered.Id + "): blows up");
            }
        }
        if (entered.FireNow.Length > 0) FireGunsNow(inst, enemy, entered.FireNow, now);
        if (entered.Sound.Length > 0)
            foreach (NetConnection member in inst.Members.ToList()) Sounds.Play(inst.Server, member, entered.Sound);
        if (entered.GiveBuffs.Length > 0) GiveBuffsNear(inst, enemy, entered.GiveBuffs, log);
    }

    // The mounts a state fires at once when it starts, whatever their cooldown and the guns the state fires: one shot each, aimed the way a
    // death gun is (at the player when the arc of the mount lets it, else along the mount).
    private static void FireGunsNow(Instance inst, Enemy enemy, int[] mounts, double now)
    {
        foreach (GunState gun in enemy.Guns)
        {
            if (Array.IndexOf(mounts, gun.Model.Index) < 0) continue;
            GameGun m = gun.Model;
            bool canAim = inst.HasPlayer && inst.PlayerAlive;
            float relative = canAim ? AngleDifference(enemy.Rot, Heading(enemy.X, enemy.Y, inst.PlayerX, inst.PlayerY)) : m.Angle;
            if (!AimGun(gun, enemy.Type.FreeAim, relative, now, out float rotation, 1)) rotation = m.Angle;
            SendShot(inst, enemy, m, rotation, now);
        }
    }

    // A buff of the game for every live player within the radius of the unit (0 = every live player of the room). A player who has it
    // already is not given it again.
    private static void GiveBuffsNear(Instance inst, Enemy enemy, AiBuffGift[] gifts, Action<string, string>? log)
    {
        foreach (NetConnection member in inst.Members.ToList())
        {
            if (!inst.Tracks.TryGetValue(member.RemoteUniqueIdentifier, out PlayerTrack? track) || !track.Has || !track.Alive) continue;
            float distance = Distance(enemy.X, enemy.Y, track.X, track.Y);
            foreach (AiBuffGift gift in gifts)
            {
                if (gift.Radius > 0f && distance > gift.Radius) continue;
                string answer = PilotExtras.AddBuff(inst.Server, member, inst.Role.Trim('[', ']'), gift.Buff, null, true);
                log?.Invoke("ENEMY", inst.Role + " " + Describe(enemy) + " gives the buff " + gift.Buff + ": " + answer);
            }
        }
    }
}
