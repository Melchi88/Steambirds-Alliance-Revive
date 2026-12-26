using System.Globalization;
using SteambirdsShared;

namespace SteambirdsAi;

// The combat vocabulary of the AI files in the simulator (the same rules as the server: Server\Enemies.Combat.cs): what a state does when it
// starts, beyond what AiRuntime tracks. Health set or hurt, a gun fired at once, a sound and a buff for the player are done or told in the log.
public sealed partial class AiSimUnit
{
    private static string Pct(float fraction) => (fraction * 100f).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    // A hurt that takes all the health blows the unit up like selfDestruct (no XP, no loot): o.Explode is read right after.
    private void ApplyCombatEntry(AiCompiledState entered, AiOutput o)
    {
        if (MaxHealth > 0f && (entered.SetHealth >= 0f || entered.AdjustHealth != 0f))
        {
            if (entered.SetHealth >= 0f)
            {
                Health = MaxHealth * entered.SetHealth;
                Log(Msg.F("its health is set to {0}", Pct(entered.SetHealth)));
            }
            if (entered.AdjustHealth != 0f)
            {
                if (entered.AdjustHealth > 0f) lastHealedAt = world.Time;
                Health = Math.Min(MaxHealth, Health + MaxHealth * entered.AdjustHealth);
                Log(entered.AdjustHealth > 0f ? Msg.F("gains {0} of its health", Pct(Math.Abs(entered.AdjustHealth))) : Msg.F("loses {0} of its health", Pct(Math.Abs(entered.AdjustHealth))));
            }
            if (Health <= 0f)
            {
                Health = 0f;
                o.Explode = true;
                Log(Msg.T("lost all its health to its own AI: blows up"));
            }
        }
        if (entered.FireNow.Length > 0) FireGunsNow(entered.FireNow);
        if (entered.Sound.Length > 0) Log(Msg.F("sound: {0}", entered.Sound));
        foreach (AiBuffGift gift in entered.GiveBuffs)
        {
            bool near = gift.Radius <= 0f || (world.PlayerAlive && AiMath.Distance(X, Y, world.PlayerX, world.PlayerY) <= gift.Radius);
            if (near && world.PlayerAlive) world.PlayerBuffs.Add(gift.Buff);
            Log(near ? Msg.F("gives the player the buff {0}", gift.Buff) : Msg.F("the player is too far for the buff {0}", gift.Buff));
        }
    }

    // The mounts a state fires at once when it starts, one shot each, aimed the way a death gun is.
    private void FireGunsNow(int[] mounts)
    {
        double now = world.Time;
        foreach (SimGun gun in guns)
        {
            AiGunStats m = gun.Model;
            if (Array.IndexOf(mounts, m.Index) < 0) continue;
            bool canAim = world.PlayerAlive && world.PlayerVisible;
            float relative = canAim ? AiMath.AngleDifference(Rot, AiMath.Heading(X, Y, world.PlayerX, world.PlayerY)) : m.Angle;
            if (!AiGunAim.TryAim(m.Mode, m.Angle, m.Arc, 1, gun.Ammo, ref gun.Turn, ref gun.Reverse, Tuning.FreeAim, relative, now,
                    out float rotation, AiGunAim.IsAnyDirection(m.Mode, m.Arc, m.Name), m.Pattern, m.Multi)) rotation = m.Angle;
            Shoot(m, rotation);
            ShotsFired++;
            Log(Msg.F("fires gun {0} at once", m.Index));
        }
    }
}
