# Friends, flocks and teleport to players

Last reviewed: 20/12/2026.

Built and tested with a test client that speaks the game's messages (two accounts, the Nexus and the open world; 72 checks). In the game, the friend list, joining the default flock and proximity chat worked. Whisper, flock chat, creating and managing flocks, removing or blocking friends, teleport and "Join Server" are still unplayed. Safe trade is below (the 0.7.0 early-decline fix is also unplayed).
Code in `Server\Social\`, host settings in `Server\social.json`, flocks in `Server\flocks.json`, each account's friends in `accounts\<key>\social.json`.

## What the client does and what the server does

| Feature | Client | Server |
|---|---|---|
| Friend list | keeps the list, shows "Nearby / Flock / Friends / Recent", sends `ServerAddFriend` `12201` and `ServerDeleteFriend` `12202` (types Following 1, Muted 10, Blocked 100) | saves the lists per account, answers `ServerRequestFriendData` `12200` with `ClientReceiveFriendData` `12100` |
| Name, plane, server of a friend | asks `ServerRequestRemotePlayerData` `12509` | same server: `PlayerRelay`; another server of this host or offline: `SocialHandler.AnswerRemoteData` (`serverName` = "Rebel City" / "Open World", `isJoinable`) |
| Flock Hall | every action is an RPC `30000`–`30016` | `SocialHandler.Flocks.cs` + `FlockStore` |
| `/w`, `/f` | send `ServerWhisperChat` `11731` / `ServerGuildChat` `11733` | forward `ClientWhisperChat` `11730` / `ClientGuildChat` `11734` (flock chat also goes back to the sender) |
| Teleport on the same server (radar key, friend list "Teleport", `/tp NAME`) | does it all by itself with the planes it sees, then sends `ServerNotifyCompleteTeleport` `12006` | only logs it. `PlayerRelay` shows every plane of the room (Nexus, world), so every player is a target |
| "Join Server" (friend list, flock roster, `/tp FRIEND` on another server) | sends `ServerSendMeToPlayerServer` `43983` and remembers the target | same server: `ClientTeleportToCoordinatesAfterTime` next to the player; another server (Nexus ↔ world ↔ the run of a dungeon): `ClientSwitchToServer(WithPlane)`; refusal: `ClientSendMeToPlayerServerFailed` `46627` |
| Squad (radar, `/tp` with no name) | `ClientSquadJoined` / `Left` / `Updated` (`13502`-`13504`) decide whose planes the radar and the minimap draw outside the Nexus, and who "the squad leader" is | `Server\Social\Squads*.cs`, `SquadRules.cs`, `SquadPower*.cs` (06/12, 0.13.0; rebuilt in 0.20.0): who is grouped, who leads and the power levels, as the host chooses in `social.json` (*Squads*, below). `ServerSquadRequestToLeave` / `ToJoin` (`13500`/`13501`) are answered. `docs/quests.md` |
| Arriving next to the friend | puts the target in `ServerRequestSpawnPlayerPlane` `4940` | `SocialHandler.ArrivalPlace`: the plane is born `arrivalDistance` units from the friend (free land in the world) |

## Rules

- **Who can be joined:** the target must be online, in the Nexus, in the open world or in a dungeon run, and be a friend of the player or share a flock with them; a player who blocked you cannot be joined. A friend can come in **over the limit**, the game's own rule (`isFriendJoinIsAlwaysAllowed`): the open world takes a friend join even when it is at `maxPlayers` (`world.json` `friendJoinExtra`: -1 = always, 0 = the limit is firm, a number = that many over; `docs/open-world.md`), a dungeon run does the same over its pilot limit and past its join window (`dungeons.json` `friendJoinExtra`, global or per dungeon; `docs/dungeon-server.md`) and Rebel City with several Nexus does (`network.json` `nexusFriendJoinExtra`), while a pilot who flies into a portal is stopped at the limit. In a dungeon the pilot goes to the friend's own run (never to a new one) and starts at the dungeon's normal start, not next to the friend; a pilot already in the same run is refused, and the dungeons of the tutorial missions are never joined. The tutorial itself is private, so it is "not joinable". With several Nexus (`nexusCount`, `docs/multiplayer-and-accounts.md`) each Nexus is its own place: joining a friend in another Nexus switches the player to that Nexus, and the place name in the friend list reads "(Nexus 2)". *(reviewed 22/12/2026)*
- **Flocks** use the game's own numbers from its `guilds` config (60 members, 3 flocks per player, 5 mutes auto-ban, join cooldown 86400 s after 5 joins, name 2-12 characters); `social.json` can change them.
- **Founder token:** like the original, creating a flock takes one `create_flock_token` (or `test_create_flock`) out of the plane's cargo, and the client only shows the create page to a player who carries one. Give it with `/item create_flock_token`, or put it in the starting items. `requireFounderToken: false` stops it being taken.
- **Roles** (client's `GuildPermissions`): the founder does everything; Officer mutes, kicks, bans and handles invites; Leader also changes settings; Member and Elder only mute. Invite modes: open for all, open for rank 100+, invite only (pending requests wait in "Pending Invites"). A founder who leaves hands the flock to the longest-standing member; the last one out ends it.
- **Default flock:** shown on the name plate and used by `/f`. The id **and the name** go in the welcome message (`PlayerData`: the client reads the name right after any id that is not `None`), and `ClientUpdatePlayerDataDefaultGuild` `48916` refreshes both later.
- **Reconstructions** (the original backend is gone): the server-side rules above, the health formula (copied from the client), the suggestion (random among the 3 healthiest flocks with room), error texts (`guild_name_invalid`, `joined_recently`, `limit_reached`, `required_item_missing` are the client's own; others show as "Unknown error: key").

## Rules the game's data names and only its server applied (0.20.0)

The `guilds`, `trade` and `quick_chat` configs of the configBinary hold numbers that the client declares (or reads for its own checks) and
never uses for anything the server must do. The original server applied them; its code is gone, so each rule below is the reading the name
allows. All are in `social.json` (Server > Social), with the game's value as the default. *(reviewed 21/12/2026)*

- **Chat speed limit** (`ChatRateLimit.cs`, `chatRateLimit`, `chatRateFactor`): the client keeps a leaky bucket per quick chat line and one for
  typed text (`quick_chat`: `leakyBucketInterval` seconds per token, `leakyBucketMax` tokens; typed text uses the defaults 1 s and 2) and the
  server's own `PlayerRecord` holds the same limiter refilled 10% faster (`new ChatRateLimiter(1.1f)`, the game's own server). The server drops
  the lines of a player who is faster than the limit (nearby chat, whispers and flock chat share one bucket per quick chat id; the dropped line is
  logged, one in twenty). `chatRateFactor` is how much faster this server refills the limit than the client does: **2 by default**, so only a flood
  is dropped (1.1 is the game's own server); `chatRateLimit` false turns the limit off. The player whose line was dropped is told so in the chat
  (`chatRateWarn`, on; `ChatRateLimit.WarningText`, at most once every 15 s for each player, so the warning itself cannot be spammed). An honest
  client never trips it. The quick chat lines themselves (the preset phrases, the landmark text) are the client's. *(reviewed 22/12/2026)*
- **Plane XP near flockmates** (`FlockBonus.XpMultiplier`, `nearbyMateXpBonus`, `nearbyMateRadius`, `nearbyMateXpCap`): `guilds.nearbyMatePlaneXpBonus`
  (10) and `nearbyMateRadius` (20) are read by nothing in the client. A kill gives 10% more plane XP **for each** member of one of the pilot's flocks
  (alive, in the same room) within 20 units, up to `nearbyMateXpCap` percent (50 by default, -1 = no cap). The game declares the 10 and the 20 only:
  that the bonus counts for each mate and the cap are the project's. `-1` in `nearbyMateXpBonus` and `nearbyMateRadius` means the game's numbers,
  0 in the bonus turns it off. It counts the XP of kills only (a reconstruction).
- **The other reading of the same numbers** (`FlockBonus.ShareKillXp`, `mateKillXpShare`, `mateKillXpRadius`; off by default): a pilot also gets this
  percent of the plane XP a flockmate was given for a kill, while they are within `mateKillXpRadius` units of that mate (-1 = `nearbyMateRadius`).
  Hooked in `PilotProgression.Kills`. *(reviewed 22/12/2026)*
- **Zombie flocks** (`FlockBonus.NotifyIfZombie`, message 12004, `zombieFlockMode`): the client's `CalcIsZombie` is health at most the game's
  `zombieHealthThreshold` (0.3) and older than `zombieMinAge` (86400 s); the health is the one of the flock list (0.1 for each of the first 5 pilots
  active in the last day, 0.05 for each next one), so a flock with 3 active pilots or fewer is a "zombie" after a day. When a pilot arrives in the
  Nexus with such a default flock the server can send `ClientNotifyZombieFlock`; the game's own Rebel City info maps the `notify_zombie_flock`
  event to the Sergeant's `zombie-flock` talk ("your flock is getting dusty... join a more active one"), which the client plays at most once a day.
  `zombieFlockMode`: `off` (the default: a small server where every flock is "dusty" would tell everybody), `onePilot` (health 0.1: a flock with
  one active pilot or fewer) or `game` (the game's own 0.3). *(reviewed 22/12/2026)*
- **Trade tokens** (`TradeTokens.cs`, `tradeTokens`, `tradeTokensAtStart`, `tradeTokenSeconds`): `trade.tradeOverworldStartingTokens` (2) and
  `tradeOverworldGainTokenTime` (60) appear only in the client's `TradeConfig`. In the open world a trade request costs a token; a pilot starts
  with 2 (also the most they can hold) and gets one more every 60 s; without one the request is refused with the seconds to wait. The Nexus,
  dungeons and sale stalls are not limited. A reconstruction of what the names say. *(reviewed 21/12/2026)*
- **Squads (0.20.0; `Server\Social\Squads*.cs`, `SquadRules.cs`, `social.json`).** The client keeps the squad's id, leader and members, draws only the
  planes of its squad on the radar and the minimap outside the Nexus (`showNonSquadPlayersInRadar` is false) and applies the power levels the server
  sends. The original server's rules are in no client, so they are rebuilt from the numbers of the `squad` config. `squadMode` is the host's choice:
  `full` (squads with power levels), `grouping` (squads without power levels: who flies with whom and who leads, so the radar shows the squad) or
  `off` (no squads: outside the Rebel City nobody is on the radar). The Nexus and the tutorial have no squads. `squadGrouping` says who is grouped:
  `original` is the game's rule (in the open world the pilots within `squadAroundDistance` units, 30 in the game, are one squad and the link chains, A near B
  and B near C; the pilots of one flock are one squad wherever they are, `squadFlocksStayTogether`; everybody of a dungeon run is one squad) and `room` is
  everybody of the open world or of the run, however far apart (the rule before 0.20.0). The squads are looked at again every `squadCheckSeconds` (5), keep
  their ids while the pilots move about, and a pilot who left the squad stays out until they ask to join. The leader is the pilot whose plane has the most XP
  (`squadLeaderByXp`; off = the one who has been in the longest), picked again at most every `squadLeaderPickSeconds` (60) after the squad changed.
  The other leader timers of the config (`tmpLeaderBlacklistSize`, `durationLeaderWithoutOthersToDemote`, `timeBetweenDemotes`) and the squad teleports
  are not rebuilt. *(reviewed 23/12/2026)*
- **Squad power levels (`full`).** `ClientSquadSetPowerLevel` `13505` carries, for the damage and for the armor, the squad's (min, max, quest) and the
  pilot's own power, from 0 to 100. A pilot's power is the game's curve (`damagePowerCurve*`, `armorPowerCurve*`, read as the client reads them) over the
  tier of the main gun (the armor item for the armor), the level of the plane and the upgrades it carries; the game's text only names those three
  things, so which item counts is this project's choice. The client lifts a pilot who is below the strongest one near them (within
  `squadPowerMaxDistance`, the game's 1000 units) towards that pilot, and lowers a stronger one. With `squadPowerCapByTier` the lift never goes above the
  power a plane of the tier of the place has (the tier of the dungeon, or of the biome in the open world, plus `squadPowerBuffTierBump`, the game's 2); with
  `squadPowerNerfByTier` a pilot above that power (plus `squadPowerNerfTierBump`, 0) loses damage by how far above they are. The game's client has this
  half switched off (`shouldNerfByTier`), so the server does the lowering itself (`Social\Squads.Nerf.cs`: the client's damage multiplier and the
  maneuver hits), with the game's own curve, and tells the pilot by how much in a chat line. No plugin is needed. `squadPowerDamage` and `squadPowerArmor` turn each half off (the game has no armor nerf). A pilot with no squadmate near gets
  nothing lifted and nothing lowered, unless `squadPowerSolo` is on (a stronger pilot is then held to the tier of the place alone too). A new install has
  `full` with the `original` grouping and the tier cap and lowering on; a `social.json` made before 0.20.0 keeps `grouping` with the `room` grouping (the
  old rule) until the host changes it. *(reviewed 23/12/2026)*
- **Read only by the client:** `conversationEndSafety`, `quick_chat` (`text_key`, `duration`, `landmarkRange`...), `showGuildInNamesOnPlane`,
  `showRankInChatAsIcon`, `guilds.*ChatColor`, `guilds.healthUiLocaKeys`, the squad zoom keys. They need nothing from the server. The flock
  tutorial keys (`tutorialConversationOnNoGuild`, `minRankToShowTutorial`) are empty or only declared. *(reviewed 21/12/2026)*

## Chat commands of the server

`/friends` lists friends and where they are; `/addfriend NAME` adds anybody the server knows, even offline (the game's own `/friend` only finds players it sees). See `Chat commands.md`.

## social.json

A flat file: `friendsEnabled`, `maxFriends`, `flocksEnabled`, `requireFounderToken`, `maxMembers`, `maxFlocksPerPlayer`, `rejoinSeconds`, `rejoinAfterJoins`, `autoBanMutes`, `inactiveSeconds` (0 or -1 = the game value), `nearbyMateXpBonus`, `nearbyMateRadius`, `nearbyMateXpCap`, `mateKillXpShare`, `mateKillXpRadius`, `zombieFlockMode`, `toPlayersInWorld` turns the client's own teleport off in the open world through its ClientMapInfo, `joinPlayerServers`, `spawnNearTarget`, `arrivalDistance`, `tradeEnabled`, `tradeTaxes`, `tradeTokens`, `tradeTokensAtStart`, `tradeTokenSeconds`, `chatRateLimit`, `chatRateFactor`, `chatRateWarn`; the last ones are in "Rules the game's data names" above). Created with the defaults on the first start and read again when it changes (the ClientMapInfo change applies on the next join of the world). The keys an older file lacks are written into it at the server start and when the launcher opens Server > Social (`Shared\Network\SocialFileKeys.cs`), with their comments. *(reviewed 21/12/2026)*

## Safe trade (`Server\Social\SecureTrade*.cs`; built, not played yet)

Player menu > Trade, or `/trade NAME` (the other player answers `/trade` or `/trade_reject`, or clicks the bubble over the plane). Same room only (Nexus, open world or one dungeon instance): the ids in the messages are the plane ids of `PlayerRelay` (the same id on every screen since 0.14.0).

1. `ServerInitiateSecureTrade` `12500` -> the target gets `ClientRequestSecureTrade` `12502`; `ServerResponseSecureTrade` `12503` accepts or declines (a request is forgotten after the `timeout` of the game's trade config: 120 s in build 201219). The client's `TradeTrigger` (the area the target flies into to accept) declines by itself when the requester's plane leaves it, ~1.3 s after the request in the 24/11 test; the server ignores a decline in the first 4 s (`SecureTradeRules.EarlyDeclineSeconds`) and tells the target to type `/trade`.
2. On accept both clients get `ClientOpenSecureTrade` `12501` (empty offer, version 0).
3. `ServerSecureTradeOffer` `12505` (items by id, gold, who pays the fee, in which currency): the server takes the items from the account inventory (never from the message), keeps at most `itemTradeSlotLimit` (4), only cargo items that `Manager.IsPossibleToTrade` allows, adds 1 to the version, clears both accepted marks and sends `ClientSecureTradeUpdate` `12504` with the fee recalculated. A request with an old version is ignored and the sender gets the real state.
4. `ServerSecureTradeAccept` `12506` (version must match). With both accepted `SecureTradeExecute.cs` checks both inventories again (items still there and tradable, gold or iron for the offer and the fee, room in the cargo), changes the two accounts (the first is restored if the second fails) and sends `ClientRemoveInventoryItem`, `ClientInvAdd` and the new currencies, then `ClientSecureTradeResult` `12507`.
5. Closing the window (`ServerSecureTradeCancel` `12508`), leaving the server or 10 minutes without changes end it; the other player gets the result `false`.

The fee is a **reconstruction** (the original formula is not in the client): `value x marketTaxPercentage100 / 10000` of the "trade" config of the configBinary, value = the `itemTradeValues` of the items (+ the gold offered when the fee is in gold), at least `minTaxPerTransactionInCurrency`, flockmates use the `SameGuild` percentage; it is paid in gold or iron by one side or half each and disappears. `tradeTaxes: false` in `social.json` makes trading free, `tradeEnabled: false` turns it off. The first request of a session logs the numbers read from the config (`[TRADE] rules: ...`).

## Sale stalls (`Server\Social\SaleStalls.cs`; built, not played yet)

A stall is a trading sign (`TradingStall`, prefab 20) the vendor leaves where the plane is; the pilots who pick Trade on the vendor from close by get the trade window without the vendor accepting. The client has the whole stall code (`TradeClient.TryOpenStallAt` sends `ServerOpenStall` `60871`, `CloseStall` sends `ClientCloseStall` `22615`), but the line that calls it is cut out of this build (`Update()` reads the key `System_Open_Trade_Stall` and throws the answer away), so here a stall is opened with the chat command `/stall` (`/stall close`), which needs no plugin.

1. **Open.** The server refuses when `stallsEnabled` is off, the vendor already has a stall, the vendor is not in a room (Nexus, open world, a dungeon instance) or has no live plane, the position the client sent is more than 25 units from where the server knows the plane (the server's position is used), or another stall is closer than twice `stallRadius`. The answer is a bool (the refusal reason is a chat line).
2. **Show.** The sign is a world building sent with `WorldObjects.SendBuilding` (prefab 20, the store field holds the vendor's plane id, which every client knows it by since 0.14.0). It is sent to a client only after that client got the vendor's plane (`TradingStall.FindVendor()` throws otherwise) and removed when the client no longer sees the vendor.
3. **Trade.** `SecureTrade.Initiate` asks `SaleStalls.OpensTradeFor(vendor, buyer)`: with `stallAutoTrade` on, the same room and the buyer within `stallRadius` + 1.5 units, the request is accepted for the vendor and both get `ClientOpenSecureTrade`; otherwise the vendor answers as usual. The trade itself is the safe trade above.
4. **Close.** `/stall close`, the key, the vendor leaving the server, dying, changing plane or room. The client does not hear about a stall that ended because of its plane (the plugin forgets the stall when the plane object changes).

`social.json`: `stallsEnabled` (true), `stallRadius` (5, clamped to 2-30; the game's own value is 5), `stallAutoTrade` (true).

## Test

A test client (Lidgren, the client's own serializers copied from the decompiled code) logged in two players over HTTP and checked: empty friend list; create flock; taken and invalid names; search, suggestion, join, pending and accept; roster fields (`role`, `founder`, `muted_by`, `ProcId`); flock chat and whisper; friends, mutes, data of an online and an offline friend; roles, mute, kick; join a friend on the same server; refusal for an offline or unrelated player; Nexus → open world and the new plane next to the friend; persistence after a restart; founder token taken from the cargo; `/addfriend` and `/friends`.

## Not done

- Launcher: Server tab > Social (`Launcher\UI\SocialPage.cs`; it was called Friends and flocks until 0.13.0) lists the flocks and their members (read only, from `flocks.json`) and edits `social.json`. Built, not opened yet. Flocks are managed by the players in the Flock Hall, not from the launcher.
- Spectate and follow are in `docs/admin-tools.md`; the Combat Sim flock message (`11736`) is in `docs/combat-sim.md`. *(reviewed 24/12/2026)*

## Founder token in the store

The game has no store product for the flock founder token (no product of its 294 mentions it), and the client cannot show a product it does not know. So `stores.json` > `products` > `store_key_eye` has `"items": ["create_flock_token"]`: the key of the Crypt of Cathulhu (a dungeon that is closed on this server) now sells the token for 750 gold. The window still shows the key's name and icon (the "Mission Plans: Crypt of Cathulhu" product); change the product id in the file to use another one. Tested: the purchase takes 750 gold, puts `create_flock_token` in the cargo and the flock is created with it.
