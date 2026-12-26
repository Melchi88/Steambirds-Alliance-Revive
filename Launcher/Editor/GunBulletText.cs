using System.Globalization;
using SteambirdsAi;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.Editor;

// What each bullet of a gun mount is and does, in plain words, from the game's own config (GunBulletRules): the lines of the weapon panel
// (GunMountList), the element tag of a mount's name and the "Shots" row of the unit strip of the Enemy AI tab. The client builds every bullet
// itself, so these are what the game does with the shots of the unit; the simulator draws them the same way.
internal static class GunBulletText
{
    // The same way the rest of the weapon panel writes its numbers.
    private static string Num(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Signed(double value) => (value >= 0 ? "+" : "") + Num(value);

    // The effect a mount puts on what it hits ("Burn", "Slow", "Lightning"...), or "" when it has none or the config was not read.
    public static string Effect(AiGunStats gun) => gun.Pattern?.Bullet is { HasEffect: true } bullet ? bullet.Effect : "";

    // The effects of the shots of a unit, each with how many of its mounts carry it, strongest count first ("Burn x2, Slow").
    public static string EffectsOf(IEnumerable<AiGunStats> guns)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (AiGunStats gun in guns)
        {
            string effect = Effect(gun);
            if (effect.Length > 0) counts[effect] = counts.GetValueOrDefault(effect) + 1;
        }
        return string.Join(", ", counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Value > 1 ? pair.Key + " x" + pair.Value : pair.Key));
    }

    // The tip of the "shots" row of the unit strip: each mount that carries an effect, with its numbers.
    public static string EffectsHelp(IEnumerable<AiGunStats> guns)
    {
        var text = new System.Text.StringBuilder();
        text.Append(L.T("The effects the shots of this unit put on what they hit (from the game's config). Pick the mounts of one element in a state's Weapons."));
        foreach (AiGunStats gun in guns)
        {
            if (gun.Pattern?.Bullet is not { HasEffect: true } bullet) continue;
            text.AppendLine().Append("#").Append(gun.Index).Append(' ').Append(gun.Name.Length > 0 ? gun.Name : "gun" + gun.Index).Append(": ")
                .Append(bullet.EffectDamage > 0f
                    ? L.F("{0} - strength {1}, for {2} s, plus {3} elemental damage", bullet.Effect, Num(bullet.EffectAmount), Num(bullet.EffectTime), Num(bullet.EffectDamage))
                    : L.F("{0} - strength {1}, for {2} s", bullet.Effect, Num(bullet.EffectAmount), Num(bullet.EffectTime)));
        }
        return text.ToString();
    }

    // One line per thing the mount's bullets do that a plain bullet does not. Nothing for a plain gun.
    public static IEnumerable<string> Lines(AiGunStats gun)
    {
        GunBulletRules? bullet = gun.Pattern?.Bullet;
        if (bullet == null)
        {
            // An older export has only the turn.
            if (Math.Abs(gun.BulletTurn) > 0.01f) yield return TurnLine(gun.BulletTurn);
            yield break;
        }

        if (bullet.HasEffect)
            yield return bullet.EffectDamage > 0f
                ? L.F("Effect on hit: {0} - strength {1}, for {2} s, plus {3} elemental damage.", bullet.Effect, Num(bullet.EffectAmount), Num(bullet.EffectTime), Num(bullet.EffectDamage))
                : L.F("Effect on hit: {0} - strength {1}, for {2} s.", bullet.Effect, Num(bullet.EffectAmount), Num(bullet.EffectTime));
        if (bullet.Jitter != 0f)
            yield return L.F("Scatter: each bullet strays up to {0} degrees from where it was aimed, at random (the game's client rolls it with a seed the server sends).", Num(Math.Abs(bullet.Jitter)));
        if (gun.Multi > 1 && bullet.MultiSpeed != 0f && bullet.MultiLifetime != 0f)
            yield return L.F("Each bullet of a shot changes speed by {0} and life by {1} s from the one before it (the first has the numbers above).", Signed(bullet.MultiSpeed), Signed(bullet.MultiLifetime));
        else if (gun.Multi > 1 && bullet.MultiSpeed != 0f)
            yield return L.F("Each bullet of a shot changes speed by {0} from the one before it (the first has the numbers above).", Signed(bullet.MultiSpeed));
        else if (gun.Multi > 1 && bullet.MultiLifetime != 0f)
            yield return L.F("Each bullet of a shot changes its life by {0} s from the one before it (the first has the numbers above).", Signed(bullet.MultiLifetime));
        if (bullet.Turn != 0f) yield return TurnLine(bullet.Turn);
        if (bullet.Piercing) yield return L.T("Piercing: a bullet goes on after it hits, so it hits every unit in its way.");
        if (bullet.IgnoresWalls) yield return L.T("The bullets fly through walls.");
        if (bullet.Ricochet) yield return L.T("The bullets bounce off walls.");
        if (bullet.Guaranteed == GuaranteedHit.PerShot)
            yield return L.F("Guaranteed hit (per shot): when a player fires this gun, the game picks the closest enemy within {0} units in front and the bullet cannot miss. It is not done for units the AI flies, so it changes nothing for this unit.", Num(bullet.GuaranteedMaxRange));
        else if (bullet.Guaranteed == GuaranteedHit.Lock)
            yield return L.F("Guaranteed hit (lock): the player's gun locks onto an enemy within {0} units and its bullets cannot miss it. It is not done for units the AI flies, so it changes nothing for this unit.", Num(bullet.GuaranteedMaxRange));
        if (bullet.HealFactor != 0f)
            yield return L.F("Health from damage: {0}% of the damage the bullets deal comes back as health (the vampire plane's bite). Only player weapons have it.", Num(bullet.HealFactor * 100f));
        if (bullet.InfuseFactor != 0f)
            yield return L.F("Infusion: {0}% of the damage dealt is passed on within {1} units of the hit (the vampire plane's bite). Only player weapons have it.", Num(bullet.InfuseFactor * 100f), Num(bullet.InfuseRadius));
    }

    private static string TurnLine(float degrees) =>
        L.F("Turn: every bullet leaves {0} degrees off the line it was aimed on. It is a fixed angle: the bullets do not steer by themselves.", Num(degrees));
}
