// The status effects of one unit (an enemy of the server, or the record of a player's own plane): the rules of the game's own
// client code, so a unit that is slowed, burning or stunned behaves as it did on the original servers.
//
// Where the rules come from (the decompiled client):
//   ActiveEffectsList  one slot per effect (strength + time left). A new application REPLACES the slot unless the slot has more time
//                      left than the new one (then it is ignored); a strength or a time that is not above 0 is ignored.
//   UnitScript.ApplyEffect  only ONE ordinary effect at a time: while an effect is on, a different ordinary one is ignored. Shielded,
//                      Scaled, Bash and Teleporting live beside it. An immune unit (the "effectImmunities" of its unit file) never has
//                      the effect: it is not on, it paints no icon and it blocks nothing.
//   What a strength s does: Slow and Confuse take the speed to (1 - s) (full stop at 1); Confuse also stops the shooting; Jam makes each
//                      attempt to shoot fail with the chance s; Weaken takes the rate of fire to (1 - s) (the client turns the damage
//                      multiplier into shots and a rate of fire); Sicken scales the health regeneration by (1 - s) and Silence the energy
//                      regeneration; Shielded takes (1 - s) of the damage the unit receives; Burn hurts s health points per second
//                      (times the unit's weakness to fire). Blind, Scaled, Bash, Lightning, Water and Poison have no number of their own
//                      on a unit: they only paint (the first three) and block the other ordinary effects.
//
// No server code in here: Enemies.Status.cs applies the numbers. A unit with no effect has no EnemyStatus (it is made on the first one).
internal sealed class EnemyStatus
{
    // The game's EffectType numbers.
    public const int Slow = 1;
    public const int Jam = 2;
    public const int Burn = 3;
    public const int Silence = 4;
    public const int Weaken = 5;
    public const int Sicken = 6;
    public const int Confuse = 7;
    public const int Blind = 8;
    public const int Shielded = 9;
    public const int Scaled = 12;
    public const int Lightning = 13;
    public const int Water = 14;
    public const int Poison = 15;
    public const int Bash = 16;
    public const int Teleporting = 20;

    // EffectType.MaxEffects: the size of the table.
    public const int Count = 21;

    // Why an application did nothing (Applied = it took).
    public enum Result { Applied, Invalid, Immune, Blocked, Shorter }

    private struct Slot
    {
        public double Until;
        public float Amount;
    }

    private readonly Slot[] slots = new Slot[Count];

    // Bit n set: the unit is immune to the effect with number n (the unit file's "effectImmunities").
    public uint Immunities;

    // Burn: the health it took since the last Drain, who it counts for and the weakness to fire it was settled with.
    public float BurnSusceptibility = 1f;
    public long BurnOwner;
    public double LastBurnDrain;
    private double burnFrom;
    private float burnPending;

    // In the list of the instance that ticks the units that have an effect.
    public bool Listed;

    // The flag bit the client paints for each effect (UnitScript.UpdateFlags). 0 = none: Lightning, Water and Poison paint nothing.
    private static readonly uint[] FlagOf = BuildFlags();

    private static uint[] BuildFlags()
    {
        var flags = new uint[Count];
        flags[Slow] = 8;
        flags[Jam] = 16;
        flags[Burn] = 32;
        flags[Silence] = 64;
        flags[Weaken] = 128;
        flags[Sicken] = 256;
        flags[Confuse] = 512;
        flags[Blind] = 1024;
        flags[Shielded] = 2048;
        flags[Scaled] = 8192;
        flags[Bash] = 16384;
        flags[Teleporting] = 524288;
        return flags;
    }

    // The effects the game has (EffectType). 10, 11, 17, 18 and 19 are looks the client uses for other things.
    public static bool IsEffect(int effect)
    {
        return effect >= Slow && effect < Count && effect != 10 && effect != 11 && effect != 17 && effect != 18 && effect != 19;
    }

    // Shielded, Scaled, Bash and Teleporting can be on together with another effect (UnitScript.IsEffectAllowedToCoexist).
    public static bool Coexists(int effect)
    {
        return effect == Shielded || effect == Scaled || effect == Bash || effect == Teleporting;
    }

    public bool ImmuneTo(int effect)
    {
        return (uint)effect < Count && (Immunities & (1u << effect)) != 0;
    }

    // ------------------------------------------------------------------ apply

    // ApplyEffect(effect, strength, seconds). owner = who it counts for (the connection id that hit the unit; 0 = nobody).
    public Result Apply(int effect, float amount, float seconds, double now, long owner = 0)
    {
        if (!IsEffect(effect) || !(amount > 0f) || !(seconds > 0f) || !float.IsFinite(amount) || !float.IsFinite(seconds)) return Result.Invalid;
        if (ImmuneTo(effect)) return Result.Immune;

        if (!Coexists(effect))
        {
            for (int other = Slow; other < Count; other++)
            {
                if (other != effect && !Coexists(other) && Strength(other, now) > 0f) return Result.Blocked;
            }
        }

        ref Slot slot = ref slots[effect];
        if (slot.Until - now > seconds) return Result.Shorter;

        if (effect == Burn)
        {
            SettleBurn(now);
            burnFrom = now;
            BurnOwner = owner;
        }
        slot.Until = now + seconds;
        slot.Amount = amount;
        return Result.Applied;
    }

