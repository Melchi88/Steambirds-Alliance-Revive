namespace SteambirdsAi;

// How the game treats the bullets of one gun mount, besides where they fly: the rules of the client's GunMountInfo (which resolves a mount's
// own overrides over its gun type), GunWielder.CreateBullets and BulletScript. The client makes every bullet itself from its own config; the
// server only says which mount fired, at what angle and with which seed (GunFire). So nothing here changes what the server does: the
// launcher's weapon panel lists it for each mount and the simulator draws the shots with it, so a creator sees what the game does.
// Read by GunConfigCatalog from the game's configBinary. Null on a GunPattern = the game's config was not read.
public sealed class GunBulletRules
{
    // "spread": degrees of random scatter. Each bullet leaves at its aim turned by Jitter x (a - b), a and b two numbers of 0 to 1 drawn
    // with the seed of the shot, so it is anywhere within plus or minus Jitter and mostly near the aim.
    public float Jitter;

    // "multiSpeed" and "multiLifetime": added once more for each bullet of a shot (the first has none, the second one of each, the third
    // two...). They are not centered like the angle between the bullets is.
    public float MultiSpeed;
    public float MultiLifetime;

    // "turn": degrees added to the direction of every bullet when it leaves the barrel. A fixed angle: the bullets do not steer.
    public float Turn;

    // The bullet goes on after it hits a unit, hitting every unit on its way ("isPiercing").
    public bool Piercing;
    // The bullet flies through walls ("isIgnoringWalls").
    public bool IgnoresWalls;
    // The bullet bounces off walls ("isRicocheting"). No mount of build 201219 has it.
    public bool Ricochet;

    // "guaranteedHitMode": the client picks a target in a cone in front of the mount and the hit cannot miss. It never applies to a unit
    // the AI flies (the client returns no target for them), so it only changes the player's own weapons.
    public GuaranteedHit Guaranteed;
    public float GuaranteedMinRange;
    public float GuaranteedMaxRange;
    public float GuaranteedArc;

    // "damageHealFactor", "damageInfuseFactor" and "damageInfuseRadius": the vampire plane's bite. Only player weapons have them.
    public float HealFactor;
    public float InfuseFactor;
    public float InfuseRadius;

    // The effect a hit puts on the target (Burn, Slow, Lightning, Water, Poison, Weaken...) and how strong, how long and how much extra
    // elemental damage. "" = none.
    public string Effect = "";
    public float EffectAmount;
    public float EffectTime;
    public float EffectDamage;

    public bool HasEffect => Effect.Length > 0;

    // True when the mount has anything of this besides plain bullets.
    public bool Any => Jitter != 0f || MultiSpeed != 0f || MultiLifetime != 0f || Turn != 0f || Piercing || IgnoresWalls || Ricochet ||
                       Guaranteed != GuaranteedHit.None || HealFactor != 0f || InfuseFactor != 0f || HasEffect;

    // "None", "PerShot" and "Lock" as the config spells them (any case).
    public static GuaranteedHit ParseGuaranteed(string text)
    {
        if (text.Equals("PerShot", StringComparison.OrdinalIgnoreCase)) return GuaranteedHit.PerShot;
        if (text.Equals("Lock", StringComparison.OrdinalIgnoreCase)) return GuaranteedHit.Lock;
        return GuaranteedHit.None;
    }

    // The client's rule for a mount's own value: it wins when it is not zero, else the gun type's.
    private static float Over(float mountValue, float typeValue) => mountValue != 0f ? mountValue : typeValue;

    private static bool IsNone(string effect) =>
        effect.Length == 0 || effect.Equals("None", StringComparison.OrdinalIgnoreCase) || effect == "0";

    // What the client's GunMountInfo resolves for this mount: "mount" is the unit's own mount config, "type" its gun type (the mount's inline
    // gunTypeConfig, or the gun type it names: null when there is none) and "namedEffects" the game's table of named effects (null when
    // it is not read). A gun type may name an effect ("effectId") instead of giving its numbers.
    public static GunBulletRules Read(IGameConfigNode mount, IGameConfigNode? type, IGameConfigNode? namedEffects)
    {
        var rules = new GunBulletRules
        {
            Jitter = Over(mount.Number("spreadOverride"), type?.Number("spread") ?? 0f),
            MultiSpeed = type?.Number("multiSpeed") ?? 0f,
            MultiLifetime = Over(mount.Number("multiLifetimeOverride"), type?.Number("multiLifetime") ?? 0f),
            Turn = Over(mount.Number("turnOverride"), type?.Number("turn") ?? 0f),
            Piercing = type?.Flag("isPiercing") ?? false,
            IgnoresWalls = type?.Flag("isIgnoringWalls") ?? false,
            Ricochet = type?.Flag("isRicocheting") ?? false,
            Guaranteed = ParseGuaranteed(type?.Text("guaranteedHitMode") ?? ""),
            GuaranteedMinRange = type?.Number("guaranteedHitMinRange") ?? 0f,
            GuaranteedMaxRange = type?.Number("guaranteedHitMaxRange") ?? 0f,
            GuaranteedArc = Math.Min(type?.Number("guaranteedHitArc") ?? 0f, 359f),
            HealFactor = type?.Number("damageHealFactor") ?? 0f,
            InfuseFactor = type?.Number("damageInfuseFactor") ?? 0f,
            InfuseRadius = type?.Number("damageInfuseRadius") ?? 0f
        };

        // The effect: the mount's own, else the gun type's, else the one the gun type names. Each number the same way.
        string typeEffect = type?.Text("effect") ?? "";
        string named = type?.Text("effectId") ?? "";
        IGameConfigNode? spec = named.Length > 0 ? namedEffects?.Child(named) : null;
        string effect = mount.Text("effectOverride");
        if (IsNone(effect)) effect = IsNone(typeEffect) && spec != null ? spec.Text("effect") : typeEffect;
        rules.Effect = IsNone(effect) ? "" : effect;

        float typeAmount = type?.Number("effectAmount") ?? 0f;
        float typeTime = type?.Number("effectTime") ?? 0f;
        float typeDamage = type?.Number("effectDamage") ?? 0f;
        rules.EffectAmount = Over(mount.Number("effectAmountOverride"), typeAmount == 0f && spec != null ? spec.Number("effectAmount") : typeAmount);
        rules.EffectTime = Over(mount.Number("effectTimeOverride"), typeTime == 0f && spec != null ? spec.Number("effectTime") : typeTime);
        rules.EffectDamage = Over(mount.Number("effectDamageOverride"), typeDamage == 0f && spec != null ? spec.Number("effectDamage") : typeDamage);
        return rules;
    }
}

// The client's GunTypeConfig.GuaranteedHitMode.
public enum GuaranteedHit
{
    None,
    PerShot,
    Lock
}
