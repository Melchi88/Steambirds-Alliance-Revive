# RecompLauncher support

[RecompLauncher](https://recomplauncher.com) installs and updates community projects from their GitHub releases and sets them up
for the player. This project ships a `recomplauncher.json` for it (repo root, copied to the top of every release zip), written
to the rules in RecompLauncher's own guide: [ADD-SUPPORT.md](https://github.com/elripalda/RecompLauncher/blob/main/docs/ADD-SUPPORT.md)
and [DEVELOPERS.md](https://github.com/elripalda/RecompLauncher/blob/main/docs/DEVELOPERS.md). When this note and those guides
disagree, the guides win for the format, the code and `recomplauncher.json` win for what this project does.

The project is not a recompilation: the game is the player's own Unity client from Steam, and what RecompLauncher installs is the
launcher, the server, `SteambirdsGameFiles.exe` and the Quieter plugin. The manifest fits that shape like this.

## What the player does

1. Installs the project from RecompLauncher (it takes `SteambirdsLauncher-<version>-win-x64.zip` from the GitHub release).
2. Picks **the game folder**: the Steam depot folder with `Steambirds.exe` (`steamapps\content\app_386010\depot_386011`, made by the
   Steam console command `download_depot 386010 386011 58813776496064724`). The setup screen checks that `Steambirds.exe` is there.
3. The setup step runs `SteambirdsGameFiles.exe --prepare --game <folder>` (see below). Steam has to be open.
4. **Play** opens `SteambirdsLauncher.exe`, the project's own launcher, which opens the game, hosts the server and holds the
   editors. RecompLauncher writes the picked folder into `launcher.json` (`gameFolder`) before every start, so the launcher
   does not ask for the game again.

A player who turns Easy Setup off in RecompLauncher still gets the project's own first-run window (download with Steam, or
choose the folder): nothing in the launcher depends on RecompLauncher.

## What is in `recomplauncher.json`

| Part | Used | How |
|---|---|---|
| Launch (`inputs`, `start`) | yes | one folder input `game` (`check.file` = `Steambirds.exe`); `start.program` = `SteambirdsLauncher.exe` |
| Game path (`config`) | yes | `config[launcher].game_path` = `gameFolder` of `{data}/launcher.json`. No code change in the launcher |
| Setup step (`prepare`) | yes | `SteambirdsGameFiles.exe --prepare --game {input:game}`; `done` = `server/data/configBinary` and `units_config.txt` |
| Settings (`settings`) | yes | four settings of `launcher.json`: start the server with the game, theme, launcher language, Discord Rich Presence |
| Saves (`saves`) | yes | `{data}/server/accounts`, `flocks.json`, the host settings (`combatsim`, `crafting`, `death-clips`, `dungeons`, `enemies`, `items`, `network`, `progression`, `quests`, `social`, `stores`, `unit-origins`, `world` and each `_dungeonhost.json`; **not** `discord.json`: it holds the host's Discord webhook address, a password, so it is never in a release or in a backup of the saves, and the host pastes it again after a reinstall) and the folders the editors write: `maps`, `procedural_dungeons`, `ai`, `loot_tables` | (all under `{data}/server`)
| Folders and actions | yes | accounts, maps and logs folders (open buttons) |
| Looks | off | `looks.allowed = false`: the program RecompLauncher starts is the launcher, not the game |
| System | yes | Windows 10 or later |
| Verified copies (`dumps`) | no | the copy is a folder: a CRC32 of the whole copy does not exist |
| Games, mods, Linux and macOS | no | one game, no mod loader of RecompLauncher's kinds, Windows only (WinForms launcher, Windows depot) |

Validated against the official schema (JSON Schema draft 7, `https://recomplauncher.com/schema/recomplauncher.json`) with
`jsonschema`. The schema is also in RecompLauncher's repo, `docs/recomplauncher.schema.json`.

## The setup step: `SteambirdsGameFiles.exe --prepare`

`--prepare` is `--no-pause` plus three things that RecompLauncher's setup screen needs. Without it the tool behaves as before
(`GameFiles\README.md`).

- **Progress lines.** `progress 0.3 Opening the game once to read its data (a few minutes)` and so on, from 0 to 1. During the
  export (the game is open, the total is unknown) a line every 20 seconds moves the bar toward 0.85 and says how many pictures
  were drawn, so the step never looks stuck.
- **The reason goes last.** On a failure the last printed line is the error ("Steam is not open. Open Steam, sign in, then press
  Set Up again."), because the setup screen shows the last 10 lines. Exit code 0 only when the export ended as `ok`.
- **"Already built".** The step runs again after every update of the release, and an export opens the game for a few minutes.
  After an export that ended well, `server\data\game-files.stamp` records the game build and the SHA-256 of the plugin that
  exported. The next run with the same build and the same plugin, with every file the export leaves still there and BepInEx in
  the game folder, only updates the plugin in the game folder, prints `progress 1 Already built` and exits 0. The stamp is
  removed before a new export starts and written after it, so a run cut short never looks finished. Bump `PrepareStamp.Format`
  when a new version of the tool writes other files.

What the step changes **outside** `{install}`: it works on the player's own game folder, as the launcher's first-run window
already did. It installs BepInEx 5.4.23.5 there (downloaded from `github.com/BepInEx/BepInEx/releases` after the player pressed
Set Up; a `BepInEx_win_x64_*.zip` next to the tool is used instead, for PCs without internet), copies
`BepInEx\plugins\QuieterPlugin.dll` and creates `steam_appid.txt`. It also opens the game once (the window shows) with
`STEAMBIRDS_EXPORT` set, and starts the server of the package for that run. A game that is already open is closed first.

## Where everything is written

Everything the launcher, the server and the tool write goes to **one data folder**: RecompLauncher passes it as `--data {data}` (and as `RECOMPLAUNCHER_DATA`), and
a release unzipped by hand can pass the same (`SteambirdsLauncher.exe --data <folder>`; the option wins over the variable). Without either, everything stays next to the
programs, as before. The data folder holds `launcher.json`, `logs\`, `editor-assets\` and `server\` (the server's working folder: `accounts`, `data` from the game, the host settings,
maps, rooms, AI files and loot tables). The programs (`SteambirdsLauncher.exe`, `SteambirdsGameFiles.exe`, `lang\`, `plugin\`, `server\SteambirdsServer.exe` and `server\defaults\`) stay in `{install}`.
The three programs read the option the same way (`Shared\Defaults\DataRoot.cs`). Nothing is copied from an older install into the data folder (RecompLauncher's guide forbids
copying old files over at the first start): the `saves` entries of `recomplauncher.json` moved to `{data}` in place, same count and order, so RecompLauncher's save backups carry
them across. The game data and the pictures are made again by the setup step. The old files stay in `{install}\server` and the launcher says so in the Server console.

The game client itself (Unity) writes `Player.log` to `%USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance\` and its
preferences to the registry. That is the original game, not ours.

### Player files and updates

An update unpacks over the game's folder, so a file inside the zip next to the server replaces the player's copy on every
update. The zip therefore carries **nothing a player may change** there: the host settings (`progression.json`, `items.json`,
`enemies.json`, `dungeons.json`, `network.json`, `stores.json`, `social.json`, `world.json`, `crafting.json`, `quests.json`,
`unit-origins.json`), `maps\`, `procedural_dungeons\`, `ai\` and `loot_tables\` are all in `server\defaults\` (the README files of
those folders stay next to the server). `Shared\Defaults\SettingsDefaults.cs` (compiled into the server, the launcher and
`SteambirdsGameFiles.exe`) creates each file in `server\`, with its subfolder, **only when it is not there**, at the first start of
whichever runs first. Nothing already there is overwritten. In the project tree and in `Launcher\dist` there is no `defaults\`
folder, so nothing happens there (`Build launcher.ps1` has the same rule for `dist`).

- **Settings** (the root files and each `_dungeonhost.json`) come back whenever they are missing: deleting one goes back to the
  release's values.
- **Data** (maps, rooms, `_dungeonassets.json`, AI files, loot tables) is given **once**: `server\defaults-delivered.txt` lists
  what this PC already got, so a file the player deletes stays deleted. Removing that list brings every missing file back.
- **New dungeons** (0.14.0): an entry of `defaults\dungeons.json` whose `type` the host's `dungeons.json` lacks is inserted into it
  as text, after the entry that comes before it in the release, keeping the host's values, comments, line ends and BOM
  (`Shared\Defaults\DungeonListDefaults.cs`). Each type is written down once in `defaults-delivered.txt`
  (`dungeons.json#<type>`), so an entry the host deletes stays deleted. Nothing else of a host setting is ever changed.

What this costs: an update **does not change a file the player already has**, even when nobody touched it. Files a release adds
are created; a fix to a shipped map, room, AI file or loot table reaches only a PC that does not have the file (delete it to get
the new one), and a file a release removes or renames stays on the old installs.

The first update from a release that still shipped the data next to the server (up to 0.10.x) depends on RecompLauncher. Its
guide says a file the last release had and the new one lacks "goes with the update, unless the game changed it" (DEVELOPERS.md,
read on 03/12/2026): the untouched ones would be removed and created again from `defaults\`, and the edited ones kept. That was
**not tried**: back up `server\maps`, `procedural_dungeons`, `ai` and `loot_tables` before that one update. Unzipping a release
over an old folder by hand removes nothing.

Why not just stop shipping the host settings and rely on the ones the server writes by itself: eight of the first ten can be
written by the server, and at least four of them differ from the shipped ones (checked on 29/11/2026, for the first six: the
shipped `stores.json` sells the flock founder token, the shipped `world.json` has another `maxDistance`, `items.json` and
`network.json` differ in a key or a comment). `dungeons.json` and `enemies.json` are never created by the server (it only adds a
release's new dungeons to an existing `dungeons.json`, from `defaults\`). `defaults\`
keeps a first install identical to the shipped files. A new host setting file has to be added to `$hostSettingFiles` in
`Build launcher release.ps1` (the script warns about a root `Server\*.json` that is in neither list), a new data folder to
`$releaseFolders`.

An update still replaces the programs, `lang\`, `plugin\`, the READMEs and `server\appsettings.json`.

## Updates

A folder where a release was extracted can update itself: Settings > General checks the latest GitHub release and, on Update,
downloads `SteambirdsLauncher-<version>-win-x64.zip`, checks the SHA-256 GitHub publishes with the file, and copies it over the
install with the same rule as unpacking a release by hand (programs, `lang\`, `plugin\` and `server\defaults\` are replaced;
accounts, maps, rooms, AI, loot tables, host settings and `launcher.json` are not). The running exe cannot replace itself, so a
copy of it waits until the launcher has closed, applies the zip and opens the launcher again.

That stays off when RecompLauncher started the program. RecompLauncher sets `RECOMPLAUNCHER=1`, and then the launcher does not
check and does not offer Update: RecompLauncher brings each release. A checkout of the project, and a build that is not the
published single-file exe, also refuse to replace themselves.

## Testing it

In RecompLauncher: Settings → Developers → turn on Developer tools → **Add a build** → pick `Launcher\dist` (made by
`Build launcher.ps1`, which copies `recomplauncher.json` next to the exe) or an unzipped release. Read the Developer tab, set it
up with the depot folder, change a setting and open `launcher.json`: only the keys of `recomplauncher.json` should change. Press Play:
the project's launcher opens with the game folder already set.

Checks that were run for this change are in `docs/update-notes-0.9.0.md`; what still needs a real run is in `CHECKLIST.md`
(section 17).

## Recomp Standards: what is met and what is not

| Standard | State |
|---|---|
| One data folder with a way to move it (`--data`, `RECOMPLAUNCHER_DATA`) | met (0.13.0): launcher, server and `SteambirdsGameFiles.exe`; checked on a scratch copy laid out like a release |
| `--game <folder>` option in `SteambirdsLauncher.exe` | met (0.13.0): a folder with `Steambirds.exe` is used and remembered in `launcher.json`; a bad folder says why and the launcher still opens |
| Controller-friendly launcher | met for the PLAY flow (0.13.0): D-pad or left stick moves, A presses, B goes back, LB and RB change tabs, Start opens PLAY and plays, right stick scrolls; only while the launcher is in front (`Launcher\Controller\`). `RECOMPLAUNCHER_MODE=bigpicture` maximizes the window and always shows the hint strip, `RECOMPLAUNCHER_PAD=playstation` renames the buttons. Tested with scripted input (`--controller-selftest`), not yet with a real pad. Typing text (the player name) still needs a keyboard |
| Linux and macOS builds | out of scope: the launcher and the depot are Windows only |
| Checking the game build before setup | `check.file` cannot read `version.bytes`; the tool and the launcher warn about another build, the setup screen does not (needs a new `check` in RecompLauncher) |
| Recomp Achievements | n/a here: it reports unlocks of recompiled games; this project's own progression lives on the server |
| Catalog entry | done: listed at https://recomplauncher.com/game/steambirds-alliance-revive (see below) |

### Catalog entry

The project is in the RecompLauncher catalog (submitted through https://recomplauncher.com/submit?platform=pc, platform PC, Windows only). What the entry describes, for the
next time it has to be edited or resubmitted: repo `Vithor14/Steambirds-Alliance-Revive`; the parts it supports are `recomplauncher.json` (one folder input, setup step `SteambirdsGameFiles.exe --prepare`,
settings, saves, folders), the data folder, `--game`, controller navigation. It is not a recompilation: the player brings their own Steam copy (depot 386011) and the release
installs the launcher, the server and the Quieter plugin. Players upgrading from a release that kept everything in `{install}` should restore their RecompLauncher save backup
or copy `server` from the old folder into `recompdata` by hand (say so in the release notes).
