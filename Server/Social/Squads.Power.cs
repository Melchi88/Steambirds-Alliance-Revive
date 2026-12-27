using Lidgren.Network;

// Squads, part 3: the power levels, ClientSquadSetPowerLevel (13505). What the client does with it (GameClient.RecalcPowerCurveMods): for
// the damage it gets (min, max, quest) of the squad, its own power ("self") and the strongest pilot (the "top player"):
//   self at or below quest and below max  -> its damage is multiplied by 1 + graph(max - self), the game's damagePowerCurveDiffToInc;
//   self above quest -> multiplied by graph(self - quest), damagePowerCurveDiffToNerf (under 1). The client only does this with its
//   shouldNerfByTier switch, off in this build, so the server applies it itself (Squads.Nerf.cs);
// and for the armor (maxHitPoints) by 1 + graph(max - self) (armorPowerCurveDiffToInc; the client has no armor nerf). All of it only while
// the top player's plane is within powerCurveMaxDistanceToTop (1000) units of this one.
// The original server's numbers for "max" and "quest" are not in the client (the game's config has shouldCapBoostByTier, powerCurveBuffTierBump
// and powerCurveNerfTierBump for them), so they are rebuilt as the host asks in social.json:
//   max   = the power of the strongest pilot of the squad within squadPowerMaxDistance of this one, and, with squadPowerCapByTier,
//           no more than the power a plane of the place's tier is meant to have (the "squad" config's totalTierRange0Based at the tier of
//           the dungeon, or of the biome in the open world, plus squadPowerBuffTierBump);
//   quest = with squadPowerNerfByTier, that same power at the tier plus squadPowerNerfTierBump; without it 100, so nobody is nerfed.
// A pilot with no squadmate near gets the neutral numbers (nothing lifted, nothing lowered) unless squadPowerSolo is on.
public static partial class Squads
{
    // The power messages of the squads that were looked at: one per pilot, only when it differs from what the client has.
    private static void SendPower(List<Squad> squads, Dictionary<Member, Info> infos, Action<string, string> log)
    {
        foreach (Squad squad in squads)
        {
            foreach (Member receiver in squad.Members.ToList())
            {
                if (!infos.TryGetValue(receiver, out Info? me)) continue;       // came in after the look: the next one
                Power? power = PowerFor(squad, me, infos);
                // The lowering of a stronger pilot (Squads.Nerf.cs). A pilot with no plane in the air keeps what they had.
                if (power != null) ApplyNerf(receiver, SquadRules.NerfFactor(power.DamageSelf, power.DamageQuest), log);
                else if (!SquadRules.PowerOn) ApplyNerf(receiver, 1f, log);
                string key = power == null ? "" : power.Key;
                if (key == receiver.PowerKey && !receiver.PowerDirty) continue;
                receiver.PowerDirty = false;
                if (key == "" && receiver.PowerKey == "") continue;             // the client has none and wants none
                receiver.PowerKey = key;
                Power sent = power ?? PowerNeutral(me);
                Send(receiver, m =>
                {
                    m.Write(MsgClientSquadSetPowerLevel);
                    m.Write(squad.Id);
                    InventoryWire.WriteVector3(m, sent.DamageMin, sent.DamageMax, sent.DamageQuest);
                    m.Write(sent.DamageSelf);
                    InventoryWire.WriteVector3(m, sent.ArmorMin, sent.ArmorMax, sent.ArmorQuest);
                    m.Write(sent.ArmorSelf);
                    InventoryWire.WriteGeneralId(m, sent.TopAccount);
                    m.Write(sent.TopShortId);
                });
            }
        }
    }

    private sealed class Power
    {
        public float DamageMin, DamageMax, DamageQuest, DamageSelf;
        public float ArmorMin, ArmorMax, ArmorQuest, ArmorSelf;
        public byte[] TopAccount = new byte[16];
        public int TopShortId;
        public string Key = "";
    }

    // null = the pilot gets nothing (the host turned the power levels off, or the plane is not flying); a neutral Power is a real message.
    private static Power? PowerFor(Squad squad, Info me, Dictionary<Member, Info> infos)
    {
        if (!SquadRules.PowerOn || !me.HasPower) return null;

        float maxDistance = SquadRules.MaxDistance;
        float limit2 = maxDistance * maxDistance;
        var group = new List<Info> { me };
        foreach (Member other in squad.Members)
        {
            if (other == me.Member || !infos.TryGetValue(other, out Info? o) || !o.HasPower || !o.HasPos) continue;
            float dx = o.X - me.X, dy = o.Y - me.Y;
            if (dx * dx + dy * dy <= limit2) group.Add(o);
        }
        if (group.Count == 1 && !SquadRules.PowerSolo) return PowerNeutral(me);

        // The strongest pilot (damage and armor together; the XP breaks a tie) is "the top player" of both halves.
        Info top = group.OrderByDescending(i => i.Damage + i.Armor).ThenByDescending(i => i.Xp).First();
        var power = new Power
        {
            DamageMin = group.Min(i => i.Damage), DamageMax = top.Damage, DamageQuest = 100f, DamageSelf = me.Damage,
            ArmorMin = group.Min(i => i.Armor), ArmorMax = top.Armor, ArmorQuest = 100f, ArmorSelf = me.Armor,
            TopAccount = top.Member.Account, TopShortId = top.ShortId
        };

        int lift = me.Tier + SquadRules.BuffBump;
        int nerf = me.Tier + SquadRules.NerfBump;
        if (SquadRules.CapByTier)
        {
            power.DamageMax = Math.Min(power.DamageMax, SquadPowerCurve.Damage.TierPower(lift));
            power.ArmorMax = Math.Min(power.ArmorMax, SquadPowerCurve.Armor.TierPower(lift));
        }
        if (SquadRules.NerfByTier) power.DamageQuest = SquadPowerCurve.Damage.TierPower(nerf);
        if (!SquadRules.PowerDamage)
        {
            power.DamageMin = power.DamageMax = power.DamageSelf;
            power.DamageQuest = 100f;
        }
        if (!SquadRules.PowerArmor) power.ArmorMin = power.ArmorMax = power.ArmorSelf;
        power.Key = KeyOf(squad, power);
        return power;
    }

    // Nothing lifted, nothing lowered: every number is the pilot's own.
    private static Power PowerNeutral(Info me)
    {
        var power = new Power
        {
            DamageMin = me.Damage, DamageMax = me.Damage, DamageQuest = 100f, DamageSelf = me.Damage,
            ArmorMin = me.Armor, ArmorMax = me.Armor, ArmorQuest = 100f, ArmorSelf = me.Armor,
            TopAccount = me.Member.Account, TopShortId = me.ShortId
        };
        power.Key = "neutral";
        return power;
    }

    private static string KeyOf(Squad squad, Power p) => string.Join("|", squad.Id,
        SquadPower.Num(p.DamageMin), SquadPower.Num(p.DamageMax), SquadPower.Num(p.DamageQuest), SquadPower.Num(p.DamageSelf),
        SquadPower.Num(p.ArmorMin), SquadPower.Num(p.ArmorMax), SquadPower.Num(p.ArmorSelf), Convert.ToHexString(p.TopAccount), p.TopShortId);
}
