# Admin, debug and login tools

Last reviewed: 20/12/2026.

Compiled and checked against the client's code, **not played yet**. Code: `Server\Admin\`,
`Server\Network\AccountLogins.cs`, `Server\Enemies.Debug.cs`, hooks in `Program.Messages.cs`, `Program.Udp.cs`, `Game.Shots.cs` (commands).

Who can use what: every chat command and every client debug message goes through `network.json` `chatCommands` (`host` by default,
`everyone`, `none`); the player commands (`/leave`, `/players`, `/redeem`, `/stall`, `/friends`, `/addfriend` and `/events`) are always open.
Things that touch another player or the host's accounts (`/screenshot NAME`, `/soundall`, `/passwd`) also need the game of the host's PC. *(reviewed 21/12/2026)*

## Debug settings (`DebugSettings.cs`)

The client has a `GameServer.DebugSetting` enum and reads the float ones while it runs the player's plane (`UnitScript`): `health` 10, `speed` 3,
`turnRate` 5, `steam` 4, `damage` 1 (multiplier of the damage dealt), `damageReceivedMultiplier` 2 (0 = nothing hurts and `UnitScript.ApplyEffect` drops every status effect; `/god effects` sends 0.00001, so only the damage is gone), `epic` 12 (1 = survives with 1 HP).
`spawning` 0, `enemyMovement` 9 and `debugInfo` 11 are on/off switches of the client's own game server (`ClientSetDebugSetting` `3732`); they matter little
here because our server owns the enemies.

| Message | Direction | What the server does |
|---|---|---|
| `ClientSetFloatPlayerDebugSetting` `27395`, `ClientSetStringPlayerDebugSetting` `58246` | server → client | sent by `/debug`, `/god` and as the answer to the two below |
| `ClientClearPlayerDebugSetting` `6848` (byte setting, PeerId = Lidgren unique id) | server → client | `/debug clear` |
| `ServerSetFloatPlayerDebugSetting` `49275`, `ServerSetStringPlayerDebugSetting` `15630`, `ServerClearPlayerDebugSetting` `30792` | client → server | stored per connection and sent back to that player (the shipped client has no UI that sends them: they are the original tools) |
| `ClientSimulateLatency` `38607` | server → client | `/debug latency on\|off` (this build's client ignores it) |
| `ServerWatchAI` `19540` / `ClientReceiveAIDebug` `33683` | both | text about one enemy (type, hp, position, behavior, AI file and state, group); `/watchai [id]` also writes it in the chat. The client only stores the text |
| `ServerQuery` `45861` | client → server | the client got updates of units it never saw spawn (up to 4 ids): the enemies among them are spawned again for that player |

Settings end with the connection (nothing is saved).

## Sounds (`Sounds.cs`)

`ClientPlayAudio` `7335` carries a sound group name of the game's audio bank (MasterAudio); the client plays it once. The known names are the ones the client's own
code uses (UI, inventory, pickups, teleports, stingers: `Sounds.Known`). Any other name is sent as typed: the game plays nothing when it does not have it.
`/sound NAME|N`, `/soundall NAME|N` (host) and the map script action `"sound": "NAME"` (all players of the session; `docs/map-script.md`).

## Screenshots

`/screenshot [PLAYER]` sends `ClientCaptureScreen` `23010` (type `screenshot`, an upload id and the upload and finish URLs). The game takes a JPEG and uploads it
to `http://<server address>:<httpPort>/ozy/user_uploads/put/<id>`; it lands in `client-uploads\screenshot<name><time>.jpg` (the same upload path as the error logs).
The URL uses the address the player's game used to reach the server (`PlayerSession.ServerAddress`). The client also knows type `gif` (it saves the last seconds as a GIF and uploads it the same way, `.gif` lands in `client-uploads\`); nothing in the server sends it any more (a death clip comes from the player's game by itself: *Death clips*, below).

## GIF recorder (plugin `GifRecorder.cs`, `GifClips.cs`)

