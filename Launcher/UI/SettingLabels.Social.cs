using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// The labels of social.json (friends, flocks, trading, stalls, chat, teleport and squads). quests.json is in SettingLabels.Quests.cs.
internal static partial class SettingLabels
{
    private static void AddSocial(Dictionary<string, SettingInfo> labels)
    {
        // ---------------------------------------------------------------- friends
        labels["friendsEnabled"] = new SettingInfo("Friend list", "% Cross **Off:** the game's friend list stays empty.");
        labels["maxFriends"] = new SettingInfo("Friends per player", "% People How many friends each player can have. Blocked and muted players do not count.");

        // ---------------------------------------------------------------- flocks
        labels["flocksEnabled"] = new SettingInfo("Flocks",
            "Flocks are the game's guilds, created in the Flock Hall of Rebel City.\n" +
            "% Cross **Off:** no flocks on this server (the Flock Hall answers with an error).");
        labels["requireFounderToken"] = new SettingInfo("Flock founder token is spent",
            "% Check **On:** creating a flock takes one `create_flock_token` from the plane's cargo (the game's rule), and only players carrying one see the create page.\n" +
            "% Cross **Off:** creating is free.\n" +
            "> Give a token with `/item create_flock_token`, or craft it in the Workshop.");
        labels["maxMembers"] = new SettingInfo("Members per flock", "% People **0** = the game's value, 60.", ValueNote: "the game's value: 60", NoteValue: 0m);
        labels["maxFlocksPerPlayer"] = new SettingInfo("Flocks per player", "% People **0** = the game's value, 3.", ValueNote: "the game's value: 3", NoteValue: 0m);
        labels["rejoinSeconds"] = new SettingInfo("Wait between two flock joins (seconds)",
            "% Clock A player who already joined several flocks waits this long before joining another. **-1** = the game's value, 86400 (a day); **0** = no wait.\n" +
            "% Link [How many joins](show:server/social.rejoinAfterJoins) before the wait starts.", ValueNote: "the game's value: 86400");
        labels["rejoinAfterJoins"] = new SettingInfo("Joins before the wait starts", "% Info **-1** = the game's value, 5.", ValueNote: "the game's value: 5");
        labels["autoBanMutes"] = new SettingInfo("Mutes that ban a member",
            "% Lock A member muted by this many flockmates is banned from the flock. **-1** = the game's value, 5; **0** = never.", ValueNote: "the game's value: 5");
        labels["inactiveSeconds"] = new SettingInfo("Seconds until a member shows as inactive", "% Clock **-1** = the game's value, 7 days.", ValueNote: "the game's value: 7 days");
        labels["nearbyMateXpBonus"] = new SettingInfo("Plane XP bonus for each flockmate near (%)",
            "Flying with your flock pays: a kill gives this much more plane XP **for each** flockmate close by.\n" +
            "% Info **-1** = the game's value, 10%. **0** = no bonus.\n" +
            "% Link [How close](show:server/social.nearbyMateRadius) they must be, and the [most it can reach](show:server/social.nearbyMateXpCap).\n" +
            "% Info The game only gives the number; counting each flockmate and the limit are choices of this project.", ValueNote: "the game's value: 10 %");
        labels["nearbyMateRadius"] = new SettingInfo("How close a flockmate must be (units)", "% Pin **-1** = the game's value, 20.", ValueNote: "the game's value: 20");
        labels["nearbyMateXpCap"] = new SettingInfo("Most the flockmate bonus can reach (%)",
            "% Shield The total bonus never goes above this percent (50 = at most 50% more, five flockmates at 10% each). **-1** = no limit.", ValueNote: "no cap");
        labels["mateKillXpShare"] = new SettingInfo("Share of a flockmate's kill XP (%)",
            "Another way to read the game's flock numbers: when a pilot earns kill XP, each flockmate nearby also gets this percent of it, for their own plane.\n" +
            "% Cross **0** = off.", ValueNote: "off", NoteValue: 0m);
        labels["mateKillXpRadius"] = new SettingInfo("How close for the shared XP (units)",
            "% Pin How near the killer a flockmate must be to get the share. **-1** = the same as the [bonus radius](show:server/social.nearbyMateRadius).", ValueNote: "the radius of the bonus");
        labels["zombieFlockMode"] = new SettingInfo("Tell pilots their flock is inactive",
            "The Sergeant says \"your flock is getting dusty\" when a pilot arrives in Rebel City with an old, inactive default flock, at most once a day.\n" +
            "% Cross **Never.**\n" +
            "% Info **Only a flock with one active pilot or fewer.**\n" +
            "% Clock **As the game does:** three active pilots or fewer. Active = played in the last day.",
            new[] { "off", "onePilot", "game" });

        // ---------------------------------------------------------------- trading and sale stalls
        labels["tradeEnabled"] = new SettingInfo("Safe trade between players",
            "% Check **On:** players trade with the player menu (Trade) or `/trade NAME`: both see the offers and confirm.\n" +
            "% Cross **Off:** trades are refused.");
        labels["tradeTaxes"] = new SettingInfo("Fee on trades", "% Cross **Off:** a trade between two players costs nothing.");
        labels["tradeTokens"] = new SettingInfo("Trade tokens in the open world",
            "Stops trade-request spam in the open world.\n" +
            "{figure:trade.tokens}\n" +
            "% Check **On:** each request costs one token; pilots start with [a few](show:server/social.tradeTokensAtStart) and [get one back](show:server/social.tradeTokenSeconds) every so often. Rebel City, dungeons and stalls are never limited.\n" +
            "% Cross **Off:** no limit.\n" +
            "% Info The game only names the numbers; how they work is a reconstruction.");
        labels["tradeTokensAtStart"] = new SettingInfo("Trade tokens a pilot starts with (and can hold)", "% Info **-1** = the game's value, 2.", ValueNote: "the game's value: 2");
        labels["tradeTokenSeconds"] = new SettingInfo("Seconds to get a trade token back", "% Clock **-1** = the game's value, 60.", ValueNote: "the game's value: 60");
        labels["stallsEnabled"] = new SettingInfo("Sale stalls",
            "{figure:stall.radius}\n" +
            "% Check **On:** a vendor opens a stall with `/stall` (or the stall key of the Quieter plugin) that other pilots see in the world.\n" +
            "% Cross **Off:** stalls are refused.");
        labels["stallRadius"] = new SettingInfo("Radius of a stall (units)",
            "% Pin Pilots within this distance of a stall can trade with its vendor at once; two stalls cannot be closer than twice this. The game's value: **5**.");
        labels["stallAutoTrade"] = new SettingInfo("Stall trades open without the vendor accepting",
            "% Check **On:** a pilot inside the radius who picks Trade gets the trade window at once.\n" +
            "% Cross **Off:** the vendor accepts each request.");

        // ---------------------------------------------------------------- chat
        labels["chatRateLimit"] = new SettingInfo("Chat speed limit",
            "The game's limit against flooding: 2 lines at once, then one a second.\n" +
            "% Check **On:** the server drops the extra lines (only a modified game can send faster).\n" +
            "% Cross **Off:** no limit.");
        labels["chatRateFactor"] = new SettingInfo("Chat limit leeway (x)",
            "How much faster than the game the server refills the limit.\n" +
            "% Info **2** (default) = only real floods are dropped. **1.1** = the original server.");
        labels["chatRateWarn"] = new SettingInfo("Tell a player their chat is being limited",
            "% Check **On:** the player reads a note that their lines are being dropped (at most every 15 seconds).\n" +
            "% Cross **Off:** dropped silently.");

        // ---------------------------------------------------------------- teleport and Join Server
        labels["toPlayersInWorld"] = new SettingInfo("Teleport to players in the open world",
            "% Check **On:** players teleport to others on the same server (radar key, friend list, `/tp NAME`).\n" +
            "% Cross **Off:** disabled in the open world (from the next time they join it).");
        labels["joinPlayerServers"] = new SettingInfo("Join Server (friends and flockmates)",
            "% Check **On:** players go where a friend or flockmate is: Rebel City, the open world or a dungeon run.\n" +
            "% Lock The tutorial and the tutorial missions' dungeons stay private.\n" +
            "% Link How far over a full place's limit is set in [Network](show:server/network.nexusFriendJoinExtra), [Open world](show:server/world.friendJoinExtra) and [Maps and dungeons](show:server/maps).");
        labels["spawnNearTarget"] = new SettingInfo("Be born next to the friend you joined",
            "% Check **On:** after Join Server the plane appears close to that friend.\n" +
            "% Cross **Off:** at the normal spawn point.");
        labels["arrivalDistance"] = new SettingInfo("Distance from the friend (units)", "% Pin How far from the friend the plane appears.");

        // ---------------------------------------------------------------- squads (Server\Social\Squads*.cs)
        labels["squadMode"] = new SettingInfo("Squads",
            "Squads decide who shows on your radar, who leads and (in **full**) the power levels.\n" +
            "% Lightning **full:** squads with [power levels](show:server/social.squadPowerDamage).\n" +
            "% People **grouping:** squads without power levels.\n" +
            "% Cross **off:** no squads: outside Rebel City nobody shows on the radar.",
            new[] { "full", "grouping", "off" });
        labels["squadGrouping"] = new SettingInfo("Who is grouped",
            "{figure:squads.group}\n" +
            "% Pin **original:** pilots [close to each other](show:server/social.squadAroundDistance) fly together (in a chain: A near B near C is one squad), flocks fly together anywhere, and a dungeon run is one squad.\n" +
            "% People **room:** everyone in the same open world or dungeon run is one squad.",
            new[] { "original", "room" });
        labels["squadAroundDistance"] = new SettingInfo("Distance that groups pilots",
            "% Pin How close two pilots must be to fly together (original grouping, open world). **-1** = the game's 30.", ValueNote: "the game's value");
        labels["squadFlocksStayTogether"] = new SettingInfo("Flocks fly together",
            "% Check **On:** pilots of one flock are one squad wherever they are in the open world (the game never splits a flock).\n" +
            "% Cross **Off:** only distance counts.");
        labels["squadCheckSeconds"] = new SettingInfo("Seconds between two looks at the squads",
            "% Clock How often pilots are grouped again. **-1** = the game's 5.", ValueNote: "the game's value");
        labels["squadLeaderByXp"] = new SettingInfo("The leader has the most XP",
            "% Check **On:** the squad's leader is the pilot whose plane has the most XP.\n" +
            "% Cross **Off:** the one longest in the squad.");
        labels["squadLeaderPickSeconds"] = new SettingInfo("Seconds before a leader is picked again",
            "% Clock After the squad changes, a new leader is picked at most this often; a leader who leaves is replaced at once. **-1** = the game's 60.", ValueNote: "the game's value");

        // ---------------------------------------------------------------- squad power levels
        labels["squadPowerDamage"] = new SettingInfo("Power levels: damage",
            "Helps mixed squads: the weak hit harder near a strong one.\n" +
            "{figure:squads.power}\n" +
            "% Check **On:** weaker pilots' damage is [lifted](show:server/social.squadPowerCapByTier) towards the strongest near them, and [stronger ones lowered](show:server/social.squadPowerNerfByTier).\n" +
            "% Cross **Off:** everyone keeps their own damage.");
        labels["squadPowerArmor"] = new SettingInfo("Power levels: armor",
            "% Check **On:** weaker pilots' armor is lifted towards the strongest near them (the game has no armor lowering).\n" +
            "% Cross **Off:** armor stays as it is.");
        labels["squadPowerCapByTier"] = new SettingInfo("Limit the lift to the tier of the place",
            "% Check **On:** a weaker pilot is never lifted above a plane of the place's tier (the dungeon's, or the biome's).\n" +
            "% Cross **Off:** lifted all the way to the strongest.\n" +
            "% Link [Extra tiers](show:server/social.squadPowerBuffTierBump) raise the limit.");
        labels["squadPowerNerfByTier"] = new SettingInfo("Lower the stronger pilots to the tier of the place",
            "% Check **On:** a pilot far above the place's tier loses damage, by how far above they are.\n" +
            "% Cross **Off:** strong pilots keep their damage.\n" +
            "% Plugin Needs Steambirds Quieter 1.45.0 or newer on the player's PC (the game has this half switched off).");
        labels["squadPowerBuffTierBump"] = new SettingInfo("Tiers added to the lift limit",
            "% Info **0** = the place's tier itself. **-1** = the game's value: 2 tiers above the place.", ValueNote: "the game's value: 2");
        labels["squadPowerNerfTierBump"] = new SettingInfo("Tiers added to the lowering limit",
            "% Info Tiers above the place before a pilot is lowered: **0** = the tier itself. **-1** = the game's value, also 0.", ValueNote: "the game's value: 0");
        labels["squadPowerMaxDistance"] = new SettingInfo("Distance of the strongest pilot",
            "% Pin The strongest pilot of the squad must be within this distance for power levels to apply. **-1** = the game's 1000.", ValueNote: "the game's value");
        labels["squadPowerSolo"] = new SettingInfo("Power levels for a pilot flying alone",
            "% Check **On:** strong pilots are also held to the place's tier when alone.\n" +
            "% Cross **Off:** a pilot with no squadmate near gets no lift and no lowering.");
    }
}