    // What a client says its own plane has (ServerReportPlayerEffect): the client already ran the rules above, so this only writes the slot.
    public bool Record(int effect, float amount, float seconds, double now)
    {
        if (!IsEffect(effect) || !(amount > 0f) || !(seconds > 0f) || !float.IsFinite(amount) || !float.IsFinite(seconds)) return false;
        slots[effect].Until = now + seconds;
        slots[effect].Amount = amount;
        return true;
    }

    // RemoveEffect(effect).
    public void Clear(int effect, double now)
    {
        if ((uint)effect >= Count) return;
        if (effect == Burn) SettleBurn(now);
        slots[effect].Until = 0;
        slots[effect].Amount = 0f;
    }

    public void ClearAll(double now)
    {
        for (int effect = Slow; effect < Count; effect++) Clear(effect, now);
    }

    // ------------------------------------------------------------------ what is on

    // Strength of an effect that is on right now (0 = off). The strength of the game: the number the weapon gave.
    public float Strength(int effect, double now)
    {
        if ((uint)effect >= Count) return 0f;
        Slot slot = slots[effect];
        return slot.Until > now ? slot.Amount : 0f;
    }

    public double UntilOf(int effect)
    {
        return (uint)effect < Count ? slots[effect].Until : 0.0;
    }

    public bool IsOn(int effect, double now)
    {
        return Strength(effect, now) > 0f;
    }

    public bool AnyOn(double now)
    {
        for (int effect = Slow; effect < Count; effect++)
        {
            if (slots[effect].Until > now && slots[effect].Amount > 0f) return true;
        }
        return false;
    }

    // The next effect that is on after this number (ascending, as the client walks its table), or 0.
    public int NextOn(int after, double now)
    {
        for (int effect = Math.Max(Slow, after + 1); effect < Count; effect++)
        {
            if (effect != 11 && effect != 12 && Strength(effect, now) > 0f) return effect;
        }
        return 0;
    }

    // The flag bits to paint (UnitScript.UpdateFlags): one per effect that is on.
    public uint FlagBits(double now)
    {
        uint bits = 0;
        for (int effect = Slow; effect < Count; effect++)
        {
            if (FlagOf[effect] != 0 && slots[effect].Until > now && slots[effect].Amount > 0f) bits |= FlagOf[effect];
        }
        return bits;
    }

    // ------------------------------------------------------------------ what it does

    private static float Unit(float value)
    {
        return value < 0f ? 0f : value > 1f ? 1f : value;
    }

    // Speed factor of Slow and Confuse (UnitScript.getUnitSpeed): 1 = free, 0 = stopped.
    public float SpeedScale(double now)
    {
        return Unit(1f - Strength(Slow, now)) * Unit(1f - Strength(Confuse, now));
    }

    // Confuse stops the shooting at any strength (the client lets a unit fire only while Confuse is 0).
    public bool CannotShoot(double now)
    {
        return Strength(Confuse, now) > 0f;
    }

    // Weaken: the rate of fire factor (the client's damage multiplier below 1 becomes a slower rate of fire).
    public float FireRateScale(double now)
    {
        return Unit(1f - Strength(Weaken, now));
    }

    // Jam: the chance that one attempt to shoot (one 50 Hz frame of the client) fails.
    public float JamChance(double now)
    {
        return Unit(Strength(Jam, now));
    }

    public bool IsBlind(double now)
    {
        return Strength(Blind, now) > 0f;
    }

    // Shielded: the part of the damage that gets through (1 = all of it, 0 = invulnerable).
    public float DamageTaken(double now)
    {
        return Unit(1f - Strength(Shielded, now));
    }

    // Sicken: the factor of the health regeneration.
    public float RegenScale(double now)
    {
        return Unit(1f - Strength(Sicken, now));
    }

    // Silence: the factor of the energy regeneration.
    public float EnergyRegenScale(double now)
    {
        return Unit(1f - Strength(Silence, now));
    }

    // ------------------------------------------------------------------ burn

    // The health the burn took until now (strength x weakness to fire x seconds), added to what was not taken yet.
    private void SettleBurn(double now)
    {
        Slot slot = slots[Burn];
        double end = Math.Min(now, slot.Until);
        if (slot.Amount > 0f && end > burnFrom) burnPending += (float)((end - burnFrom) * slot.Amount * BurnSusceptibility);
        if (end > burnFrom) burnFrom = end;
    }

    // The burn health not taken yet, for the owner to take; 0 when there is none.
    public float DrainBurn(double now)
    {
        SettleBurn(now);
        float damage = burnPending;
        burnPending = 0f;
        LastBurnDrain = now;
        return damage;
    }

    public bool HasBurnPending(double now)
    {
        return burnPending > 0f || (slots[Burn].Amount > 0f && slots[Burn].Until > burnFrom);
    }

    public bool BurnIsOn(double now)
    {
        return slots[Burn].Until > now && slots[Burn].Amount > 0f;
    }
}
