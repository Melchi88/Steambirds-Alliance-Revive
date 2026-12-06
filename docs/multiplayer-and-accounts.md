# Multiplayer, per-player accounts and the launcher

Login, accounts and relay below. The current launcher is **0.11.2** (released 05/12/2026); the section on screens stops at 0.5.0, and what came later is in `Launcher/README.md` and in the notes `docs/update-notes-0.6.0.md` onward. Server **v11** and launcher **0.3.0** (16/11/2026, tested on 22/11 with two PCs), reviewed on 29/11/2026. What exists: several PCs join the same server, each player with their own account, and the players see each other in the Nexus, the open world and the dungeons (`PlayerRelay`; the tutorial stays private). What does not exist: server switching between different hosts, a player limit per dungeon and a queue. Friends and flocks are in `docs/social.md`; the open world is in `docs/open-world.md`.

## Login flow

1. The launcher opens the game with `OZY_URL`:
   - **this PC**: `http://localhost:<httpPort>/n/<name in hex>/ozy` + `-connecttolocal` (and `-connecttolocalport <nexus>` if the Nexus is not 1111);
   - **another PC**: `http://<ip>:<httpPort>/n/<name in hex>/ozy`, **without** `-connecttolocal`. Without that argument the client does `LoginAndThenJoinNexus`: it uses the `procs` of the login and, with a single Nexus in the list, joins it (`GameClient.PickPreferredNexus`).
   - The `/n/<hex>` prefix is only sent when the server says `acceptsPlayerName` in `/revive/info` (old servers do not recognize the path).
2. `POST /ozy/user/login` arrives with `{"username":null,"steam_ticket":"<hex>_386010","session_guid":"<deviceUniqueIdentifier>"}`.
   - **Account**: the SteamID64 comes from bytes 12–19 of the Steam session ticket (GC token block: uint32 20, uint64 token, uint64 SteamID, uint32 time). Key `steam_<SteamID64>`; without a ticket, `pc_<hash of the session_guid>`; without both, `ip_<ip>`. The ticket is not validated with Steam (it would need a Web API key).
   - **Name**: the one in the path (`Network\PlayerNamePath.cs`), else the one saved in the account, else `Pilot <last 4 digits>`.
   - **Server address for that player**: the host of the `OZY_URL` they used (header `Host`): typed IP, found in the search or `localhost`. It goes in the `procs` (ips) and in every server switch.
   - Reply: `userid` = the account's accountId, `sessid` = new session (hex of 16 bytes), `procname` = server name, real `players_connected`/`players_max`.
3. UDP `ServerSetSessionTicket(sessid, version, username)`: links the connection to the session (`Network\PlayerSessions.cs`). Unknown session → last login from the same IP → else account by IP.
4. `/ozy/user/self` and `/queue_check` find the session through the `X-Session` header.

## Accounts (`Server\Accounts.cs`)

