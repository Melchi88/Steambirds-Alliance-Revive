using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsAi;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.Editor;

namespace SteambirdsLauncher.EnemyAi;

// AI editor fields: the guns of a state or behavior.
internal static partial class AiFields
{
    // How a behavior shoots, and what happens on contact. The Weapons section of the editor.
    public static IEnumerable<FieldSpec> Weapons()
    {
        yield return new FieldSpec("fire.enabled", "Shoots", FieldKind.Bool) { DefaultBool = true, Help = "Off = the unit does not shoot in this state. The other weapon fields stay gray." };
        yield return new FieldSpec("fire.always", "Always shoots (no player in range needed)", FieldKind.Bool)
        {
            Help = "On = the unit shoots all the time, whether or not a player is in range, or anywhere at all. With a player it still aims at them; with none, or with the player outside a gun's arc, the shot leaves along the gun mount. Shooting range is not read, so it turns gray. Gray while Shoots is off.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.guns", "Weapons (mounts)", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            Help = "The gun mounts of the unit in the simulator. Checked = shoots in this state. All checked = every mount of the unit. Click a name to see its data.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.oneAtATime", "One gun at a time", FieldKind.Bool)
        {
            Help = "On = the guns take turns instead of shooting together, in the order of the list: one gun fires its burst, and the next one starts only while that one is cooling down. Never two at once. A gun still cooling down, or whose arc or range the player is out of, passes its turn. With a single gun it changes nothing.",
            EnabledWhen = FireOn
        };
        yield return Number("fire.turnSeconds", "Longest turn of a gun (s)", 0, 0, 600, 0.5,
            "With One gun at a time. 0 = a gun keeps the turn for its whole burst; a gun that never cools down (an endless stream) keeps it 3 seconds. Another number also cuts a longer burst short: that gun goes into its cooldown and the next one starts.",
            TurnsOn);
        yield return new FieldSpec("fire.sweep", "Sweep (guns start on their offsets)", FieldKind.Bool)
        {
            Help = "On = each gun also waits its own start offset (the game's delay of that mount) after the state begins. A ring of mounts made to fire one after another then sweeps round instead of going off all at once. Guns with no offset are not held back.",
            EnabledWhen = FireOn
        };
        yield return Number("fire.rateMult", "Fire rate multiplier", 1, 0, 20, 0.1, "2 = twice as often.", FireOn);
        yield return Number("fire.range", "Shooting range", 0, 0, 500, 1,
            "Distance at which the unit starts to shoot. 0 = the range of the gun. Gray while Always shoots is on (it shoots at any distance) and while Shoots is off.",
            RangeUsed);
        yield return new FieldSpec("fire.aimLead", "Aim lead", FieldKind.OptionalNumber)
        {
            Help = "How far ahead of a moving player the unit aims (0 = at the player). Empty = the value of the unit type.",
            EnabledWhen = FireOn
        };
        foreach (FieldSpec spec in ShotFlight()) yield return spec;
        yield return new FieldSpec("fire.reload", "Reload the guns when the state starts", FieldKind.Bool)
        {
            Help = "On = when this state starts, the guns it fires start over, even a gun still waiting out its cooldown. Many boss guns have a cooldown of 100000 seconds in the game data, so without this they fire one burst per fight. A gun that follows another one (syncTo) waits its sync offset first, as when the unit wakes. Gray while Shoots is off.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.burst", "Shots per burst", FieldKind.Int)
        {
            Min = 0, Max = 1000,
            Help = "Greater than 0 = how many shots the guns picked below fire before their cooldown, instead of the gun's own burst. A gun that fires three waves and then waits 2 seconds fires one wave every 2 seconds with 1. The bullets of each shot stay as the game has them. 0 = the gun's own burst.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.burstGuns", "Guns with that burst", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            Compact = true,
            Help = "The gun mounts that fire that many shots. All checked = every gun the state fires. Gray while that number is 0.",
            EnabledWhen = BurstUsed
        };

        yield return new FieldSpec("fire.harmlessGuns", "Harmless guns it fires as plain shots", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            EmptyMeansNone = true,
            Compact = true,
            Help = "Harmless mounts (damage 0 in the game data, which never shoot otherwise) this state fires as ordinary shots, whatever is checked in Weapons: warnings and markers the game draws, such as the seven red circles of Kai's kaijuricochet. They follow Always shoots and Shooting range like any gun and hurt no one. None checked = none. Gray while Shoots is off.",
            EnabledWhen = FireOn
        };
        yield return new FieldSpec("fire.tracerGuns", "Harmless guns it fires too", FieldKind.GunMounts)
        {
            Guns = () => AiUnits.CurrentGuns,
            EmptyMeansNone = true,
            Compact = true,
            Help = "Harmless mounts (damage 0 in the game data, which never shoot otherwise) this state fires too, whatever is checked in Weapons: a line of dots from the unit to the player it looks at. Each dot follows that player, so it cannot be dodged, and goes away when it reaches them. It fires only at a player inside Shooting range and the gun's arc, even with Always shoots on. None checked = none. The green dots of Kai's Timed Bomb. Gray while Shoots is off.",
            EnabledWhen = FireOn
        };

        yield return FieldSpec.Header("Contact");
        yield return Number("contact.explodeRadius", "Explodes within", 0, 0, 50, 0.1,
            "The unit blows up (no XP, no loot) when the player gets this close. 0 = never. For a unit type that attacks another unit (map editor, Units tab), \"the player\" of this AI is that unit.");
        yield return Number("contact.pilotRadius", "Also near a pilot", 0, 0, 50, 0.1,
            "Only for a unit that attacks another unit: a pilot this close sets it off too, without hurting anybody. 0 = pilots do not.");
    }
}
