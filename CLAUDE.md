# Steambirds Alliance Revive — CLAUDE.md

Last reviewed: 20/12/2026.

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

- Version: launcher **0.20.1, in progress** (started 26/12/2026),
  Steambirds Quieter plugin **1.46.0**, client build **201219.1413**.
  Its notes are `docs/notes/update-notes-0.20.1.md` and `release-notes-0.20.1.md`. *(reviewed 26/12/2026)*
- **Release notes are in `docs/notes/`:** `update-notes-<version>.md` is the full log of a version and `release-notes-<version>.md` the short
  text for GitHub. The launcher embeds both (welcome page and update log, `Launcher\UI\ReleaseNotes.cs`), so a note is never renamed or
  removed lightly. They are English only from 0.10.0; 0.5.0 to 0.9.0 keep the Portuguese half they were released with. 0.8.1 has only an
  update note, and 0.10.1 shipped inside 0.11.0 (not a release of its own). When a design note and a later update note disagree, follow
  the later note, then the code.
- **`CHECKLIST.md` (repo root) is the source of truth**: done / partial / missing per area, and the suggested MVP order.
  It holds the **state only**, one short line per item (details go to `docs\` or the update notes: do not grow the bullets
  again). It is in English. Update it when a feature changes state and recompute its summary table (a bullet counts as
  done `- [x]`, partial `- [ ] 🟡` or missing `- [ ]`).
- Design notes per area live in `docs/` (English). They say how a part works and are snapshots, with review dates per paragraph (*Rules*):
  when one disagrees with the code or the checklist, trust the code and the checklist, and fix the note. Read only the one you need: *(reviewed 21/12/2026)*

| File | Topic |
|---|---|
| **Accounts, network, social** | |
| `docs/multiplayer-and-accounts.md` | login flow, one account per player, `network.json`, server search, player relay, shared dungeons, several Nexus, moving an account |
| `docs/social.md` | friends, flocks (Flock Hall), whispers, flock chat, teleport and "Join Server", safe trade, sale stalls |
| `docs/admin-tools.md` | admin and debug tools: debug settings, sounds, screenshots, the GIF recorder and death clips, server stats, inventory audit, password accounts |
| `docs/discord-deaths.md` | the Discord feed of the deaths: webhook, sentence, GIF, and how the address (a password) is kept out of releases, git and backups |
| `docs/redeem-codes.md` | redeem codes: `redeem-codes.json`, `redeemed-codes.json`, `/redeem` (`Server\Codes\`) |
| **Items, progression, quests** | |
| `docs/items-and-loot.md` | items, authoritative inventory, loot bags, loot tables, workshop, consumables |
| `docs/progression.md` | plane and pilot XP, the death rule by build, skills, career rewards, `progression.json` |
| `docs/stores.md` | stores: shelves, `ClientReceiveStoreContent` bytes, purchase, slots, `stores.json` |
| `docs/crafting.md` | Workshop crafting: recipes are quests (`Quests/quests_crafting`), rebuilt outputs, ingredients, `crafting.json` |
| `docs/quests.md` | quests: what the game data has, the Pub quests, bounties, daily reward, missions, the quest messages (`Server\Quests\`, `quests.json`) |
| `docs/scheduled-events.md` | the event calendar: announcements, `/events`, weekday double XP, `progression.json` > `events` |
| `docs/combat-sim.md` | Combat Sim: the building's menu, the arena server (port 1115), `combatsim.json` |
| **Maps, dungeons, world** | |
| `docs/map-format.md` | map JSON format, coordinates, dungeon fields, the Map Maker catalogs, `Maps.cs`, the map test |
| `docs/map-script.md` | the `script` section of a map: spawns, rules, conditions, actions, `/step` jumps; engine `Server\Scripting\` |
| `docs/dungeon-server.md` | the dungeon server (port 1113): architecture, flow, `dungeons.json` host settings, Mission Transport, enemies and loot in dungeons |
| `docs/dungeons-190828.md` | the 17 recreated dungeons of build 190828: what is original and what is rebuilt |
| `docs/the-dig.md` | The Dig: the drill escort on a straight route rebuilt from the minimaps |
| `docs/procedural-dungeons.md` | procedural dungeons: the folder of rooms, the room file, the two settings files, the generator, the launcher tools |
| `docs/open-world.md` | open world (`Basic`, port 1114): generator, layouts, spawn sites, carriers, boss arenas, island mission, event bosses, `world.json` |
| `docs/nexus-rebel-city.md` | Rebel City (Nexus) rebuild, buildings, docking, Nexus combat, client uploads |
| `docs/tutorial.md` | Training Grounds tutorial (the walker's and the other versions), ClientMapInfo, the exit |
| `docs/tutorial-campaign.md` | the tutorial missions tut_02 to tut_05: the Forward Base and Catipede Nest dungeons, the open-world targets |
| **Enemies and AI** | |
| `docs/enemies.md` | the enemy system's protocol, scripted enemies, elements, walls, chat commands |
| `docs/enemy-ai.md` | how the AI engine works: the files, the shared core `Shared\EnemyAi`, the server runtime, the simulator, the launcher tabs |
| `docs/writing-enemy-ai.md` | how to write a unit's AI or formation, for a person or an LLM: ground rules, the fields, worked examples |
| `docs/enemy-ai-ux-redesign.md` | the design of the Enemy AI and Formation tabs: layout, shortcuts, naming, visual rules, decisions |
| `docs/enemy-ai-checklist.md` | every unit by biome and dungeon: which have an AI made for them, which lead or are part of a formation (written by `tools/make_ai_checklist.py`) |
| `docs/original-boss-ai.md` | original boss phase scripts and unit loot found in old config versions (`VersoesAntigas\config-history\`): what they hold, what was converted |
| `docs/original-game-history.md` | the hosted game's updates (2019 to 2021) from a fan guide and the fan wiki: which era a rule belongs to |
| **Release and players** | |
| `docs/recomplauncher.md` | RecompLauncher support: `recomplauncher.json`, the setup step `SteambirdsGameFiles.exe --prepare`, the release layout |
| `docs/releasing.md` | the release recipe: start of a cycle, credits, notes, checks, zip, push, publish |
| `docs/adding-content-to-the-release.md` | how maps, rooms, AI, loot tables and settings get into the release zip, how to make a map the default |
| `docs/radmin-vpn-guide.md` | player-facing guide: install Radmin VPN, join the `Steambirds_Revive` network, host or join a server |
| `docs/pending-analysis.md` | what the game's data has and nothing here builds or explains yet (dungeons of later builds, rules of the original server), to analyze later |
| `docs/notes/` | the update notes and the release notes of every version (above) |

## Repository layout

- `Server\` — the server (.NET 8: ASP.NET for the HTTP "Ozy" API, Lidgren UDP for "Copper"). Project `SteambirdsServer.csproj`.
  - Folders by topic: `GameData`, `Progression`, `Items`, `Dungeons`, `World` (open world), `Network`, `Planes`, `Skills`,
    `Social` (friends, flocks, teleport), `Stores`, `Crafting` (Workshop recipes), `Quests` (Pilot's Pub quests; `PlayerQuests.cs` is the
    only sender of `ClientReceivePlayerQuests`), `Scripting` (map script engine), `Admin`, `Codes`, `Events`, `CombatSim`.
    Top-level files: `Program*.cs` (`Program.cs` startup and `Main`, `Program.Transfers.cs` server switches and plane spawn,
    `Program.Messages.cs` host messages, `Program.Udp.cs` network loop, `Program.Http.cs` login), `Game*.cs` (client messages, split by
    topic), `Enemies*.cs` (AI, waves, view radius, guns: one `partial` file per topic), `Tutorial*.cs`, `Maps.cs`, `Accounts.cs`,
    `PlayerData.cs`, `Ground.cs`, `MapInfo.cs`, `Nexus.cs`, `WorldObjects.cs`, `PlaneSpawn.cs`, `ScreenEffects.cs`, `CopperReader.cs`,
    `MessageCatalog.cs` (message IDs), `MessageLog.cs`.
  - Host configs (`Server\*.json`, with comments, reread when they change; created with defaults on first start): `progression.json`,
    `items.json`, `enemies.json`, `dungeons.json`, `world.json`, `network.json`, `stores.json`, `social.json`, `crafting.json`, `quests.json`,
    `redeem-codes.json`, `combatsim.json`, `death-clips.json` (the copy of the GIF of a death of a player on another PC goes to `death-clips\`).
    `unit-origins.json` is Settings > Units: what the unit pickers list, the leftover categories, and `options.defaultAi` (the server reads that AI).
    `discord.json` (the Discord feed of the deaths: the host's webhook address; written only by the launcher, never created by the server,
    git-ignored and never released) and `discord-status.json` (the server's note of the last post) are the two host files that never ship.
    `flocks.json`, `world-map.json`, `world-live.json` and `world-enemy-defaults.json` are written by the server (gitignored).
  - Content that ships (changes reach the players who update, see the rules): `maps\*.json` (format: `docs/map-format.md`), `loot_tables\`,
    `procedural_dungeons\<dungeon>\` (`_dungeonassets.json` + `_dungeonhost.json` + the rooms by type) and the enemy AI in `ai\` (`brains\`,
    `behaviors\`, `formations\`, all described in `Server\ai\README.md`). Brains and formations use the same folders: `generic`, `world`
    (the formation list also groups world files by biome) and `dungeons\<name>`. Brains also have `original\`: the game's own boss scripts
    converted (`orig_190510_<unit>`), which run only where a map names them or where `world\` has no AI for the unit
    (`docs/original-boss-ai.md`). The Ambassador fight is `brains\world\ambassador*.json` (phase summons, not a birth formation).
  - Not in git: the game data exported by the plugin (`data\`, copied from the game), the item catalog the server writes from the game's
    `configBinary` at each start (`catalog\`) and `accounts\<key>\`. *(reviewed 21/12/2026)*
- `Launcher\` — WinForms .NET 8 launcher (no designer files). It opens on a welcome page with nothing loaded (whether this launcher is
  current, and the notes of the latest release, with a newer patch when one exists) and two big header buttons, **PLAY** (builds the Client
  and Server tabs) and **CREATE** (builds the editors: Map editor, Room editor, Enemy AI, Formation, and the Units page of Settings); a group
  that was opened never goes back to a button. Tabs are found by key (`MainNav.Select("ai")`), never by position, and a page that links to an
  editor only shows the link once CREATE was opened (`LauncherContext.CreateLoaded`). Creating assets (maps, rooms, AI) and using them to
  run a server are kept apart: nothing in the Server tab creates content.
  Folders: `Core\`, `UI\` (screens) with `UI\Controls\` (themed controls), `Editor\` (the map editor tab, which also edits one room of a
  procedural dungeon: room mode), `EnemyAi\` (Enemy AI tab and simulator, Formation tab), `lang\` (English is the default; `pt-BR.json`,
  `es.json`, `fr.json`, `zh-CN.json` and `_template.json`). Docs: `Launcher\README.md` (what each tab does and the code map), `Launcher\Editor\README.md`, `Launcher\lang\README.md`.
- `Shared\` — code compiled into more than one project, so a rule that exists on the server and in the launcher lives once and the two
  cannot disagree. Each folder is a `<Compile Include="..\Shared\<folder>\*.cs">` of the projects named:

  | Folder | Compiled into | What |
  |---|---|---|
  | `EnemyAi\` | Server, Launcher | the enemy AI core: file formats, runtime, flight, gun aim (`AiGunConfig.cs` reads each mount's pattern and sync from the configBinary), simulator, formation files and motion, `AiCredits.cs`. The AI files themselves live in `Server\ai\`. The title of an AI, behavior or formation is its **file name** (the id): the `name` inside the file is rewritten to match, and Rename (F2) also rewrites every reference |
  | `Defaults\` | Server, Launcher, GameFiles | `SettingsDefaults.cs` and `ReleaseContent.cs` (the release rule below), `DungeonListDefaults*.cs`, `UnitOriginDefaults.cs`, `DataRoot.cs` (the `--data` folder) |
  | `Maps\` | Server, Launcher | map rules: `DungeonBuildings.cs` (only the storage carrier, prefab 21), `DungeonWalls.cs`, `CampaignDungeons.cs` (the dungeons of the tutorial missions, so they need no `dungeons.json` entry), `GateFacing.cs`, `ArriveDirections.cs`, `CarrierDropRules.cs`, the open-world rules `World*.cs` (`sizeScale` and `biomeSizes`, enemy density, frequency and minimum, formation variants and pieces; `WorldFileEnsure.cs` writes the keys an older `world.json` lacks), `IslandNames.cs`, `WallMix.cs`, `FloorPieces.cs`, `DefaultMaps.cs`, and since 0.20.0 the rules the world and the dungeons share with the launcher: `AiRoomRules.cs` (freeze distance and which pilot a unit goes for), `FriendJoinRule.cs`, `DungeonEntryRules.cs`, `DifficultyRules.cs`, `HomeLeashRules.cs` and the `clientInfo` files `ClientInfo*.cs` |
  | `Procedural\` | Server, Launcher | the generator and the assembler of procedural dungeons |
  | `Codes\` | Server, Launcher | `RedeemCodeRules.cs`: how a redeem code is normalized and its dates read |
  | `Discord\` | Server, Launcher | the Discord feed of the deaths: address check and masking, the sentence template, `discord.json` (`docs/discord-deaths.md`). **`discord.json` holds the host's webhook address, which is a password:** it is git-ignored, never in a release zip, in `server\defaults\`, in `recomplauncher.json` `saves` or in `dist`, and never sent to a player; keep it that way for `discord-status.json` too |
  | `Text\` | Server, Launcher | `Msg.cs`: the messages the shared code writes (`Msg.T`, `Msg.F`, `AiProblem.Of`), in English; the launcher sets `Msg.Translator` to `L.T`, so each one needs its entry in `pt-BR.json` and `_template.json` *(reviewed 22/12/2026)* |
  | `Classes\` | Server, Launcher, QuieterPlugin | `PreReleaseClasses.cs` (the unlock item `playerclass_<id>` of the pre-release planes), `PluginHello.cs` (how the plugin announces itself to the server) and `EngineTrails.cs` (the two engine plumes an AI state's `trail` can name and the unit-flag bits that carry them) *(reviewed 21/12/2026)* |
  | `Network\` | Server, Launcher; GameFiles only `MapTestPorts.cs` | `NetworkFileDefaults.cs` (the default `network.json`: a new key goes there, with its comment), `NetworkFileKeys.cs` (writes the keys an older file lacks; `SocialFileKeys.cs`, `ProgressionFileKeys.cs` and `QuestFileKeys.cs` do the same for their files), `MapTestPorts.cs` and `PortProbe.cs` (the datagram of the launcher's router port test) |
  | `Items\` | Server, Launcher | `UpgradeStack.cs`: how plane upgrades stack |
  | `Stores\` | Server, Launcher | `SaleDraw.cs`: the daily draw of the Sales shelf, so the launcher's preview shows what the server picks |
  | `Units\` | Server, Launcher | `DefaultUnitAi.cs` (the default AI of Settings > Units), `UnitLeftoverCategories.cs`, `UnitGameData.cs` (the game's own rules for a unit) and, since 0.20.0, the crowd resistance: `UnitResistance.cs` (what `unit-origins.json` says, one ladder at a time), `UnitRoles.cs` and `UnitRoleLists.cs` (boss, miniboss, boss part, spawn, common, other) and `ResistanceFormula.cs` (the formula of the pilots near a unit) *(reviewed 22/12/2026)* |
  | `Bullets\` | Launcher, ExportPlugin | `BulletArt.cs`: the columns of `units_config.txt` and the picture names that say how a shot is drawn |
  | `Game\` | Launcher, GameFiles | `BepInExConsole.cs`: keeps BepInEx's log window off |

  The plugin is C# 7.3: a `Shared\` file it compiles uses a block namespace.
- **Maps, AI, formations, rooms and loot tables follow the release** (`Shared\Defaults\ReleaseContent.cs`, the rule of 14/12/2026): what a release
  adds, changes or removes reaches the installs that update; the player's own files and the changes to files the release did not change stay;
  copies go to `server\_backup\update-<time>`. The release lists its content in `defaults\release-content.txt`; `defaults-versions.txt` says
  what was given. Host settings of `server\defaults\` are created in `server\` only when missing and never replaced. A dungeon a release adds
  to `dungeons.json` is inserted into the host's own `dungeons.json` once, a dungeon map a release renames goes into `RenamedMaps`
  (`DungeonListDefaults.Renames.cs`), and the units of new groups go into their `unit-origins.json` (`NewPlaces` of `UnitOriginDefaults.cs`).
  `docs/adding-content-to-the-release.md` has the recipes.
- `recomplauncher.json` (repo root) — manifest of RecompLauncher (`docs/recomplauncher.md`); `Build launcher release.ps1` copies it to the
  top of the zip. Keep it in step with the `launcher.json` keys it writes and with the release layout.
- `QuieterPlugin\` — BepInEx plugin for the game client (net46), lean since 1.31.0: only what the client alone can do (client bug fixes,
  login without Steam, no error uploads to the original developer, abuse reports to the host, location music, the GIF recorder the client ships switched off and what happens to its
  GIFs, the pre-release planes Big Bird and Angler and the announcement a server with them requires, the engine plume an AI state asks
  for, shots and skills in the Nexus when the host's
  `nexusCombat` says so, the storage window shortcuts, and the values of the game's own config set once in `GameConfigTweaks.cs`).
  Anything the server, a map or a game setting can do is not done here (the Flock Hall is the map's guild props, the radar squads come
  from the server, the telemetry is switched off by `PhantasmBinding.IsTracking`). A normal game session writes no data file. *(reviewed 25/12/2026)*
- `ExportPlugin\` — the export mode, a BepInEx plugin of its own (`SteambirdsExport.dll`, net46; env `STEAMBIRDS_EXPORT`):
  `SteambirdsGameFiles.exe` puts it in the game only for that run, on the server's map test mode. It is the only place that writes the data
  files for the server and draws the editor pictures (floor pieces, units, looping visual effects, bullets and shot effects). *(reviewed 25/12/2026)*
- `GameFiles\` — `SteambirdsGameFiles.exe` (.NET 8 console): takes configBinary, the plugin's data files and the editor pictures from each
  player's own copy of the game (installs BepInEx + plugin, opens the game once). See its README. `--prepare` is its mode for the launcher's
  setup window (`Launcher\UI\Setup\`).
- `Branding\` — project logo and square emblem (SVG, PNG, ICO), our own drawing in the style of the original logo (`Branding\README.md`).
  Never copy the game's own logo into the repo.
- `tools\` — `make_map_maker_helper.py` (generates the Map Maker catalog maps in `Server\maps`, `docs/map-format.md`) and
  `make_ai_checklist.py` (writes `docs\enemy-ai-checklist.md`). Run them with `python -I`. The scripts that made the logo, the 17 dungeon
  maps and the meowzaDB loot files were removed: the files they wrote are the source now (they are in git history).
- `docs\` — the design notes (table above), `docs\notes\` the version notes. `Release\` — output of `Build launcher release.ps1` (gitignored).
- `decompilado\` — decompiled client (Assembly-CSharp and firstpass). Reference only, very large, gitignored:
  **search it** (`rg` / `Select-String`), never read whole folders. (On the maintainer's PC the folders are still named
  `decompilado\` and `VersoesAntigas\`; `Clean project.ps1 -RenameFolders` renames them to `decompiled\` and `OldVersions\`.
  Comments in the code may use either name. Use whichever exists.)
- `VersoesAntigas\`, `Assets\`, `Asset ripper\` — older builds and extracted assets (gitignored, not ours).
- `Chat commands.md` — in-game chat commands (the game's and ours).

## Build and verify — do it yourself after every change

You can compile: **after each change, build, read the errors, fix, and repeat until it builds.**

Quick, non-interactive compile checks (run from `C:\Steambirds`):

```powershell
dotnet build Server\SteambirdsServer.csproj -nologo -v q -clp:ErrorsOnly
dotnet build Launcher\SteambirdsLauncher.csproj -nologo -v q -clp:ErrorsOnly
dotnet build QuieterPlugin\QuieterPlugin.csproj -c Release -nologo -v q -clp:ErrorsOnly
dotnet build ExportPlugin\SteambirdsExport.csproj -c Release -nologo -v q -clp:ErrorsOnly
dotnet build GameFiles\SteambirdsGameFiles.csproj -nologo -v q -clp:ErrorsOnly
```

- Build only the projects you touched.
- The plugin references the game's DLLs (BepInEx and `Steambirds_Data\Managed`) in depot 386011: `-p:GameDir=...`,
  else `STEAMBIRDS_GAME`, else `<Steam>\steamapps\content\app_386010\depot_386011` (Steam folder from the registry),
  else `C:\Program Files (x86)\Steam\...`. On the maintainer's PC that is `C:\...`; other PCs may have it elsewhere (e.g. `D:\Steam`).
- If the server build fails because a file is locked (MSB3027 / MSB3021), the server is running: ask the user to stop it.
- Duplicate `.cs` copies (`Name-1.cs`, `Name (1).cs`, `Name - Copy.cs`, or the same file in two folders, such as
  `LootDrops.cs` in the root and in `Items\`) break the build with CS0101 / CS0111. Never leave copies behind.

**Pushing to GitHub and building the release are always the maintainer's** (rule of 21/12/2026): never push, and never build
the release zip. The maintainer does both by hand with `Push to GitHub.ps1` and `Build launcher release.ps1`. The compile
checks above are still yours. *(reviewed 21/12/2026)*

The user's scripts are **interactive** (`Read-Host`). Do not run them yourself unless the user asks, or the session hangs:

- `Build launcher.ps1` — publishes server and launcher (self-contained, ReadyToRun, not compressed) into `Launcher\dist`, copies maps, data,
  configs and the plugin. Log: `Launcher\build\build.log`. Maps, rooms, AI files, loot tables and settings are **created**
  in `dist\server` when missing. When a file already there differs from `Server\`, the build opens a window with the
  differences and asks, for each file, whether dist keeps its version or takes the project's (the dist copy goes to
  `dist\server\_backup` first). Closing the window keeps every dist version. Only the generated `data\` and `catalog\`
  and the READMEs still follow the newer file.
- `Build plugin.ps1` — builds the plugin and copies it into the game's `BepInEx\plugins`.
- `Build launcher release.ps1` — builds `Release\SteambirdsLauncher-<version>-win-x64.zip` for GitHub Releases (launcher,
  server, `SteambirdsGameFiles.exe`, plugin, `recomplauncher.json`, host settings and data folders in `server\defaults\`; refuses to zip game files,
  accounts or logs; writes `server\defaults\release-content.txt`; stops on an AI file with no origin). Before the build it lists how `Launcher\dist\server` differs from `Server\` (maps, AI, loot tables, procedural dungeons, host settings) and which of those files git has not committed. A new host settings file of `Server\` has to be added to `$hostSettingFiles` in the script.
- `Push to GitHub.ps1 "message"` — runs `Build launcher.ps1 -ForPush` first (a failed build stops it), then commits on `main` and pushes `main`. If another branch is checked out, it switches to `main` first and refuses to run while that branch has commits `main` does not. It never creates or pushes another branch. *(reviewed 21/12/2026)*
- `pull from github.ps1` — updates local `main` from GitHub (`pull --rebase`), stashing uncommitted changes and putting them back. It never commits or pushes.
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
  The launcher also ships `es.json`, `fr.json` and `zh-CN.json` (the game's other languages): they are filled at the end of each
  version, before the release, not in each change (`docs/releasing.md`, `tools\check_translations.py`). *(reviewed 25/12/2026)*
- Split different parts of the project into different files so each one can be maintained on its own. Don't grow big
  files (`Enemies.cs`, `Game.cs` and the like are split into `partial` files by topic): read only the ranges you need.
  A file over about 40 KB is split when it next needs changing, or when that makes sense. *(reviewed 21/12/2026)*
- Maps and game content go in data files, never hardcoded (map editor, community dungeons). Map field names are in
  English (`floor`, `decor`, `buildings`...).
- **New units:** before you make or change a unit (its AI, a behavior, a formation or a boss fight), read
  `docs\writing-enemy-ai.md` and follow it, its "Before you finish" list included. **A unit with a formation always comes with it, whatever
  its AI** (open world and dungeons): the server adds it when the unit is first shown, so no spawn path asks for it (`docs/enemy-ai.md`).
- **Every AI, behavior and formation file has a known origin** (rule of 20/12/2026): `author` and `madeBy` (`hand`, `assisted`,
  `original`, `batch`; `Shared\EnemyAi\AiCredits.cs`) in every file written or taken in, contributions included. If it is not
  known how a file was made, ask: never guess and never leave it out. The editors do not save a file without it and
  `Build launcher release.ps1` stops on one.
- Launcher: workflows and editors are tabs, sub-tabs and drop-downs, not windows (only short confirmations and small pickers are dialogs). Creator tools
  (CREATE) and host tools (Server) stay apart: a settings file is either the creator's or the host's (`_dungeonassets.json` / `_dungeonhost.json`).
  A procedural dungeon's host settings are in Server > Maps and dungeons > Procedural; its rooms, look and base unit types are in the Room editor tab.
- Launcher: a feature that does not exist yet in the game/server still gets its menu, greyed out and disabled. New screens use
  the themed controls (`UI\Controls`, `Ui.*`) so they follow the dark and light themes, and no picture or icon of the game.
- Stay as close as possible to the original game. Anything rebuilt without original data must be documented as a
  reconstruction and, when it makes sense, be configurable by the host.
- **Which game this is** (rule of 21/12/2026): the community's version. It takes the best of the old and the new builds and
  leaves options to customize; by default the newer build's additions apply, without its removals. *(reviewed 21/12/2026)*
- **Defaults** are what plays best, as the maintainer and the community decide. Each one is a setting, so changing it later is cheap. *(reviewed 21/12/2026)*
- **Done means done:** a feature counts as working unless the maintainer asked for it to be fixed. Do not ask for a playtest
  before marking it done, and do not mark it partial only because nobody played it. *(reviewed 21/12/2026)*
- Never commit game files (assets, DLLs, `configBinary`, decompiled code); `.gitignore` covers them.
  Commit only when the user asks, and never push. A commit may cover several subjects; its message starts with the version it is for
  (`0.20.0: ...`), which changes if a patch grows into a bigger release. *(reviewed 21/12/2026)*
- Write complete changes in place, then tell the user which files changed and what to test in the game.
- **Notes:** every change to the game, the server, the launcher or the editors gets a line in the update notes of the version in
  progress (`docs/notes/update-notes-<version>.md`, in English, in the right section), in the same change, and one in its
  `release-notes-<version>.md` when players notice it (the welcome page shows both). Docs-only changes get none. The version is
  bumped and both files are created at the **start** of a cycle: 0.20.1 is in progress
  (`docs/releasing.md` has the whole release recipe; publish only when the maintainer says to). *(reviewed 26/12/2026)*
- **Every change committed in `Server\maps`, `Server\ai` (formations included), `Server\procedural_dungeons` or `Server\loot_tables` reaches the
  players who update, deletions and renames included.** So those folders only hold what every player should get, and a map that `dungeons.json` names is not
  renamed or removed without the dungeon pointing somewhere that exists on old installs too.
- **Community content keeps working** (rule of 21/12/2026, from 0.18.x on): newer versions read the maps, rooms, AI, formations
  and loot tables made with older ones as they are, with no conversion step. A new field is optional and its absence keeps the
  old behavior; a field is never renamed or removed without the old name still being read. *(reviewed 21/12/2026)*
- Releases are installed and updated by RecompLauncher too: the zip must carry `recomplauncher.json` at the top, a file of the zip is replaced on
  every update (so nothing a player may edit goes in it next to the server: see `server\defaults\`). The launcher can update a release
  install from GitHub (Settings > General) and stays off when `RECOMPLAUNCHER=1`.
- When a feature, file or command changes, update the docs in the same change: `CHECKLIST.md`, the matching `docs\` note, the
  READMEs and `Chat commands.md`. (A big part of the docs went stale between 16/11 and 23/11 because they were not.)
  **Review dates are per paragraph** (rule of 21/12/2026): a reviewed paragraph ends with *(reviewed dd/mm/yyyy)*, and the
  *Last reviewed* date of the doc covers the paragraphs without one. Other dates in a text (when something was added or tested)
  are history, not review dates. Docs keep **use** and **development** apart, as the launcher keeps PLAY and CREATE. *(reviewed 21/12/2026)*
- Changes to the launcher or the editors are checked in the real window too (run the apphost `SteambirdsLauncher.exe` from a scratch
  copy, screenshot and click it), not only compiled; a rule that exists on the server and in the launcher (for example which AI an
  open-world unit runs by default) lives once in `Shared\` so the two cannot disagree.

## Key facts

- Client build **201219.1413**, depot `download_depot 386010 386011 58813776496064724`.
  Game folder: `C:\Program Files (x86)\Steam\steamapps\content\app_386010\depot_386011`.
  Player.log: `%USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance\Player.log`.
- Ports (`network.json`): HTTP 6443, Nexus UDP 1111 (extra Nexus from 1121), tutorial 1112, dungeon 1113, open world 1114, Combat Sim 1115,
  server search 6444. One UDP game server per role (`Program.cs`: Nexus 0, World 1, Dungeon 2, Tutorial 3, Combat Sim 4). Players in the
  same room (Nexus, world, one dungeon instance) see each other through `Network\PlayerRelay.cs`; the tutorial is private.
- The server reads the game's `configBinary` (DarkConfig + LZMA) directly: units, items, XP tables, skills, unlocks,
  buffs, texts. What lived only on the original server (enemy AI, dungeon room layouts, named loot tables, XP-per-kill
  formula, the Rebel City map) is empty in every client build checked and has to be rebuilt.
- Protocol gotchas:
  - When embedding unitOptions, never `m.Write(NetBuffer)` if the buffer can end with loose bits (bools); write
    `options.Data, 0, options.LengthBytes`, like the client's `NetBufferCopperSerializer`.
  - Spawns must always include velocity (0, 0); otherwise the client extrapolates with the "unset" value.
  - The Mono string hash used for `templateHash` and effect ids is in `GameData\MonoHash.cs`.
  - Angles: 0 = +Y, 90 = +X, clockwise; direction = (sin r, cos r).
