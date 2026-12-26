namespace SteambirdsShared;

// The social.json of an older server lacks the keys added in 0.20.0 (flock mate XP bonus, zombie flock talk, trade tokens, chat limit).
// The server reads a missing key as its default, but the launcher's Server > Social > Settings page only shows the keys a file has, so
// each key is written into the host's file with its comment and its default value (NetworkFileKeys.AddMissing). Compiled into the
// server (at startup) and the launcher (when the Social page is built), so the new switches show up before the new server has run once.
// This lives next to NetworkFileKeys because that folder is already compiled into both projects.
public static class SocialFileKeys
{
    public const string Snippet =
@"{
  ""inactiveSeconds"": -1,

  // A kill gives 10% more plane XP for each mate of one of the pilot's flocks within 20 units (the game's own numbers; -1 = those,
  // 0 = no bonus), up to nearbyMateXpCap percent (-1 = no cap). The game only declares the 10 and the 20: that the bonus counts for each
  // mate, and the cap of 50, are the project's.
  ""nearbyMateXpBonus"": -1,
  ""nearbyMateRadius"": -1,
  ""nearbyMateXpCap"": 50,

  // The other reading of the same numbers: a pilot also gets this percent (0 = off) of the plane XP a mate of one of their flocks was given
  // for a kill, while they are within mateKillXpRadius units of that mate (-1 = nearbyMateRadius).
  ""mateKillXpShare"": 0,
  ""mateKillXpRadius"": -1,

  // The Sergeant's ""your flock is getting dusty"" talk, when a pilot arrives in Rebel City with a flock that is inactive and older than a
  // day (at most once a day on the pilot's side): ""off"" = never; ""onePilot"" = the flock has one active pilot at most (health 0.1);
  // ""game"" = the game's own number (health 0.3, that is 3 active pilots at most).
  ""zombieFlockMode"": ""off"",

  ""tradeTaxes"": true,

  // Trade tokens (a reconstruction of the game's tradeOverworldStartingTokens / tradeOverworldGainTokenTime): in the open world a trade
  // request costs a token; a pilot starts with 2 (the most they can hold) and gets one more every 60 seconds. -1 = those numbers.
  // false = no limit. The Nexus, the dungeons and sale stalls are never limited.
  ""tradeTokens"": true,
  ""tradeTokensAtStart"": -1,
  ""tradeTokenSeconds"": -1,

  // Chat speed limit (the game's own: the ""quick_chat"" config). true = the server drops the lines of a player who types faster than
  // the game's client allows (2 lines at once, then one a second). chatRateFactor 2 = the server refills the limit twice as fast as the
  // client (1.1 = the game's own server, 10% more lenient than the client). chatRateWarn true = the player whose lines are dropped is told.
  ""chatRateLimit"": true,
  ""chatRateFactor"": 2,
  ""chatRateWarn"": true,

  // Squads: the group a pilot flies with in the open world and in the dungeons (outside the Rebel City the radar and the minimap only draw
  // the pilots of your squad). The messages are the game's; who is grouped, who leads and the power levels are rebuilt (the original
  // server's code is not in the client). Reloaded while the server runs.
  // squadMode: ""full"" = squads with power levels; ""grouping"" = squads without power levels (who flies with whom, the leader and the
  // radar only); ""off"" = no squads at all (nobody sees the other pilots on the radar outside the Rebel City).
  ""squadMode"": ""grouping"",

  // How pilots are grouped. ""original"" = the game's rule: pilots within squadAroundDistance units of each other fly together (a chain:
  // A near B and B near C make one squad), the pilots of one flock fly together wherever they are (squadFlocksStayTogether), and everybody
  // in one dungeon run is one squad. ""room"" = everybody in the same open world or the same dungeon run is one squad, however far apart.
  ""squadGrouping"": ""room"",
  ""squadAroundDistance"": -1,
  ""squadFlocksStayTogether"": true,

  // How often the squads are looked at again, in seconds (-1 = the game's 5).
  ""squadCheckSeconds"": -1,

  // The squad's leader: the pilot whose plane has the most XP (squadLeaderByXp true) or the one who has been in the squad the longest. A
  // leader is picked again when the squad changed, at most every squadLeaderPickSeconds (-1 = the game's 60); one who leaves is replaced at
  // once.
  ""squadLeaderByXp"": true,
  ""squadLeaderPickSeconds"": -1,

  // Power levels (the game's own, ClientSquadSetPowerLevel): the damage and the armor of the weaker pilots of a squad are lifted towards
  // the strongest pilot near them, and the damage of the stronger ones is lowered, so planes of different levels can fly together. A pilot's
  // power (0 to 100) comes from the game's ""squad"" config: the tier of the main gun (the armor for the armor), the level of the plane and its
  // upgrades. Only while squadMode is ""full"". squadPowerDamage and squadPowerArmor turn each half off.
  // squadPowerCapByTier: a pilot is never lifted above the power a plane of the tier of the place has: the tier of the dungeon, or of the
  // biome in the open world, plus squadPowerBuffTierBump tiers (-1 = the game's 2).
  // squadPowerNerfByTier: a pilot above that power is weakened (damage only: the game has no armor nerf) by how far above it they are; the
  // power of the place is the tier plus squadPowerNerfTierBump (-1 = the game's 0). The nerf needs Steambirds Quieter 1.45.0 or newer on
  // the player's PC (the game's client has it off); with an older plugin the stronger pilot is simply not lowered.
  // squadPowerMaxDistance: the strongest pilot has to be within this many units (-1 = the game's 1000, which the client checks too).
  // squadPowerSolo false: a pilot with no squadmate near gets none of it (true: the nerf also applies when flying alone).
  ""squadPowerDamage"": true,
  ""squadPowerArmor"": true,
  ""squadPowerCapByTier"": true,
  ""squadPowerNerfByTier"": true,
  ""squadPowerBuffTierBump"": 0,
  ""squadPowerNerfTierBump"": 0,
  ""squadPowerMaxDistance"": -1,
  ""squadPowerSolo"": false
}";

    public static void Apply(string path, Action<string, string>? log)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
        NetworkFileKeys.AddMissing(path, Snippet, log, "SOCIAL");
    }
}
