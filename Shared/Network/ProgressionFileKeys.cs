namespace SteambirdsShared;

// The progression.json of an older server lacks the keys added in 0.20.0: what a crash costs a plane that stays in the hangar (items that
// wear, upgrades that are lost). The server reads a missing key as its default, but the launcher's Server > Progression page only shows
// the keys a file has, so each key is written into the host's file with its comment and its value (NetworkFileKeys.AddMissing). Compiled
// into the server (at startup) and the launcher (when the Progression page is built), so the new switches show up before the new server
// has run once. The loot half of the weekday event bonuses (lootTierBonus, materialChanceMultiplier, materialExtraAmount) lives inside
// the "events" object, which this cannot add to: a bonus that lacks them gets the defaults (1, 2 and 1), and 0 turns each one off.
// The values here are the OLD rule on purpose (the plane comes back with everything it had): a host that updates keeps its game as it was
// and turns the new rule on if it wants it. A new install gets the last build's own rule from the default file (ProgressionSettings.cs).
// This lives next to NetworkFileKeys because that folder is already compiled into both projects.
public static class ProgressionFileKeys
{
    public const string Snippet =
@"{
  ""deathPilotXpBonus"": 0.0,

  // What a crash costs a plane that comes back to the hangar (permadeath false): the rule of the last build of the game. The
  // launcher shows these only while permadeath is off.
  // deathItemWear: each crash takes one level off the items on the plane (the loadout in use and the alternative one); a supercharged
  // item loses its extra stats first. The game has four levels, Scuffed (1 crash) to Wrecked (4 crashes); the Workshop repairs them.
  // deathWearCargo: the items in the cargo wear too.
  ""deathItemWear"": false,
  ""deathWearCargo"": false,

  // The share of the upgrades a plane had accumulated that a crash takes away (0 = none; the game's own number is 0.5, half).
  // deathUpgradeRounding: how a share that is not a whole number counts: ""down"" (a plane with one upgrade keeps it),
  // ""nearest"" or ""up"".
  ""deathUpgradeReduction"": 0.0,
  ""deathUpgradeRounding"": ""down""
}";

    public static void Apply(string path, Action<string, string>? log)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        NetworkFileKeys.AddMissing(path, Snippet, log, "PROGRESSION");
    }
}