The game has no GIF editor, only a recorder (`Moments.Recorder`, a component of the Main Camera): a ring of render textures with the last 7 seconds of the picture (450 px wide, 8 frames a second, quality 50, the GIF loops), encoded by a worker thread when something asks for it. Build 201219 ships the component switched off, and `GameClient.Recorder` returns null while it is off, so the *Capture GIF* key (Rewired action 72, Options > Controls), the clip of a bug or abuse report and `ClientCaptureScreen` type `gif` all did nothing. The plugin switch `GifRecorder` (on; Settings > Quieter > Capture) enables the component, and the rest is the client's own code:

- It starts recording by itself when the machine can take it (graphics memory over 900 MB and more than 30 fps).
- The key saves `GifCapture-<yyyyMMddHHmmssffff>.gif` in `%USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance\` (the game never sets a save folder) and says so in the chat (*Saving GIF...*, *You can find your GIF at ...*, or *GIF save failed*).
- A bug or abuse report asks for the clip first and uploads it to the host (`bug_gif` of the report, the file in `client-uploads\`); the link is in `abuse-reports.txt` (`Admin\AbuseReports.cs`). The game deletes that file after the upload, and no `.json` is written for it.
- The game's own death GIF (`GameClient.OnPlayerPlaneDied` -> `TriggerDeathGif` 0.4 s later, gated by `global.captureAndUploadDeathGif` in the config) is not used: its clip was lost when a dungeon sent the player back to the Nexus a moment after the crash (the host's deaths never had a GIF). Since plugin 1.31.1 `GifClips.cs` makes the GIF of a death itself and `TriggerDeathGif` does nothing (*Death clips*, below); the plugin no longer touches the config flag.
- Every save goes through a prefix on `GameClient.SaveGif`. The game sets `isUserTriggeredGifCapturingRunning` before it saves and clears it only when the recorder reports a file, and `Recorder.Save` returns without a word when the recorder is not recording or has no picture yet; that left the flag set for good (the Capture GIF key dead too) and a callback waiting on `OnFileSaved` that fired later with the next clip's file. The prefix asks the recorder first (off, paused, empty): if it cannot save, the game's callback is called at once with no file and the reason goes to `LogOutput.log`. A watchdog also clears a flag that stayed set for a minute while the recorder records. A save empties the recorder and the client starts it again on the next frame (8 pictures a second), so a second death soon after another clip gets a short clip, and one in the very first moments, with no picture yet, gets none.
- The open world's hint (*Press [key] to capture a video of your combat!*) is one of the client events of the `Basic` territory, which the server already sends with its map info (`mapinfo_config.txt`). It comes up at `onceAfter_1200`, again every `repeatEvery_900` while other players are on the radar, and stops for good once the key was pressed (the once key `giffed`). Before the recorder was on, it named a key that did nothing.

## Death clips (`GifClips.cs` in the plugin, `DeathClips.cs` and `DeathClipSettings.cs` in the server)

Every death is a GIF **on the player's own PC**; the server only gets a copy when the player is on another PC.

**The player's game** (`GifClips.cs`). A prefix on `GameClient.OnPlayerPlaneDied` notes the death before the game forgets the plane record: the player's name, the plane class and its level, the kill reason, the place (`ConnectedServerRole`: `nexus`, `world`, `dungeon`, `tutorial`, `combatsim`, and the dungeon's name from `TextMachine.GetDungeonNameOrNull(ConnectedServerScenario)`) and the server (the host and port of `OZY_URL`, and whether that is this PC). The game calls `OnPlayerPlaneDied` twice for one crash; the second call, a moment later and without the plane, is left out. 0.4 s after the crash (when the game's own `TriggerDeathGif` would have run) the plugin takes the GIF itself (1.31.1): it copies every picture of the recorder's ring (`m_Frames`, the last 7 seconds) into GIF frames in one go on the main thread, releases those render textures (the recorder keeps recording into an empty ring), and a thread of the plugin encodes them with the game's own encoder (`Moments.Encoder.GifEncoder`, the recorder's frame rate, loop and quality) into `GifCapture-<yyyyMMddHHmmssffff>.gif.part`, renamed to `.gif` when whole. Nothing of it depends on the camera, a coroutine or the server switch: the game's own flow converted the pictures in a coroutine of the recorder and only then started the encoder, and its clip was lost when a dungeon sent the player back to the Nexus about 2.5 s after the crash. The login ticket and the server address are read at that moment too. Then the plugin writes `GifCapture-<time>.json` next to the GIF: `kind` (`death`, or `clip` for the Capture GIF key), `time` (UTC, the crash), `player`, `plane`, `planeLevel`, `place`, `where`, `reason`, `server`, `local`, `sent`. `LogOutput.log` says what became of each death's GIF: *Death GIF saved (size, frames)* or *No death GIF:* and why (the recorder off, paused or still saving a clip of the key, no picture yet, the file could not be written). If the server is not on this PC the plugin sends a copy, from the same thread: `GET <OZY_URL>/revive/info` first (a server that does not say `"deathClips": true` gets nothing, so an older server never receives a binary body), then `POST <OZY_URL>/revive/death_clip` with the GIF as the body, the login ticket in `X-Session` and `X-Death-Age-Ms` (how long ago the plane was destroyed), and rewrites `sent` in the `.json` when the server accepts. The server is "this PC" when its address is loopback, `localhost` or one of the addresses of this PC's network cards; if the plugin cannot tell (a host name), the server answers 403 `this_pc` and the plugin marks the clip as local.

**The server** (`DeathClips.cs`). When a plane is destroyed (`Game.RecordDeath`, only for the kill reasons that really destroy: `ReasonDestroy`; plane swaps and disconnects do not count) `DeathClips.Died` runs before the account loses the plane and notes a snapshot for that login session, for three minutes: the player, the plane (`ProgressionData.ClassDisplayName`) and its level, the pilot rank, the place (`PlayerStatus.PlaceOf`) and its name, the kill reason and the last position. A game on the host's own PC is left out, and so are the Combat Sim and the Training Grounds unless `combatSim` / `tutorial` are on. The server never asks for a clip. `POST /ozy/revive/death_clip` (`Program.Http.cs` -> `DeathClips.ReceiveAsync`) is answered with a small JSON: 200 saved, 401 no login session (`X-Session` unknown), 403 `this_pc`, 404 `no_recent_death` (nothing waiting: practice room, an older death, a second clip of the same death), 413 over `maxClipMegabytes` (declared length or counted while reading), 415 not a GIF (the first three bytes must be `GIF`), 503 `enabled: false`. With several deaths waiting, the one closest to "now minus `X-Death-Age-Ms`" (within 15 s) takes the clip, and a death takes one clip. The file is written as `<id>.part` and moved when whole.

Files, in `death-clips\` (a player folder: git-ignored, left out of the release zip, kept by the launcher's self-update): `<id>.gif` and `<id>.json` (`id`, `time` UTC, `player`, `plane`, `planeLevel`, `pilotLevel`, `place`, `where`, `reason`, `x`, `y`, `bytes`, `description` as *John Doe died in the Bomb Factory at level 12*; a Combat Sim death has `place` `combatsim`). After each save the oldest clips beyond `keepClips` or older than `keepDays` are deleted, with their `.json`.

`death-clips.json` (host settings, created on first start with its comments, read again when it changes): `enabled`, `maxClipMegabytes` (8), `keepClips` (300), `keepDays` (30, 0 = no day limit), `combatSim` and `tutorial` (off: practice). `GET /revive/info` (at the root and under `/ozy`) says `deathClips` (the `enabled` value) so the games know whether to send.

**The launcher.** *Client > GIFs* (`Launcher\UI\GifsPage.cs`) lists the GIFs of this PC's game: deaths and clips, any server, with play, save a copy, open the folder and delete (to the Recycle Bin). *Server > Deaths > Death clips* (`Launcher\UI\DeathClipsPage.cs`; the Deaths page has a second tab, *Discord*, below) lists the deaths of every player: the copies in `death-clips\` and the host's own game's deaths on this server (`kind: death`, `local: true` in the game's folder), read in place and never copied; a death of the host's own game is deleted on *Client > GIFs*. Both share `GifLibrary` (the two folders), `GifLibraryView` (list, picture and details) and `GifView` (the animated GIF, read from memory).

Needs, on the player's side: the Quieter plugin with *Record GIFs of the game* on and a PC that records (graphics memory over 900 MB and more than 30 fps, the client's own check). A server without those players still works: no copy arrives.

**Discord.** Every death, with its GIF when there is one and as text when there is not, can be posted to a channel through the host's own webhook (`discord.json`, the launcher's *Server > Deaths > Discord* tab with the guide to make the webhook): `docs/discord-deaths.md`. `DeathClips.Died` hands each death to `DeathDiscord` and `ReceiveAsync` hands it each GIF it saves.

## Server statistics (`ServerStats.cs`)

Every turn of the update loop of each game server (Nexus, tutorial, dungeon, world) is timed. `/stats` shows, per server: connections, turns per second, average and maximum work time,
the worst one, packets and bytes, plus uptime, memory, threads and GC count. `/serverstats on` makes the server send `ClientReceiveServerStats` `59268` every half second
(frame number, longest turn of that half second, update time, average, 0, "a garbage collection happened"); the game draws it in its server time chart when
**Options > debug display** is on.

## Inventory audit (`InventoryAudit.cs`)

Every accepted inventory change has an audit id (`InventoryStore.NextAudit`) that goes back to the client. The client reports what it did in `ServerAuditInvAction` `61999`.
A report fails when its id was never given out (id ≥ the account's next id) or when the same id arrives twice in one connection. Failures go to the log (`[AUDIT]`) and the count goes to
the client in `ClientOnAuditChange` `23009` (this build's client ignores it). `/audit` shows the counts and the last actions. The audit of buffs (`ServerAuditBuffAction`) is not checked.

## Accounts with username and password (`AccountLogins.cs`)

A game opened without Steam (Quieter plugin 1.27.0) always uses the game's username and password screen. `network.json` `"passwordLogin": true` (default false) is only the extra switch for Steam players. The game's Ozy API:

| Route | Answer |
|---|---|
| `/user/login` with `steam_ticket` | as before when the Steam ID has an account; with `passwordLogin`, `400 {"errors":["user_missing"]}` when it has none: the game opens its register screen |
| `/user/create` (username, password, e-mail, `steam_ticket`) | creates the account (of the Steam ID when there is a ticket, otherwise `user_<name>`) and logs in; errors `username_invalid`, `password_invalid` (4 to 64 characters), `username_duplicate` |
| `/user/login` with username and password and no ticket | the account of that username, with or without `passwordLogin`; errors `user_missing`, `password_wrong`, `username_invalid` |
| `/user/change` (`old_password`, `new_password`) | needs the `X-Session` of the account |
| `/user/reset_request`, `/activation/*` | empty answer; the reset only logs a line (there is no e-mail server): the host uses `/passwd NAME PASSWORD` |
| `/msg_interface_config` | empty broker settings (the game never calls it) |

Credentials: `accounts\<key>\login.json` (username, salt, PBKDF2-SHA256 hash with 100,000 rounds, e-mail). A register with no Steam ticket is the account `user_<name>`. Passwords never reach the log (`MessageLog.Redact`).
The Steam build hardcodes Steam login (`ExternalAuthServiceSteam.IsActive` is always true). The plugin turns that off when Steam did not start, skips the relaunch through Steam, and the game shows its own login screen. With Steam running, login stays the Steam account. `-loginas` and `-password` still fill that screen. Off with `Fixes` / `PasswordLoginWithoutSteam`. Not played yet.

## Pilot XP into currency

`PlaneRetirement.PayCurrencyForPilotXp`: `floor((1 - realTimePlaneXPProportion) × unpaid pilot score) / pilotXpPer1Currency` of `pilotXpCurrencyId`, from
`pilotXpCurrencyAwardThreshold` on (the three come from the game's `configBinary`). Paid when a plane is retired and when it is destroyed (with permadeath off a plane that falls again only
pays the part it had not paid yet). The client shows `ClientNotificationGiveCurrencyForPilotXp` `54391`. `docs/progression.md`.

## Spectate and follow (`Spectate.cs`, `Enemies.Spectate.cs`; built, not played yet)

`/spectate` and `/follow NAME` are the game's own commands: the client turns the camera loose from the plane (and hides the corner HUD) once the server says yes, moves it with the arrow keys or the right mouse button, and follows a unit once the server gives its id. In the original server every one of these answers was empty (always "no" and 0), so the feature is the camera plus what the server owes it: the units around the viewpoint.

| Message | What the server does |
| --- | --- |
| `ServerSpectate` `17500` (RPC, bool) | Yes for whoever may use the chat commands (`network.json` `chatCommands`), no otherwise. The viewpoint starts at the plane. |
| `ServerMoveViewpoint` `34455` | Keeps the new viewpoint of the player (a position within 8000 units). |
| `ServerViewpointFollow` `14265` (RPC, id) | Finds the target: your own plane, a player of the same server by name (`PlayerRelay.FindPlayerByName`), or an enemy by short id or unit name (the nearest one to the viewpoint). Answers the id this client knows the unit by (0 = not found) and then follows it every tick. |
| `ServerCreateViewpointUnitAtPosition` `3276` / `ServerRemoveViewportUnit` `3761` | A dead pilot keeps a viewpoint where the plane fell, until the next plane is chosen. |

The viewpoint replaces the plane position where the server decides what a player sees: the enemy view radius of the open world (`Enemies.Interest.cs`) and the room view of the dungeons (`DungeonServer.Tick.cs`, `UpdateEnemyView`). The spectator's own plane stays in the world and can be hit (the client keeps flying it): use `/god` or spectate in the Nexus.

## Abuse reports (`AbuseReports.cs`, `QuieterPlugin\AbuseReportRelay.cs`; built, not played yet)

The friend list's Report button (cheating, chat, other) calls `ErrorTrackingIntegration.SendAbuseReport`, which posted the report to a Sentry project of the original developer. The plugin (config `AbuseReportsToHost`, on) replaces that call: it posts a JSON body (type, the reported player and account, the reason, the links to the log and the clip, the last 30 chat lines with the colour tags removed) to `<server>/ozy/revive/abuse_report` with the session ticket in the `X-Session` header, on a worker thread (8 s timeout). Nothing is sent to Sentry any more: since plugin 1.46.0 no error or report of the game leaves for it (`QuieterPlugin\NoCrashUploads.cs`), so with the option off a report reaches nobody.

The server (`Program.Http.cs` routes it before the login code) writes a readable entry to `server\abuse-reports.txt` and a `[ABUSE]` line to the log. The reporter comes from the ticket (`PlayerSessions.ByTicket`); a report with no known ticket is kept and marked unverified. Limits: 64 KB a report (413), 8 reports per address in 10 minutes (429), a body that is not JSON (400). The file is not read by the server again: it is the host's inbox. Server tab > Monitor > Abuse reports shows it: a list (newest first) with a filter by kind, the whole entry of the selected report, Copy report, and buttons that open the file and its folder. The page reloads when the file changes.

## Console commands

The launcher (Server tab, Console page) and a terminal can run the chat commands above for a player (`/maxstats` is refused: it only works typed in the game's chat). The Console page lists every server command, what it does and each of its arguments; a click puts the command in the box. `Server\Admin\ConsoleCommands.cs` reads lines from the standard input (`NAME<TAB>/command`, `*<TAB>/command` for everybody, `/command` for the game of this PC; `/players` lists who is online) and queues the command for the UDP server each player is connected to; the loop of that server runs it with `Game.RunCommand`, as the player, ignoring `chatCommands`. Each run is a `[CONSOLE]` log line.
