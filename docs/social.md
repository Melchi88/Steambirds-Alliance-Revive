# Friends, flocks and teleport to players

Status (26/11/2026): built and tested with a test client that speaks the game's messages (two accounts, the Nexus and the open world; 72 checks). In the game on 23/11, the friend list, joining the default flock and proximity chat worked. Whisper, flock chat, creating and managing flocks, removing or blocking friends, teleport and "Join Server" are still unplayed. Safe trade is below (the 0.7.0 early-decline fix is also unplayed).
Code in `Server\Social\`, host settings in `Server\social.json`, flocks in `Server\flocks.json`, each account's friends in `accounts\<key>\social.json`.

## What the client does and what the server does

| Feature | Client | Server |
|---|---|---|
| Friend list | keeps the list, shows "Nearby / Flock / Friends / Recent", sends `ServerAddFriend` `12201` and `ServerDeleteFriend` `12202` (types Following 1, Muted 10, Blocked 100) | saves the lists per account, answers `ServerRequestFriendData` `12200` with `ClientReceiveFriendData` `12100` |
| Name, plane, server of a friend | asks `ServerRequestRemotePlayerData` `12509` | same server: `PlayerRelay`; another server of this host or offline: `SocialHandler.AnswerRemoteData` (`serverName` = "Rebel City" / "Open World", `isJoinable`) |
| Flock Hall | every action is an RPC `30000`–`30016` | `SocialHandler.Flocks.cs` + `FlockStore` |
| `/w`, `/f` | send `ServerWhisperChat` `11731` / `ServerGuildChat` `11733` | forward `ClientWhisperChat` `11730` / `ClientGuildChat` `11734` (flock chat also goes back to the sender) |
| Teleport on the same server (radar key, friend list "Teleport", `/tp NAME`) | does it all by itself with the planes it sees, then sends `ServerNotifyCompleteTeleport` `12006` | only logs it. `PlayerRelay` shows every plane of the room (Nexus, world), so every player is a target |
| "Join Server" (friend list, flock roster, `/tp FRIEND` on another server) | sends `ServerSendMeToPlayerServer` `43983` and remembers the target | same server: `ClientTeleportToCoordinatesAfterTime` next to the player; another server (Nexus ↔ world): `ClientSwitchToServer(WithPlane)`; refusal: `ClientSendMeToPlayerServerFailed` `46627` |
| Squad (radar, `/tp` with no name) | `ClientSquadJoined` / `Left` / `Updated` (`13502`-`13504`) decide whose planes the radar and the minimap draw outside the Nexus, and who "the squad leader" is | `Server\Social\Squads.cs` (06/12, 0.13.0): the open world and each dungeon instance are one squad, the first player in leads and the next in line takes over. `ServerSquadRequestToLeave` / `ToJoin` (`13500`/`13501`) are answered. The power level message (`13505`) is not sent. `docs/quests.md` |
| Arriving next to the friend | puts the target in `ServerRequestSpawnPlayerPlane` `4940` | `SocialHandler.ArrivalPlace`: the plane is born `arrivalDistance` units from the friend (free land in the world) |

## Rules

- **Who can be joined:** the target must be online, in the Nexus or in the open world (while it has room), and be a friend of the player or share a flock with them; a player who blocked you cannot be joined. Dungeons are one instance per player and the tutorial is private, so they are "not joinable". With several Nexus (`nexusCount`, `docs/multiplayer-and-accounts.md`) each Nexus is its own place: joining a friend in another Nexus switches the player to that Nexus (a full one is "not joinable"), and the place name in the friend list reads "(Nexus 2)".
- **Flocks** use the game's own numbers from its `guilds` config (60 members, 3 flocks per player, 5 mutes auto-ban, join cooldown 86400 s after 5 joins, name 2-12 characters); `social.json` can change them.
- **Founder token:** like the original, creating a flock takes one `create_flock_token` (or `test_create_flock`) out of the plane's cargo, and the client only shows the create page to a player who carries one. Give it with `/item create_flock_token`, or put it in the starting items. `requireFounderToken: false` stops it being taken.
- **Roles** (client's `GuildPermissions`): the founder does everything; Officer mutes, kicks, bans and handles invites; Leader also changes settings; Member and Elder only mute. Invite modes: open for all, open for rank 100+, invite only (pending requests wait in "Pending Invites"). A founder who leaves hands the flock to the longest-standing member; the last one out ends it.
- **Default flock:** shown on the name plate and used by `/f`. The id **and the name** go in the welcome message (`PlayerData`: the client reads the name right after any id that is not `None`), and `ClientUpdatePlayerDataDefaultGuild` `48916` refreshes both later.
- **Reconstructions** (the original backend is gone): the server-side rules above, the health formula (copied from the client), the suggestion (random among the 3 healthiest flocks with room), error texts (`guild_name_invalid`, `joined_recently`, `limit_reached`, `required_item_missing` are the client's own; others show as "Unknown error: key").

## Chat commands of the server

`/friends` lists friends and where they are; `/addfriend NAME` adds anybody the server knows, even offline (the game's own `/friend` only finds players it sees). See `Chat commands.md`.

## social.json

A flat file: `friendsEnabled`, `maxFriends`, `flocksEnabled`, `requireFounderToken`, `maxMembers`, `maxFlocksPerPlayer`, `rejoinSeconds`, `rejoinAfterJoins`, `autoBanMutes`, `inactiveSeconds` (0 or -1 = the game value), `toPlayersInWorld` turns the client's own teleport off in the open world through its ClientMapInfo, `joinPlayerServers`, `spawnNearTarget`, `arrivalDistance`, `tradeEnabled`, `tradeTaxes`). Created with the defaults on the first start and read again when it changes (the ClientMapInfo change applies on the next join of the world).

## Safe trade (`Server\Social\SecureTrade*.cs`, 23/11, built, not played yet)

Player menu > Trade, or `/trade NAME` (the other player answers `/trade` or `/trade_reject`, or clicks the bubble over the plane). Same room only (Nexus, open world or one dungeon instance): the ids in the messages are the relay ids of `PlayerRelay`.

1. `ServerInitiateSecureTrade` `12500` -> the target gets `ClientRequestSecureTrade` `12502`; `ServerResponseSecureTrade` `12503` accepts or declines (a request is forgotten after the `timeout` of the game's trade config, 60 s). The client's `TradeTrigger` (the area the target flies into to accept) declines by itself when the requester's plane leaves it, ~1.3 s after the request in the 24/11 test; the server ignores a decline in the first 4 s (`SecureTradeRules.EarlyDeclineSeconds`) and tells the target to type `/trade`.
2. On accept both clients get `ClientOpenSecureTrade` `12501` (empty offer, version 0).
3. `ServerSecureTradeOffer` `12505` (items by id, gold, who pays the fee, in which currency): the server takes the items from the account inventory (never from the message), keeps at most `itemTradeSlotLimit` (4), only cargo items that `Manager.IsPossibleToTrade` allows, adds 1 to the version, clears both accepted marks and sends `ClientSecureTradeUpdate` `12504` with the fee recalculated. A request with an old version is ignored and the sender gets the real state.
4. `ServerSecureTradeAccept` `12506` (version must match). With both accepted `SecureTradeExecute.cs` checks both inventories again (items still there and tradable, gold or iron for the offer and the fee, room in the cargo), changes the two accounts (the first is restored if the second fails) and sends `ClientRemoveInventoryItem`, `ClientInvAdd` and the new currencies, then `ClientSecureTradeResult` `12507`.
5. Closing the window (`ServerSecureTradeCancel` `12508`), leaving the server or 10 minutes without changes end it; the other player gets the result `false`.

The fee is a **reconstruction** (the original formula is not in the client): `value x marketTaxPercentage100 / 10000` of the "trade" config of the configBinary, value = the `itemTradeValues` of the items (+ the gold offered when the fee is in gold), at least `minTaxPerTransactionInCurrency`, flockmates use the `SameGuild` percentage; it is paid in gold or iron by one side or half each and disappears. `tradeTaxes: false` in `social.json` makes trading free, `tradeEnabled: false` turns it off. The first request of a session logs the numbers read from the config (`[TRADE] rules: ...`).

## Sale stalls (`Server\Social\SaleStalls.cs`, 0.13.0, built, not played yet)

A stall is a trading sign (`TradingStall`, prefab 20) the vendor leaves where the plane is; the pilots who pick Trade on the vendor from close by get the trade window without the vendor accepting. The client has the whole stall code (`TradeClient.TryOpenStallAt` sends `ServerOpenStall` `60871`, `CloseStall` sends `ClientCloseStall` `22615`), but the line that calls it is cut out of this build (`Update()` reads the key `System_Open_Trade_Stall` and throws the answer away), so the plugin adds a key (`StallHotkey.cs`, config `SaleStallKey`, F6) and the server adds the chat command `/stall` (`/stall close`).

1. **Open.** The server refuses when `stallsEnabled` is off, the vendor already has a stall, the vendor is not in a room (Nexus, open world, a dungeon instance) or has no live plane, the position the client sent is more than 25 units from where the server knows the plane (the server's position is used), or another stall is closer than twice `stallRadius`. The answer is a bool (the refusal reason is a chat line).
2. **Show.** The sign is a world building sent with `WorldObjects.SendBuilding` (prefab 20, the store field holds the vendor's id as the receiving client knows it: the vendor's own plane id for the vendor, the relay id for the others). It is sent to a client only after that client got the vendor's plane (`TradingStall.FindVendor()` throws otherwise) and removed when the client no longer sees the vendor.
3. **Trade.** `SecureTrade.Initiate` asks `SaleStalls.OpensTradeFor(vendor, buyer)`: with `stallAutoTrade` on, the same room and the buyer within `stallRadius` + 1.5 units, the request is accepted for the vendor and both get `ClientOpenSecureTrade`; otherwise the vendor answers as usual. The trade itself is the safe trade above.
4. **Close.** `/stall close`, the key, the vendor leaving the server, dying, changing plane or room. The client does not hear about a stall that ended because of its plane (the plugin forgets the stall when the plane object changes).

`social.json`: `stallsEnabled` (true), `stallRadius` (5, clamped to 2-30; the game's own value is 5), `stallAutoTrade` (true).

## Test

A test client (Lidgren, the client's own serializers copied from the decompiled code) logged in two players over HTTP and checked: empty friend list; create flock; taken and invalid names; search, suggestion, join, pending and accept; roster fields (`role`, `founder`, `muted_by`, `ProcId`); flock chat and whisper; friends, mutes, data of an online and an offline friend; roles, mute, kick; join a friend on the same server; refusal for an offline or unrelated player; Nexus → open world and the new plane next to the friend; persistence after a restart; founder token taken from the cargo; `/addfriend` and `/friends`.

## Not done

- Launcher: Server tab > Social (`Launcher\UI\SocialPage.cs`; it was called Friends and flocks until 0.13.0) lists the flocks and their members (read only, from `flocks.json`) and edits `social.json`. Built, not opened yet. Flocks are managed by the players in the Flock Hall, not from the launcher.
- Squads (`13500`–`13505`) and the Combat Sim flock message (`11736`) are still missing (see `CHECKLIST.md`, section 10). Spectate and follow are in `docs/admin-tools.md`.
- Friends who are only in a dungeon appear as "online" but cannot be joined.

## Founder token in the store

The game has no store product for the flock founder token (no product of its 294 mentions it), and the client cannot show a product it does not know. So `stores.json` > `products` > `store_key_eye` has `"items": ["create_flock_token"]`: the key of the Crypt of Cathulhu (a dungeon that is closed on this server) now sells the token for 750 gold. The window still shows the key's name and icon (the "Mission Plans: Crypt of Cathulhu" product); change the product id in the file to use another one. Tested: the purchase takes 750 gold, puts `create_flock_token` in the cargo and the flock is created with it.
