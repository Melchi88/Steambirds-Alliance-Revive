# Steambirds Game Files (`GameFiles\`)

`SteambirdsGameFiles.exe` takes from the player's **own copy** of Steambirds Alliance the files that cannot be published
on GitHub (they belong to the game), and puts them where the server and the map editor read them. It ships in the
launcher release zip (`Build launcher release.ps1`) and in the launcher package (`Build launcher.ps1`). (The server-only
release was removed on 23/11/2026: the launcher zip is the only package.)

## What it does

The launcher runs it by itself after it downloads the game from Steam (first-run window and Client tab: `--game <folder> --no-pause`, with a window that shows the output). It can also be run by hand at any time.

1. Finds the game: `--game`, `STEAMBIRDS_GAME`, then `<Steam>\steamapps\content\app_386010\depot_386011` (the folder of
   `download_depot 386010 386011 58813776496064724`). Without the game it shows the depot command and can open the
   Steam console.
2. Copies `Steambirds_Data\StreamingAssets\configBinary` to the server's `data` folder.
3. Installs **BepInEx 5** in the game folder when it is missing (official zip from
   `github.com/BepInEx/BepInEx/releases`, 64- or 32-bit by the header of `Steambirds.exe`; a `BepInEx_win_x64_*.zip`
   next to the tool is used instead, for PCs without internet) and copies `plugin\QuieterPlugin.dll` to
   `BepInEx\plugins`. Creates `steam_appid.txt`. Switches BepInEx's log window off (`[Logging.Console] Enabled = false` in
   `BepInEx\config\BepInEx.cfg`, `Shared\Game\BepInExConsole.cs`; the launcher does the same before it opens the game).
4. Starts the server of the package (or uses one already answering on the HTTP port of `network.json`) and opens the
   game once, like the launcher's *This PC* (`OZY_URL=http://localhost:<port>/ozy`, `-connecttolocal`), with
   `STEAMBIRDS_EXPORT=<temporary folder>`. The game gets `-locale en-US -skipInitMenu` (no language picker) and the server the tool
   starts gets `STEAMBIRDS_ACCEPT_LEGAL=1` (it signs the EULA and the privacy policy for the pilot), so nothing waits for a click.
5. In that mode the plugin (`QuieterPlugin\GameFilesExport.cs`) waits for the game to load, writes the data files to the
   BepInEx folder (`GameFilesExport.Data.cs`: since plugin 1.31.0 only in this mode, a normal game session writes none), draws a top view of every floor piece and unit art with the game's own meshes,
   materials and light, plus one frame of every looping visual effect (`statefulEffects`: its particle systems are played for a
   moment and drawn with the same top camera), writes `thumbs.json` and `export_done.txt`, and closes the game.
6. Stops the server it started and copies:

| From | To | Used by |
|---|---|---|
| `BepInEx\units_config.txt`, `actions_config.txt`, `mapinfo_config.txt`, `portraits_config.txt` | server `data\` | server (enemies, skill clouds, hints, portraits) |
| `BepInEx\ground_assets.txt` | `editor-assets\` | map editor (names of the floor pieces) |
| `ground\*.png`, `units\*.png`, `thumbs.json` | `editor-assets\` | map editor (pictures) |
| `effects\*.png` (plugin 1.24.0) | `editor-assets\effects\` | effect pickers of the map editor, the Enemy AI tab and the Formation tab |
| `emotes\*.png` (plugin 1.34.0) | `editor-assets\emotes\` | the *Icon over the head* list of an AI state (Enemy AI tab): the quick chats the game draws over a unit |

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
--no-server               open the game without starting the server
--no-pause                never ask or wait for Enter
--prepare                 setup step of RecompLauncher (see below); implies --no-pause
```

## `--prepare`: the setup step of RecompLauncher

[RecompLauncher](https://recomplauncher.com) runs `SteambirdsGameFiles.exe --prepare --game <folder> --data <folder>` on its setup screen
(`recomplauncher.json`, `docs\recomplauncher.md`). Without `--prepare` nothing below happens. With it the tool is `--no-pause` plus:

- **`progress 0.4 Text` lines**, from 0 to 1. While the game is open for the export, a line every 20 s says how long it has been and how
  many pictures were drawn (the bar creeps toward 0.85: the total is not known).
- **The reason last.** On a failure the last line printed is the last error ("Steam is not open. Open Steam, sign in, then press Set Up
  again."): the setup screen shows the last 10 lines. Exit code 0 only when the export ended as `ok`.
- **"Already built".** After an export that ended well it writes `server\data\game-files.stamp`: the game build (`version.bytes`) and the
  SHA-256 of the plugin that exported. The next run with the same build and plugin, with every file the export leaves still there and
  BepInEx in the game folder, only updates the plugin in the game folder and prints `progress 1 Already built`: a new release of the
  project does not open the game again. The stamp is removed before a new export and written after it. Bump `PrepareStamp.Format` when the
  tool writes other files.

While developing, from `C:\Steambirds` (after `Build plugin.ps1`):

```powershell
dotnet run --project GameFiles -- --server Server --editor-assets Launcher\editor-assets --plugin QuieterPlugin\bin\Release\net46\QuieterPlugin.dll
```

## Code

| File | What it is |
|---|---|
| `Program.cs` | the steps above |
| `Options.cs`, `ToolLayout.cs` | command line and the folders of each package |
| `GameInstallation.cs` | game folder, Steam, build, architecture, `steam_appid.txt` |
| `BepInExSetup.cs` | BepInEx download and the plugin |
| `LocalServer.cs` | starting and stopping the server, ports of `network.json` |
| `ExportRun.cs` | opening the game in export mode and waiting for `export_done.txt` |
| `GameDataCopy.cs` | copying the files to the server and the editor |
| `PrepareStamp.cs` | `--prepare`: what the last complete export was made from ("Already built") |
| `..\Shared\Defaults\SettingsDefaults.cs` | shared with the server and the launcher: creates the host settings and the server's data from `server\defaults\` when they are missing (a release package, where this tool may run first) |
| `ConsoleUi.cs` | console and log |

The pictures are drawn by the plugin, inside the game, because only the game knows how to read its own assets
(meshes, materials, the art pools of `PoolManager`). Nothing of the game is stored in this repository.