- One folder per player: `accounts\<key>\account.json` (with `Key`, `Name`, `SteamId`, `CreatedAt`, `LastAccess`), `inventory.json`, `acceptances.json` and, depending on use, `store.json` (purchases, `docs/stores.md`) and `social.json` (friends, `docs/social.md`). The `accounts\` folder stays out of git.
- The old single account (`account.json`, `inventory.json`, `acceptances.json` in the server root) is **no longer migrated** since 22/11 (the compatibility layer was removed).
- **Account scope**: the rest of the server calls `Accounts.X()` / `InventoryStore.Read/Change` without saying the account. The account is the one of the current scope (`AsyncLocal`):
  - `Program.Udp.cs` opens the scope with the connection of each message; the welcome and the disconnection too;
  - the server switches (`Program.Transfers.cs`), `PilotProgression.EnemyKilled/PlaneDestroyed`, `LootDrops.EnemyKilled`, `InventoryHandler.PlaneDestroyed`, `DungeonServer.LeaveToNexus/MarkFinished` and the tutorial open their own (they are also called by the update loops).
  - Without a scope: the account of the only player online; with none or several, a temporary account that does not save, and the log warns once which method had no scope (`[ACCOUNT] WARNING: ...`). That warning in the log is the sign of a path that needs a scope.
- `PilotProgression.Start` now only loads data; what was per account (starting rank of a new pilot, levels, unlocks) became `PilotProgression.PrepareAccount()`, called once per account at login. The inventory of each account is read on first use (`InventoryStore.Current`), already with the inventories of the planes and the initial state.

## Network (`network.json`, `Network\ServerNetworkSettings.cs`)

| Key | Default | Note |
|---|---|---|
| `serverName` | Steambirds server | launcher list and `procname` |
| `allowOtherPlayers` | true | HTTP on `http://*:<port>`; false = `localhost` and UDP refuses other PCs. Changes on restart |
| `showInServerSearch` | true | answers the search of the launchers of other PCs |
| `maxPlayers` | 16 | checked in the Nexus `ServerSetSessionTicket` (distinct accounts online); whoever goes over gets `Disconnect("Server full")` |
| `chatCommands` | everyone | `everyone`, `host` (only the game on the host's PC) or `none`; `/leave` and `/players` always |
| `welcomeMessage` | "" | extra chat in the Nexus |
| `passwordLogin` | false | new Steam players register in the game (name, e-mail, password); accounts that already exist keep entering through Steam. A game opened without Steam always uses username and password, either way (plugin 1.27.0, account `user_<name>`). `/passwd NAME PASSWORD` (host) resets a password. PBKDF2 hash with salt in `accounts\<key>\login.json` (`Network\AccountLogins.cs`). Not played |
| `httpPort` / `nexusPort` / `tutorialPort` / `dungeonPort` / `worldPort` / `combatSimPort` / `searchPort` | 6443 / 1111 / 1112 / 1113 / 1114 / 1115 / 6444 | read at startup; a missing `combatSimPort` stays 1115; repeated UDP ports go back to the default |

- Addresses: the server keeps its own endpoints as `127.0.0.1:<port>`; `PlayerSessions.AddressFor(connection, destination)` swaps it for the address of the player's session in the server switches (`Program.Transfers.cs`) and in the portals (`WorldObjects.cs`).
- Chat: "X joined/left the server" for the others in the Nexus; `/players` lists who is online. The texts are in English.

## Server search

- UDP question to port 6444: `SBREVIVE?1 <nonce>`; reply `SBREVIVE!1 {json}` with the same fields as `GET /revive/info` (`game`, `name`, `build`, `protocol`, `players`, `maxPlayers`, `playerNames`, `httpPort`, `nexusPort`, `openToOtherPcs`, `acceptsPlayerName`, `accountsPerPlayer`) plus the `nonce` (`Network\LanDiscovery.cs`).
- The launcher (`Core\ServerBrowser.cs`, `Core\LocalNetworks.cs`) opens one socket per IPv4 adapter and sends: the network broadcast, 255.255.255.255, each IP of the ARP table (`GetIpNetTable`) and, on networks ≤ /22 that are not VPNs, every address. Radmin (26.x/8) and Hamachi (25.x/8) go by broadcast + ARP. IPs typed before are also asked directly.
- Connect by IP: `GET http://<ip>:<port>/revive/info` (5 s); an old server falls back to `/ozy/alive`.
- `GET /revive/info` (`infoVersion` 2) also brings `playerDetails`: one entry per online player with `name`, `plane` (class id), `planeLevel`, `pilotLevel`, `place` (`nexus`, `tutorial`, `world` or `dungeon`) and `where` (name of the place), built in `Network\PlayerStatus.cs`. It is what the launcher uses for the Discord Rich Presence. The UDP reply of the search does **not** carry `playerDetails` (it has to fit in a datagram). No address, account key or Steam ID leaves in this data.

## Launcher up to 0.5.0

The launcher's look was redone in 0.5.0 (header, grouped tabs Client / Server | Map editor / Enemy AI | Settings, sub-tabs). The screens from 0.6.0 onward (server chat, Play test, Discord, console commands, Nexus and tutorial maps, world tabs) are in `Launcher/README.md`. What follows describes what each part did in 0.5.0.

- **Client**: player name (empty = Steam name, read from `loginusers.vdf` and from the registry `ActiveProcess\ActiveUser`), server list (this PC + found + typed), Connect by IP, *Remove from list*, automatic search every minute. With another PC chosen, "Start the server of this PC with the game" is unchecked and grayed out (the saved preference comes back when "this PC" is chosen).
- **Download the game with Steam** (`UI\DepotDownloadForm.cs`, `Core\DepotDownload.cs`): copies the `download_depot`, opens `steam://open/console`, follows `Steam\logs\console_log.txt` (`Depot download complete` / `failed`) and the size of the `depot_386011` folder; at the end it uses the folder and creates `steam_appid.txt` (386010). Steam does not accept console commands from outside: the player pastes and presses Enter.
- **Server → Network and multiplayer** (`UI\NetworkPage.cs`): addresses to hand out (one per adapter, VPNs in bold), the firewall rule `Steambirds Alliance Revive server` for `SteambirdsServer.exe` on all profiles (`netsh` with UAC, `Core\FirewallRule.cs`) and `network.json` in the generic settings screen.
- **Server → Players → Accounts**: list of accounts (one per player), planes of the selected one, edit (double click) and remove (deletes the account folder, with a copy in `_backup`); **New accounts** sets the initial state of new accounts.
- **Settings → Server**: search port (6444).
- `Build launcher.ps1`: the `accounts` folder is never copied to dist (dist keeps its own accounts).

## Multiplayer relay (17/11/2026; tested with two PCs on 19/11 and 22/11)

`Server\Network\PlayerRelay.cs` repeats what each player does to the others in the same "room": everyone in the Nexus forms one room and each dungeon instance is another (the tutorial stays private):

- **Plane:** SpawnUnitsBatch with `playerAuthority` = the owner's PeerId (the client only treats it as the local plane when the authority is its own PeerId) and a relay shortId (7,000,000+), the same for all observers and new for each plane (the client discards a spawn of a living shortId; it also keeps the bullet ids unique). It includes velocity (0, 0).
- **Movement:** `UpdateUnitsBatch` with position, velocity, rotation, aim and health, with the server time at the end.
- **Shots:** `GunFire` `62326` rewritten with the relay shortId; a target that is a player's plane is zeroed.
- **Exit:** `KillUnitsBatch` on death, on plane change (`ChangePlane`) and on disconnection.
- **Chat:** `ServerProximityChat` `11732` becomes `ClientProximityChat` `1612` for the others (the sender's client already shows their own line).
- **Player data:** `ServerRequestRemotePlayerData` of another online account gets `ClientReceiveRemotePlayerData` with the relay shortId.

### Adjustments after the first test with two PCs (19/11/2026; tested on 22/11)

The test showed that planes, shot animation, enemies, gates and the dungeon reset worked, but the name, the bullets and the area skills of the others were missing, and the Old Faithful's area skill did nothing:

- **Name over the plane:** the client builds the label (`RemotePlayerData.GetLabelWithFlair`) from the *name* field (`1024`) of the plane's `FieldUpdate`, not only from `ClientReceiveRemotePlayerData`. The relay now sends the account name in the spawn and in each update the owner sends with the field. The request for another account's data already worked. The burst of requests every 30 s is the client cache expiring (it asks again every frame until the reply arrives); in the 23/11 test this became ~200 replies per second (28 thousand lines in the report). Since then the server answers at most once per second for each (player, account) pair (`Game.Rpc.cs`, `OtherDataDue`) and silently ignores a request with an empty `accountId`.
- **Server switch (23/11):** if the client does not disconnect by itself within 6 s after `ClientSwitchToServer*` (a packet lost on a bad connection), the server closes the old connection (`Program.Transfers.cs`, `DisconnectIfStillHere`). For players on other PCs, if the account does not show up on the destination server within 20 s, the console shows `WARNING: ... did not arrive` with the UDP port (`WatchArrival`): it is almost always the port that was not opened on the router.
- **Friends on the radar (23/11):** the friend list now goes to the client when entering each server (`SocialHandler.PlayerIdentified`); before, it only went when the friends window opened, and the radar (arrows and colors of friends) reads that list.
- **Green markers in the open world (04/12, plugin 1.28.0):** the relay already sends every plane in the room. The client's radar only draws the green ring for every player in the Nexus; elsewhere it keeps non-squad players off it and drops anyone past `radarPlayerCutoff`. `QuieterPlugin\WorldPlayerRadar.cs` lifts that in the open world, so every player on the map is a green marker. A friend keeps the game's star and a flockmate keeps the game's other color. Not played.
- **Bullets:** `GunFire` carries the shooter's `Time.fixedTime` (local clock), and the observing client only creates the bullet when the server clock reaches that time. `ServerReceivePlayerInput` brings `clientFixedTime` and `clientChosenServerTime`; the difference is the player's clock offset (`PlayerRelay.ClockSample`) and the relay adds it to the shot time before repeating it. Without a sample, it uses the server clock.
- **Plane state:** the relay also repeats state (`128`), flags (`2048`), weapon signal (`4096`, flash and recoil) and the two effects (`8192`, `16384`).
- **Clouds for everyone:** `Game.CreateCloud` sends the cloud spawn to the owner and to the other players of the room who see their plane (`PlayerRelay.Observers`); inside the cloud options the owner goes with the id the receiver knows (own shortId or relay id). Whoever enters after the cloud was created gets it when their plane enters the room: `Game.LiveClouds.cs` remembers every live cloud with the players who got it, and `PlayerRelay.PlaneSpawned` sends the ones that player lacks, with the original start time and the owner as that player knows the plane (a cloud whose owner left the room is not sent).
- **Poison (Old Faithful):** the poison cloud only causes damage on the client that is authority of the target, and the enemies belong to the server; `Skills\CloudDamage.cs` applies `effect` of health per second (configBinary `clouds`) to the enemies inside the radius, through `Enemies.DamageArea`. The original's plane damage multiplier is not known (`CloudDamage.DamageMultiplier = 1`).

Repeated since 22/11: `TriggerOtherPlayerSkill` `65043` (`Game.SkillRelay.cs`: the trigger goes to the cloud's owner as `TriggerPlayerSkill` `65038`) and the end of bullets (`PlayerRelay.BulletHit` → `ClientKillBullet` `8267`: a player's bullet ends where it hit on the others' screens, with the owner's relay id in `BulletId`). Shots go out through `Network\GunFireBatcher.cs` since 0.13.0: queued per player and sent once per server turn, one `GunFire` `62326` or, with several, one `GunFireBatch` `62327` (the original server did the same per tick); a bullet kill sends the waiting shots first. Still not repeated: `61257`/`26781` (the state comes through `UpdateUnitsBatch`). Loot is already per player (each member rolls their own).

## Shared dungeons (17/11/2026; tested with two PCs on 22/11)

- **Entry:** `DungeonServer.PrepareSession` looks for a running instance of the same type (not finished) and the player joins it; otherwise it creates a new one. `Session.Members` holds the players; `sessions` keeps the same instance once per player.
- **State:** whoever arrives later receives the enemies, gate pieces and boss counter that already exist (`Enemies.SendStateTo`), plus the map floor as usual.
- **Enemies:** the `Enemies` instance also has several players (`Instance.Members`); spawns, updates, shots, deaths and barks go to everyone. Each enemy chases and aims at the closest living player; homing shots use the id each client knows (their own plane or the other's relay id).
- **Progress:** rooms, gates, waves and checkpoint belong to the instance (any living player nearby wakes a room). XP and loot of each kill go to all the players of the instance, each with their own bags.
- **Commands:** `/leave` takes out only whoever typed it; `/room` and `/boss` teleport only whoever typed it; `/restart` restarts the dungeon for everyone.
- **Enemy view:** in the open world each client only receives the enemies inside `enemies.viewRadius` (23/11, `Enemies.Interest.cs`); in the dungeons each client only receives the enemies of the room the plane is in (1/12, `dungeons.json` `enemyView`); the tutorial still sends everything.
- **Reset:** when the last player leaves (or disconnects) the instance and the state of the enemies are discarded; the next entry starts from scratch. A dungeon that is already completed does not accept new players.
- **Not yet:** a player limit per dungeon (the `maxPlayers` of `dungeons.json` does not block entry yet), a queue, scaling the difficulty by the number of players.
