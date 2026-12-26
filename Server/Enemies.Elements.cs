using Lidgren.Network;

// Elemental weakness and resistance of the enemies of the server (the tables are in GameData\ElementSusceptibility.cs).
public static partial class Enemies
{
    // The multiplier for the elemental damage that a hit of this player does to the enemy "target" (a hit reports the element
    // as the game's EffectType number). 1 when the target is not an enemy of the server, or "elementalSusceptibility" is off in
    // enemies.json.
    //
    // As the client's UnitScript.GetElementSusceptibility: a unit immune to Confuse takes global.stunImmunityDamageMultiplier (4) of the
    // Confuse damage, and while an effect is on the unit its "...Secondary" table changes the weakness to the other elements (Water on a
    // unit: Lightning hurts it twice as much).
    public static float ElementMultiplier(NetConnection? connection, int target, int effect)
    {
        if (connection == null || effect == 0 || !config.ElementalSusceptibility) return 1f;

        lock (Game.Lock)
        {
            if (!instances.TryGetValue(connection.RemoteUniqueIdentifier, out Instance? inst)) return 1f;
            if (!inst.Enemies.TryGetValue(target, out Enemy? enemy)) return 1f;
            if (effect == EnemyStatus.Confuse && ImmuneTo(enemy, effect)) return EffectImmunities.StunImmunityMultiplier;
            return ElementSusceptibility.Of(enemy.Model.Name, effect) * StatusElementFactor(enemy, effect, inst.LastTick);
        }
    }
}
