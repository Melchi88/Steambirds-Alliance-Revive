# Steambirds Game Files (`GameFiles\`)

Last reviewed: 20/12/2026.

`SteambirdsGameFiles.exe` takes from the player's **own copy** of Steambirds Alliance the files that cannot be published
on GitHub (they belong to the game), and puts them where the server and the map editor read them. It ships in the
launcher release zip (`Build launcher release.ps1`) and in the launcher package (`Build launcher.ps1`). (The server-only
release was removed on 23/11/2026: the launcher zip is the only package.)

## What it does

The launcher runs it by itself from its setup window (step 2, *Set up*: `--prepare --game <folder>`, with a progress bar and the output under *Show details*). It can also be run by hand at any time.

1. Finds the game: `--game`, `STEAMBIRDS_GAME`, then `<Steam>\steamapps\content\app_386010\depot_386011` (the folder of
   `download_depot 386010 386011 58813776496064724`). Without the game it shows the depot command and can open the
   Steam console.
2. Copies `Steambirds_Data\StreamingAssets\configBinary` and `version.bytes` (the build number) to the server's `data` folder. *(reviewed 21/12/2026)*
3. Installs **BepInEx 5** in the game folder when it is missing (official zip from
   `github.com/BepInEx/BepInEx/releases`, 64- or 32-bit by the header of `Steambirds.exe`; a `BepInEx_win_x64_*.zip`
   next to the tool is used instead, for PCs without internet) and copies `plugin\QuieterPlugin.dll` to
   `BepInEx\plugins`. The export mode is a plugin of its own, `plugin\SteambirdsExport.dll` (`ExportPlugin\`): it is put
   there just before step 4 opens the game and removed when the game has closed. Creates `steam_appid.txt`. Switches BepInEx's log window off (`[Logging.Console] Enabled = false` in
   `BepInEx\config\BepInEx.cfg`, `Shared\Game\BepInExConsole.cs`; the launcher does the same before it opens the game).
4. Starts the server of the package in its **map test mode** (`--test-map maps\map_maker_terrain.json`, the same as the map
   editor's *Play test*: one map, this PC only, ports 6543 / 1511 of `Shared\Network\MapTestPorts.cs`, a test pilot in
   `server\maptest\accounts`), so the host's accounts are never touched and a normal server can stay on. A test server already
   answering on port 6543 is used as it is. The map is the catalog of terrains: the player can fly around it while the export
   runs (it has no enemies). A deleted map is taken from `server\defaults\maps`; without one the game opens with no server.
   It then opens the game once, like the launcher's *This PC* (`OZY_URL=http://localhost:6543/ozy`, `-connecttolocal
   -connecttolocalport 1511`), with `STEAMBIRDS_EXPORT=<temporary folder>` and `-locale en-US -skipInitMenu` (no language
   picker). The test mode signs the EULA and the privacy policy for the pilot, so nothing waits for a click.
5. In that mode the export plugin (`ExportPlugin\GameFilesExport.cs`) waits for the game to load and for the pilot to be in the map
   (up to 90 s), says in the game's chat that the game will be very slow until it is done, that this is normal and that it closes
   by itself, then reports the progress there every few seconds (`GameFilesExport.Chat.cs`, plugin 1.37.0). The pictures have a fixed light of their own, so flying
   around changes nothing in them. It writes the data files to the
   BepInEx folder (`GameFilesExport.Data.cs`: only in this mode, a normal game session writes none), draws a top view of every floor piece and unit art with the game's own meshes,
   materials and light, plus one frame of every looping visual effect (`statefulEffects`: its particle systems are played for a
   moment and drawn with the same top camera), every bullet look a gun mount uses and the shot effects (`GameFilesExport.Bullets.cs`, plugin 1.36.0), writes `thumbs.json` and `export_done.txt`, and closes the game 10 seconds later.
6. Stops the server it started. That server also wrote the item catalog (`server\catalog\`, from the `configBinary` of step 2;
   it writes it at every start), so the catalog is not part of the project. The tool then copies: *(reviewed 21/12/2026)*

| From | To | Used by |
|---|---|---|
| `BepInEx\units_config.txt`, `actions_config.txt`, `mapinfo_config.txt`, `portraits_config.txt` | server `data\` | server (enemies, skill clouds, hints, portraits) |
| `BepInEx\ground_assets.txt` | `editor-assets\` | map editor (names of the floor pieces) |
| `ground\*.png`, `units\*.png`, `thumbs.json` | `editor-assets\` | map editor (pictures) |
| `effects\*.png` (plugin 1.24.0) | `editor-assets\effects\` | effect pickers of the map editor, the Enemy AI tab and the Formation tab |
| `emotes\*.png` (plugin 1.34.0) | `editor-assets\emotes\` | the *Icon over the head* list of an AI state (Enemy AI tab): the quick chats the game draws over a unit |
| `bullets\*.png`, `fx\*.png` (plugin 1.36.0) | `editor-assets\bullets\`, `editor-assets\fx\` | the shots of the Enemy AI simulator: one picture per bullet config, palette and hue, and the frames of the muzzle flash, hit sparks and element trails. Which of them each gun mount uses is in six columns of `units_config.txt` |

## Where it writes

| Package | Server data | Editor pictures | Plugin | Log |
|---|---|---|---|---|
| launcher (next to `SteambirdsLauncher.exe`) | `server\data` | `editor-assets` | `plugin\QuieterPlugin.dll` | `logs\game-files.log` |

The server output while the tool runs it goes to `logs\game-files-server.log`.

With `--data <folder>` (or `RECOMPLAUNCHER_DATA`) the tool writes in one data folder instead: the server data in `<folder>\server\data`, the pictures in `<folder>\editor-assets` and the logs in `<folder>\logs`. The server of the package is still started from its own folder, with `<folder>\server` as its working folder, and the missing host settings, maps, rooms, AI files and loot tables are created there from the package's `server\defaults`. `--server` and `--editor-assets` still win over it. Nothing is copied from an older install.

## Options

```
--game <folder>           game folder
--server <folder>         server folder
--data <folder>           one folder for what is written: server\, editor-assets\ and logs\ (default: RECOMPLAUNCHER_DATA, else next to the tool)
--editor-assets <folder>  where the map editor pictures go
--plugin <file>           QuieterPlugin.dll to install (default: plugin\QuieterPlugin.dll next to the tool)
--copy-only               only copy configBinary and the data files already in BepInEx (does not open the game)
--no-server               open the game without starting the test server (it stays on the title screen)
--no-pause                never ask or wait for Enter
--prepare                 the launcher's setup window (see below); implies --no-pause
```

## `--prepare`: the launcher's setup window

The setup window of the launcher runs `SteambirdsGameFiles.exe --prepare --game <folder>` (plus `--data <folder>` when it has
a data folder; `Launcher\Core\GameFilesTool.cs`). Without `--prepare` nothing below happens. With it the tool is `--no-pause` plus:

- **`progress 0.4 Text` lines**, from 0 to 1. While the game is open for the export, a line every 20 s says how long it has been and how
  many pictures were drawn (the bar creeps toward 0.85: the total is not known).
- **The reason last.** On a failure the last line printed is the last error ("Steam is not open. Open Steam, sign in, then press Set Up
  again."): the setup window shows that line. Exit code 0 only when the export ended as `ok`.
- **"Already built".** After an export that ended well it writes `server\data\game-files.stamp`: the game build (`version.bytes`) and the
  SHA-256 of the two plugins. The next run with the same build and plugins, with every file the export leaves still there and
  BepInEx in the game folder, only updates the plugin in the game folder and prints `progress 1 Already built`: a new release of the
  project does not open the game again. The stamp is removed before a new export and written after it. Bump `PrepareStamp.Format` when the
  tool writes other files.

While developing, from `C:\Steambirds` (after `Build launcher.ps1`, which leaves both plugins in `Launcher\dist\plugin`):

```powershell
dotnet run --project GameFiles -- --server Server --editor-assets Launcher\editor-assets --plugin Launcher\dist\plugin\QuieterPlugin.dll
```

## Code

| File | What it is |
|---|---|
| `Program.cs` | the steps above |
| `Options.cs`, `ToolLayout.cs` | command line and the folders of each package |
| `GameInstallation.cs` | game folder, Steam, build, architecture, `steam_appid.txt` |
| `BepInExSetup.cs` | BepInEx download and the two plugins |
| `LocalServer.cs` | starting and stopping the server in its map test mode, and finding the map |
| `ExportRun.cs` | opening the game in export mode and waiting for `export_done.txt` |
| `GameDataCopy.cs` | copying the files to the server and the editor |
| `PrepareStamp.cs` | `--prepare`: what the last complete export was made from ("Already built") |
| `..\Shared\Defaults\SettingsDefaults.cs` | shared with the server and the launcher: creates the host settings and the server's data from `server\defaults\` when they are missing (a release package, where this tool may run first) |
| `ConsoleUi.cs` | console and log |

The pictures are drawn by the export plugin, inside the game, because only the game knows how to read its own assets
(meshes, materials, the art pools of `PoolManager`). Nothing of the game is stored in this repository.
