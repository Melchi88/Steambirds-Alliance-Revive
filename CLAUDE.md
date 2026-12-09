# Steambirds Alliance Revive — CLAUDE.md

> Talk to the user (Vithor) in **Brazilian Portuguese**.
> Code identifiers, comments, READMEs, docs, update notes and maps in **English only**. The one Portuguese text of the project is the
> launcher translation (`Launcher\lang\pt-BR.json`).

## What this project is

Community revival of **Steambirds Alliance** (Unity client, original servers shut down in 2021). We rebuild the
server the client expects, as close as possible to the original game, plus a launcher and a map editor.
Maintained 100% by the community, with some additions and improvements.

- **MVP:** understand and implement every standard game feature the way it worked when the game was hosted.
- **Intermediate goal:** a base launcher published on GitHub so the community can play, change, improve and make maps.
- **Final goal:** a standalone launcher. On a PC that never ran the game it opens the Steam console with
  `download_depot 386010 386011 58813776496064724` ready to paste, places the files the game needs to log in
  through Steam, and then runs the game.
  - **Client tab:** player name, server list (LAN and VPNs such as Radmin and Hamachi), button to open the game.
    (A server list inside the game that mirrors the launcher's was dropped on 24/11/2026.)
  - **Server tab:** host a server that other players (or the host's own client) join; accounts saved on the host PC;
    XP, difficulty and other settings; accounts page (initial state of new accounts: level, items, unlocks; view,
    edit and delete accounts); choose the map file for the Nexus, the tutorial and each dungeon, with a preview;
    choose when each dungeon becomes available; world map with each player's position.
  - **Map editor:** dungeons, built from the game's own assets, exporting files the server reads, so the community
    creates many dungeon versions and hosts pick the ones they want. (The open world is edited in the Server > Open world
    tab, not in the map editor: decided on 24/11/2026.) Beside it, the Enemy AI and Formation tabs make the enemies' brains.

## Where things stand

- Version: launcher **0.14.0** (released 08/12/2026; notes `docs/update-notes-0.14.0.md`, GitHub text `docs/release-notes-0.14.0.md`; base 0.13.2 notes `docs/update-notes-0.13.2.md` / `docs/release-notes-0.13.2.md`, and 0.13.1 notes `docs/update-notes-0.13.1.md` / `docs/release-notes-0.13.1.md`, and 0.13.0 notes `docs/update-notes-0.13.0.md` / `docs/release-notes-0.13.0.md`, and 0.12.0 notes `docs/update-notes-0.12.0.md` / `docs/release-notes-0.12.0.md`, and 0.11.2 notes `docs/update-notes-0.11.2.md` / `docs/release-notes-0.11.2.md`, and 0.11.1 notes `docs/update-notes-0.11.1.md` / `docs/release-notes-0.11.1.md`, and 0.11.0 notes `docs/update-notes-0.11.0.md` / `docs/release-notes-0.11.0.md`, and `docs/update-notes-0.10.1.md` which shipped inside 0.11.0) and **0.15.0 in progress** (`docs/update-notes-0.15.0.md`), plugin Steambirds Quieter **1.34.0** (released with 0.14.0), client build
  **201219.1413**. Closed notes: `docs/update-notes-0.7.0.md`,
  `docs/update-notes-0.7.1.md` and `docs/update-notes-0.8.0.md` (full, English and Portuguese), `docs/update-notes-0.8.1.md` (short, English), `docs/update-notes-0.9.0.md` (full, English and Portuguese), `docs/update-notes-0.10.0.md` (full, English only), `docs/update-notes-0.10.1.md`, `docs/update-notes-0.11.0.md`, `docs/update-notes-0.11.1.md`, `docs/update-notes-0.11.2.md`, `docs/update-notes-0.12.0.md`, `docs/update-notes-0.13.0.md`, `docs/update-notes-0.13.1.md`, `docs/update-notes-0.13.2.md` and `docs/update-notes-0.14.0.md` (full, English only), `docs/release-notes-0.7.0.md`, `docs/release-notes-0.7.1.md` `docs/release-notes-0.8.0.md`, `docs/release-notes-0.9.0.md`, `docs/release-notes-0.10.0.md`, `docs/release-notes-0.11.0.md`, `docs/release-notes-0.11.1.md`, `docs/release-notes-0.11.2.md`, `docs/release-notes-0.12.0.md`, `docs/release-notes-0.13.0.md`, `docs/release-notes-0.13.1.md`, `docs/release-notes-0.13.2.md` and `docs/release-notes-0.14.0.md` (short, for GitHub; English only).
  When a design note and a later update note disagree, the later note is the one to follow, then the code.
- **`CHECKLIST.md` (repo root) is the source of truth**: done / partial / missing per area, and the suggested MVP order.
  It holds the **state only**, one short line per item (details go to `docs\` or the update notes: do not grow the bullets
  again, they were over 400 characters each before 29/11). It is in English since 29/11. Update it when a feature changes
  state and recompute its summary table (a bullet counts as done `- [x]`, partial `- [ ] 🟡` or missing `- [ ]`).
- Design notes per area live in `docs/` (all in English since 29/11). They are snapshots, reviewed on 29/11/2026: when they
  disagree with the code or the checklist, trust the code and the checklist, and fix the note.
  Read only the one you need:

| File | Topic |
|---|---|
| `docs/multiplayer-and-accounts.md` | login flow, one account per player, `network.json`, server search, player relay, shared dungeons (launcher screens in that note stop at 0.5.0; later screens are in `Launcher/README.md`) |
| `docs/dungeon-server.md` | dungeon server (port 1113): architecture, flow, Iron Lair / Bomb Factory test |
| `docs/dungeons-190828.md` | the 17 recreated dungeons of build 190828; what is original and what is rebuilt |
| `docs/original-game-history.md` | the hosted game's updates (2019 to 2021) from a fan guide and the fan wiki's weapon pages, checked against the game data: the final build's death rule (no permadeath), squads and their camera zoom, the hourly Meowza, where weapons dropped, gameplay videos (English) |
| `docs/dungeon-enemies-and-loot.md` | kamikaze bombs, weapon reach vs orbit distance, dungeon loot tables |
| `docs/the-dig.md` | The Dig: the drill escort on a fixed straight route rebuilt from the minimaps (03/12/2026, not procedural). The drill moves, turrets and magnet bombs hurt it, a drone heals it only after a pilot reaches that drone and spends its own health, and its death fails the run (English) |
| `docs/dungeon-tuning.md` | 22/11 fixes: `dungeons.json` host settings, Mission Transport, 4x smaller maps, bullet limit, chain reaction, Nexus collision |
| `docs/items-and-loot.md` | items, authoritative inventory, loot bags, workshop, bit-alignment fix |
| `docs/progression.md` | plane and pilot XP, permadeath, skills, career rewards, `progression.json` |
| `docs/map-format.md` | map JSON format, coordinates, dungeon fields, `Maps.cs` |
| `docs/map-script.md` | the `script` section of a map: spawns, rules, conditions, actions, `/step` jumps; engine `Server\Scripting\` (English) |
| `docs/nexus-rebel-city.md` | Rebel City (Nexus) rebuild, buildings, docking, client uploads |
| `docs/tutorial.md` | walker tutorial (Training Grounds), ClientMapInfo, exit portal |
| `docs/procedural-dungeons.md` | procedural dungeons: the folder of rooms, the room file, the two settings files (`_dungeonassets.json` of the creator, `_dungeonhost.json` of the host), what the generator makes, fog of war, the launcher tools (preview, settings form, room editor) and the release (English) |
| `docs/redeem-codes.md` | redeem codes: the host's `redeem-codes.json` (rewards, uses, dates), `redeemed-codes.json`, `/redeem` and the Options button (`Server\Codes\`) (English) |
| `docs/enemies.md` | enemy AI protocol, scripted enemies, chat commands |
| `docs/enemy-ai.md` | Enemy AI editor: AI/behavior files (`Server\ai`), shared core `Shared\EnemyAi`, launcher tab and simulator (English) |
| `docs/enemy-ai-ux-redesign.md` | the redesign of the Enemy AI and Formation tabs (07-08/12/2026, 0.14.0): inventory of every control, the layout, the screens before and after, the controls and files as built (English) |
| `docs/stores.md` | stores: shelves, `ClientReceiveStoreContent` bytes, purchase, slots, `stores.json` (English) |
| `docs/quests.md` | quests: what the game data has (Pub quests, world-boss quests, bounties, daily reward, missions), the quest messages, the Pub quests (`Server\Quests\`, `quests.json`) and the plan for the rest (English) |
| `docs/crafting.md` | Workshop crafting: recipes are quests (`Quests/quests_crafting`), rebuilt outputs, quest messages, ingredients and where they dropped, `crafting.json` (English) |
| `docs/open-world.md` | open world (`Basic`, port 1114): map generator, regions, enemy spawn sites, carriers, boss arenas, island mission, event bosses, `world.json` (English) |
| `docs/scheduled-events.md` | the game's event calendar: announcements, `/events`, weekday double XP, `progression.json` > `events` (English) |
| `docs/social.md` | friends, flocks (Flock Hall), whispers, flock chat, teleport and "Join Server", `social.json`, `flocks.json` (English) |
| `docs/admin-tools.md` | admin and debug tools: debug settings, sounds, screenshots, the GIF recorder and death clips, server stats, inventory audit, password accounts (English) |
| `docs/discord-deaths.md` | Discord feed of the deaths: the host's webhook, the sentence, the GIF or text-only post, the guide in Server > Deaths > Discord, how the webhook address (a password) is kept out of releases, git and backups (English) |
| `docs/update-notes-0.5.0.md`, `docs/release-description-0.5.0.md` | release notes of 0.5.0: full (English and Portuguese) and the short GitHub text |
| `docs/update-notes-0.6.0.md`, `docs/release-notes-0.6.0.md` | release notes of 0.6.0: full (English and Portuguese) and the short one for GitHub |
| `docs/update-notes-0.7.0.md`, `docs/release-notes-0.7.0.md` | release notes of 0.7.0: full (English and Portuguese) and the short one for GitHub |
| `docs/update-notes-0.7.1.md`, `docs/release-notes-0.7.1.md` | patch 0.7.1: full (English and Portuguese) and the short one for GitHub |
| `docs/update-notes-0.8.0.md`, `docs/release-notes-0.8.0.md` | 0.8.0, released 27/11/2026: full log (English and Portuguese) and the English GitHub text |
| `docs/update-notes-0.8.1.md` | patch 0.8.1 (27/11/2026): short log, English |
| `docs/update-notes-0.9.0.md`, `docs/release-notes-0.9.0.md` | 0.9.0, released 29/11/2026: full log (English and Portuguese) and the English GitHub text |
| `docs/update-notes-0.10.0.md`, `docs/release-notes-0.10.0.md` | 0.10.0, released 01/12/2026: full log and the GitHub text (English only) |
| `docs/update-notes-0.10.1.md`, `docs/release-notes-0.10.1.md` | 0.10.1, shipped inside 0.11.0, not a separate release: full log and the short slice (English only) |
| `docs/update-notes-0.11.0.md`, `docs/release-notes-0.11.0.md` | 0.11.0, released 04/12/2026: full log and the GitHub text (English only) |
| `docs/update-notes-0.11.1.md`, `docs/release-notes-0.11.1.md` | 0.11.1, released 04/12/2026: full log and the GitHub text (English only) |
| `docs/update-notes-0.11.2.md`, `docs/release-notes-0.11.2.md` | 0.11.2, released 05/12/2026: full log and the GitHub text (English only) |
| `docs/update-notes-0.12.0.md`, `docs/release-notes-0.12.0.md` | 0.12.0, released 05/12/2026: full log and the GitHub text (English only) |
| `docs/update-notes-0.13.0.md`, `docs/release-notes-0.13.0.md` | 0.13.0, released 06/12/2026: full log and the GitHub text (English only) |
| `docs/update-notes-0.13.1.md`, `docs/release-notes-0.13.1.md` | 0.13.1, released 07/12/2026: full log and the GitHub text (English only) |
| `docs/update-notes-0.13.2.md`, `docs/release-notes-0.13.2.md` | 0.13.2, released 07/12/2026: full log and the GitHub text (English only) |
| `docs/update-notes-0.14.0.md`, `docs/release-notes-0.14.0.md` | 0.14.0, released 08/12/2026: full log and the GitHub text (English only) |
| `docs/update-notes-0.15.0.md` | 0.15.0, in progress: full log (English only) |
| `docs/recomplauncher.md` | RecompLauncher support: `recomplauncher.json`, the setup step `SteambirdsGameFiles.exe --prepare`, the release layout (`server\defaults\`), what is not met yet (English) |
| `docs/adding-content-to-the-release.md` | how maps, rooms, AI, loot tables and settings get into the release zip, how to make a map the default, what reaches existing installs (English) |
| `docs/radmin-vpn-guide.md` | player-facing guide: install Radmin VPN, join the `Steambirds_Revive` network, host or join a server (English) |

## Repository layout

- `Server\` — the server (.NET 8: ASP.NET for the HTTP "Ozy" API, Lidgren UDP for "Copper"). Project `SteambirdsServer.csproj`.
  - Folders by topic: `GameData`, `Progression`, `Items`, `Dungeons`, `World` (open world), `Network`, `Planes`, `Skills`,
    `Social` (friends, flocks, teleport), `Stores`, `Crafting` (Workshop recipes), `Quests` (Pilot's Pub quests; `PlayerQuests.cs` is the only sender of `ClientReceivePlayerQuests`), `Scripting` (map script engine), `Admin` (debug settings, sounds, screenshots, server stats, inventory audit).
    Top-level files: `Program*.cs` (`Program.cs` startup and `Main`, `Program.Transfers.cs` server switches and plane spawn,
    `Program.Messages.cs` host messages, `Program.Udp.cs` network loop, `Program.Http.cs` login), `Game*.cs` (client messages,
    split by topic), `Enemies*.cs` (AI, waves, view radius, guns), `Tutorial*.cs` (walker tutorial session; its script is in the map file), `Maps.cs` (map files), `Scripting\` (map script engine: `MapScript.cs` format + check, `MapScriptRunner*.cs` runner),
    `Accounts.cs`, `PlayerData.cs`, `Ground.cs`, `MapInfo.cs`, `Nexus.cs`, `WorldObjects.cs`, `PlaneSpawn.cs`, `ScreenEffects.cs`,
    `CopperReader.cs`, `MessageCatalog.cs`, `MessageLog.cs`.
  - Host configs (`Server\*.json`, with comments, reread when they change): `progression.json`, `items.json`, `enemies.json`,
    `dungeons.json`, `world.json`, `network.json`, `stores.json`, `social.json`, `crafting.json`, `quests.json`, `redeem-codes.json`, `death-clips.json` (created with defaults on first start; the copy of the GIF of a death of a player on another PC goes to the `death-clips\` folder, `Server\Admin\DeathClips.cs`). `discord.json` (the Discord feed of the deaths: the host's webhook address; written only by the launcher, never created by the server, git-ignored and never released; `Shared\Discord\`) and `discord-status.json` (the server's note of the last post) are the two host files that never ship. `unit-origins.json` is a launcher setting the server ignores (Settings > Units: what the unit pickers list; `docs/enemy-ai.md`).
    `flocks.json`, `world-map.json` and `world-live.json` are written by the server (gitignored).
  - Procedural dungeons: `procedural_dungeons\<dungeon>\` (`_dungeonassets.json` + `_dungeonhost.json` + the rooms by type; `docs/procedural-dungeons.md`); the generator and the assembler are in `Shared\Procedural\`.
  - Maps: `maps\*.json` (format: `docs/map-format.md`, all field names in English). Loot: `loot_tables\`. Enemy AI: `ai\`
    (`brains\`, `behaviors\`, `formations\`). Brains and formations use the same folders: `generic`, `world` (the formation list
    also groups world files by biome) and `dungeons\<name>`. The Ambassador fight is `brains\world\ambassador*.json` (phase summons,
    not a birth formation). `formations\world\ambassador_body.json` is an optional glued body and is not bound to that AI.
    Place `follow` is a slot offset the piece flies toward, aiming at an area around the point and allowed to stop there (the Sergeant Pup pods); `slot` and `chain`
    stay bolted to the leader. A formation link (shield, kill everyone in the formation, unshield, heal) is one row of the Links
    tab. Summon amount 0 spawns nothing.
  - Game data exported by the plugin (gitignored, copied from the game): `data\`. Item catalog written by the server: `catalog\`.
  - Accounts: `accounts\<key>\` (gitignored). Chat messages of the client: `Game*.cs`; message IDs: `MessageCatalog.cs`.
- `Launcher\` — WinForms .NET 8 launcher (0.14.0): it opens on a welcome page with nothing loaded (whether this launcher is current, and the notes of the latest release, with a newer patch when one exists) and two big header buttons, **PLAY** (builds the Client and
  Server tabs) and **CREATE** (builds the editors: Map editor, Room editor, Enemy AI, Formation, and the Units page of Settings); a group that was opened never goes back to a
  button. Tabs are found by key (`MainNav.Select("ai")`), never by position, and a page that links to an editor only shows the link once CREATE was opened
  (`LauncherContext.CreateLoaded`). Creating assets (maps, rooms, AI) and using them to run a server are kept apart: nothing in the Server tab creates content (a procedural dungeon's host settings are in Server > Maps and dungeons > Procedural; its rooms, look and base unit types are in the Room editor tab).
  `Core\`, `UI\` (screens) with `UI\Controls\` (themed controls), `Editor\` (map editor tab, which also edits one room of a procedural dungeon: room mode),
  `EnemyAi\` (Enemy AI tab and simulator, Formation tab), `lang\` (English is the default; `pt-BR.json`, `_template.json`).
  F1 on Enemy AI and on Formation opens the help of that tab (`AiHelp`, `FormationHelp`). The Enemy AI tab lists units on
  the left (the same folders and filter as the unit picker; a unit with its own AI is green, one with no AI file is another color) and the AI picker in the context bar at the top lists the AIs of the selected unit (both tabs were redesigned on 08/12/2026: `docs/enemy-ai-ux-redesign.md`).
  Rename is in the Edit menu and on the file's pencil; F2 renames what has the focus (a generic AI stays protected). Formation choices (place, motion, rule, holds while) show a plain name and
  a line under the list that says what the current choice does; fields that choice does not read are hidden or gray (Settings > General > Editors). On Server > World
  map > Enemies of each biome, Formation, AI and Amount are edited on the enemy's row. Formation is the column before AI;
  choosing one turns the other cell off, and a formation overrides an AI picked for that unit. The formation list is only
  formations whose leader is that unit, and the AI list is the ones made for that unit plus the generic ones.
  Docs: `Launcher\README.md`, `Launcher\Editor\README.md`, `Launcher\lang\README.md`.
- `Shared\EnemyAi\` — enemy AI core (file formats, runtime, flight, gun aim, simulator, formation files and motion, and the gun
  config catalog `AiGunConfig.cs`: per-mount spread, sprinkler and sync data read from the game's configBinary, through the adapters
  `Server\GameData\GunConfigNode.cs` and `Launcher\Core\GameData\GunConfigNode.cs`), compiled into **both** `Server` and `Launcher`
  (`<Compile Include="..\Shared\EnemyAi\*.cs">`). The AI files themselves live in `Server\ai\` (format: `Server\ai\README.md`).
  The title of an AI, behavior or formation is its **file name** (the id): the `name` inside the file is rewritten to match, and Rename
  (F2) in the Enemy AI and Formation tabs also rewrites every reference (maps, `world-enemies.json`, other AIs and formations:
  `Launcher\EnemyAi\AiReferences.cs`, `Launcher\Core\JsonStringRefs.cs`).
- `Shared\Defaults\` — `SettingsDefaults.cs`, compiled into `Server`, `Launcher` and `GameFiles` too: creates in `server\` the files of
  `server\defaults\` (the release zip's host settings, maps, rooms, AI files and loot tables) only when they are missing, so an update never
  replaces what the player made or changed; data files are given once (`defaults-delivered.txt`), so a deleted one stays deleted.
  A dungeon a release adds to `dungeons.json` is inserted into the host's own `dungeons.json` too, once (`DungeonListDefaults.cs`).
- `Shared\Codes\` — `RedeemCodeRules.cs`: how a redeem code is normalized (spaces, case, 64 characters) and how its dates are read, compiled into `Server` (checks a typed code) and `Launcher` (Server > Redeem codes validates the codes it saves), so the two cannot disagree.
- `Shared\Maps\` — `DungeonBuildings.cs`: which buildings a dungeon map may place (only the storage carrier, prefab 21), compiled into `Server` (it sends the carrier) and `Launcher` (the map editor places and checks it), so the two cannot disagree.
- `Shared\Discord\` — the Discord feed of the deaths: `DiscordWebhook.cs` (address check, masking, the request), `DiscordDeathText.cs` (the sentence template) and `DiscordSettings.cs` (`discord.json`), compiled into `Server` (posts every death) and `Launcher` (Server > Deaths > Discord: the guide, the test message, the form), so the two cannot disagree (`docs/discord-deaths.md`). **`discord.json` holds the host's webhook address, which is a password:** it is git-ignored, never in a release zip, in `server\defaults\`, in `recomplauncher.json` `saves` or in `dist`, and never sent to a player; keep it that way for `discord-status.json` too.
- `recomplauncher.json` (repo root) — manifest of RecompLauncher (`docs/recomplauncher.md`); `Build launcher release.ps1` copies it to the
  top of the zip. Keep it in step with the `launcher.json` keys it writes and with the release layout.
- `Shared\Classes\` — `PreReleaseClasses.cs`: the unlock item of the game's pre-release plane classes (`playerclass_<id>`: the game gives Big Bird Dagger Knight's), compiled into `Server`, `Launcher` and `QuieterPlugin` (C# 7.3 for the plugin: block namespace), so the three agree (`docs/progression.md`).
- `Shared\Game\` — `BepInExConsole.cs`: keeps BepInEx's log window off (`BepInEx.cfg` `[Logging.Console] Enabled = false`), compiled into `Launcher` (before every game start) and `GameFiles` (after the BepInEx install).
- `Shared\Network\` — `NetworkFileDefaults.cs` (the default `network.json`: a new key goes there, with its comment) and `NetworkFileKeys.cs` (writes the keys an older `network.json` lacks into it), compiled into `Server` (at startup) and `Launcher` (when Server > Network and multiplayer is built), so the two add the same keys.
- `QuieterPlugin\` — BepInEx plugin for the game client (net46), kept lean since 1.31.0: only what the client alone can do (client bug
  fixes, login without Steam, abuse reports to the host, location music in `MusicFix.cs`, the GIF recorder the client ships switched off and what happens to its GIFs, a death's copy for the host included (`GifRecorder.cs`, `GifClips.cs`), the game's pre-release planes Big Bird and Angler, loaded and hidden until the host unlocks them (`PreReleasePlanes.cs`; every client of a room needs it), shots and skills in the Nexus when the host's `network.json` `nexusCombat` says so (`NexusCombat.cs`: a transpiler swaps the client's own Nexus role checks; the server side is `Server\Network\NexusCombat.cs`), and the values of the game's own config it
  sets once in `GameConfigTweaks.cs`: island mission, radar cutoff, legacy speed engines). Anything the server, a map or a game setting
  can do is not done here (the Flock Hall is the map's guild props, the radar squads come from the server, the telemetry is switched
  off by `PhantasmBinding.IsTracking`). The export mode (`GameFilesExport.cs`, `.Data.cs`, `.Effects.cs`, env `STEAMBIRDS_EXPORT`, started
  by `SteambirdsGameFiles.exe`) is the only place that writes the data files for the server and draws the editor pictures (floor pieces,
  units and the looping visual effects); a normal game session writes no file.
- `GameFiles\` — `SteambirdsGameFiles.exe` (.NET 8 console): takes configBinary, the plugin's data files and the editor
  pictures from each player's own copy of the game (installs BepInEx + plugin, opens the game once). See its README.
  `--prepare` is its mode as the setup step of RecompLauncher (progress lines, the reason last, "Already built" via `PrepareStamp.cs`).
- `Branding\` — project logo and square emblem (SVG, PNG, ICO), our own drawing in the style of the original logo.
  Generated by `tools\make_logo.py` (Pillow only); see `Branding\README.md`. Never copy the game's own logo into the repo.
- `tools\` — `make_logo.py` and `scale_dungeon_maps.py` (shrinks a dungeon map; refuses to scale twice) and `import_meowzadb_drops.ps1` (turns meowzaDB unit pages saved by hand into `Server\loot_tables\meowzadb\*.json`) and `make_map_maker_helper.py` (generates the catalog maps `Server\maps\map_maker_floors.json`, `map_maker_decor.json`, `map_maker_enemies.json`, `map_maker_effects.json` and `map_maker_terrain.json`: every floor piece, decoration, enemy, looping visual effect and territory, from `Server\data` and the game's configBinary; give map names, e.g. `terrain`, to make only those). The scripts that
  generated the 17 dungeon maps are gone: the `.json` files are the source now.
- `docs\` — design notes (see the table above). `Release\` — output of `Build launcher release.ps1` (gitignored).
- `decompilado\` — decompiled client (Assembly-CSharp and firstpass). Reference only, very large, gitignored:
  **search it** (`rg` / `Select-String`), never read whole folders. (On the maintainer's PC the folders are still named
  `decompilado\` and `VersoesAntigas\`; `Clean project.ps1 -RenameFolders` renames them to `decompiled\` and `OldVersions\`.
  Comments in the code may use either name. Use whichever exists.)
- `VersoesAntigas\`, `Assets\`, `Asset ripper\` — older builds and extracted assets (gitignored, not ours).
- `Chat commands.md` — in-game chat commands (the game's and ours).

## Build and verify — do it yourself after every change

The old workflow (Claude in the claude.ai chat) could not compile, so code was reviewed by hand at a high token cost.
Here you can compile: **after each change, build, read the errors, fix, and repeat until it builds.**

Quick, non-interactive compile checks (run from `C:\Steambirds`):

```powershell
dotnet build Server\SteambirdsServer.csproj -nologo -v q -clp:ErrorsOnly
dotnet build Launcher\SteambirdsLauncher.csproj -nologo -v q -clp:ErrorsOnly
dotnet build QuieterPlugin\QuieterPlugin.csproj -c Release -nologo -v q -clp:ErrorsOnly
dotnet build GameFiles\SteambirdsGameFiles.csproj -nologo -v q -clp:ErrorsOnly
```

- Build only the projects you touched.
- The plugin references the game's DLLs (BepInEx and `Steambirds_Data\Managed`) in depot 386011: `-p:GameDir=...`,
  else `STEAMBIRDS_GAME`, else `<Steam>\steamapps\content\app_386010\depot_386011` (Steam folder from the registry),
  else `C:\Program Files (x86)\Steam\...`. On the maintainer's PC that is `C:\...`; other PCs may have it elsewhere (e.g. `D:\Steam`).
- If the server build fails because a file is locked (MSB3027 / MSB3021), the server is running: ask the user to stop it.
- Duplicate `.cs` copies (`Name-1.cs`, `Name (1).cs`, `Name - Copy.cs`, or the same file in two folders, such as
  `LootDrops.cs` in the root and in `Items\`) break the build with CS0101 / CS0111. Never leave copies behind.

The user's scripts are **interactive** (`Read-Host`). Do not run them yourself unless the user asks, or the session hangs:

- `Build launcher.ps1` — publishes server and launcher (self-contained) into `Launcher\dist`, copies maps, data,
  configs and the plugin. Log: `Launcher\build\build.log`. Maps, rooms, AI files, loot tables and settings are only **created**
  in `dist\server`, never replaced (they may be the user's work; the build lists the ones that differ): when a data file of
  `Server\` changes and the user has to test it, apply the change to the dist copy too, after a backup in `dist\server\_backup`,
  and never over a file the user edited. Only the generated `data\` and `catalog\` and the READMEs still follow the newer file.
- `Build plugin.ps1` — builds the plugin and copies it into the game's `BepInEx\plugins`.
- `Build launcher release.ps1` — builds `Release\SteambirdsLauncher-<version>-win-x64.zip` for GitHub Releases (launcher,
  server, `SteambirdsGameFiles.exe`, plugin, `recomplauncher.json`, host settings and data folders in `server\defaults\`; refuses to zip game files,
  accounts or logs). Before the build it lists how `Launcher\dist\server` differs from `Server\` (maps, AI, loot tables, procedural dungeons, host settings) and which of those files git has not committed. A new host settings file of `Server\` has to be added to `$hostSettingFiles` in the script.
- `Push to GitHub.ps1 "message"` — commit on `main` and push `main`. If another branch is checked out, it switches to `main` first and refuses to run while that branch has commits `main` does not. It never creates or pushes another branch.
- `Clean project.ps1` — removes build output, logs, duplicate copies and other garbage (`-WhatIf` only lists them).

The server is run and the game opened from the launcher (Server and Client tabs; the old `Run server.ps1`, `Run game.ps1`
and `Build server release.ps1` were removed; some code comments still mention them). Server output and game logs go to
`Launcher\dist\logs\` and, on stop, to `server-report.txt` (large: search it instead of reading it all). `Launcher\dist` is
the testing copy (it holds the maintainer's accounts and game data: never share it; the release zip is the shareable one).

In-game testing is done by the user. When they report a test, read `server-report.txt`,
`Launcher\dist\logs\` and `Player.log` with targeted searches.

## Rules

- **English only** for identifiers, comments, logs, READMEs, `docs\`, update notes and maps (the ids, names and notes inside them too).
  The one Portuguese text of the project is the launcher's translation (`Launcher\lang\pt-BR.json`). The update notes of
  0.5.0 to 0.9.0 keep the Portuguese half they were released with; from 0.10.0 on they are English only. There is no
  compatibility layer for the old Portuguese names: files, folders, map fields and plugin data written by older versions are not read.
  Every launcher text goes through `L.T(...)` / `L.F(...)` and needs its entry in `pt-BR.json` and `_template.json`.
- Split different parts of the project into different files so each one can be maintained on its own. Don't grow big
  files (`Enemies.cs`, `Game.cs` and the like are split into `partial` files by topic): read only the ranges you need.
- Maps and game content go in data files, never hardcoded (map editor, community dungeons). Map field names are in
  English (`floor`, `decor`, `buildings`...).
- Launcher: workflows and editors are tabs, sub-tabs and drop-downs, not windows (only short confirmations and small pickers are dialogs). Creator tools
  (CREATE) and host tools (Server) stay apart: a settings file is either the creator's or the host's (`_dungeonassets.json` / `_dungeonhost.json`).
- Launcher: a feature that does not exist yet in the game/server still gets its menu, greyed out and disabled. New screens use
  the themed controls (`UI\Controls`, `Ui.*`) so they follow the dark and light themes, and no picture or icon of the game.
- Stay as close as possible to the original game. Anything rebuilt without original data must be documented as a
  reconstruction and, when it makes sense, be configurable by the host.
- Never commit game files (assets, DLLs, `configBinary`, decompiled code); `.gitignore` covers them.
  Commit / push only when the user asks.
- Write complete changes in place, then tell the user which files changed and what to test in the game.
- **0.15.0 is in progress:** every change to the game, the server, the launcher or the editors gets a line in
  `docs/update-notes-0.15.0.md` (in English, in the right section), in the same change. At the release the file is closed and
  the next one (`update-notes-<next>.md`) starts.
- Releases are installed and updated by RecompLauncher too: the zip must carry `recomplauncher.json` at the top, a file of the zip is replaced on
  every update (so nothing a player may edit goes in it next to the server: see `server\defaults\`). The launcher can update a release
  install from GitHub (Settings > General) and stays off when `RECOMPLAUNCHER=1`.
- When a feature, file or command changes, update the docs in the same change: `CHECKLIST.md`, the matching `docs\` note, the
  READMEs and `Chat commands.md`. (A big part of the docs went stale between 16/11 and 23/11 because they were not.)
- Changes to the launcher or the editors are checked in the real window too (run the apphost `SteambirdsLauncher.exe` from a scratch
  copy, screenshot and click it), not only compiled; a rule that exists on the server and in the launcher (for example which AI an
  open-world unit runs by default) lives once in `Shared\` so the two cannot disagree.

## Key facts

- Client build **201219.1413**, depot `download_depot 386010 386011 58813776496064724`.
  Game folder: `C:\Program Files (x86)\Steam\steamapps\content\app_386010\depot_386011`.
  Player.log: `%USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance\Player.log`.
- Ports (`network.json`): HTTP 6443, Nexus UDP 1111, tutorial 1112, dungeon 1113, open world 1114, server search 6444.
  One UDP game server per role (`Program.cs`: Nexus 0, World 1, Dungeon 2, Tutorial 3). Players in the same room (Nexus, world, one
  dungeon instance) see each other through `Network\PlayerRelay.cs`; the tutorial is private.
- The server reads the game's `configBinary` (DarkConfig + LZMA) directly: units, items, XP tables, skills, unlocks,
  buffs, texts. What lived only on the original server (enemy AI, dungeon room layouts, named loot tables, XP-per-kill
  formula, the Rebel City map) is empty in every client build checked and has to be rebuilt.
- Protocol gotchas:
  - When embedding unitOptions, never `m.Write(NetBuffer)` if the buffer can end with loose bits (bools); write
    `options.Data, 0, options.LengthBytes`, like the client's `NetBufferCopperSerializer`.
  - Spawns must always include velocity (0, 0); otherwise the client extrapolates with the "unset" value.
  - The Mono string hash used for `templateHash` and effect ids is in `GameData\MonoHash.cs`.
  - Angles: 0 = +Y, 90 = +X, clockwise; direction = (sin r, cos r).
