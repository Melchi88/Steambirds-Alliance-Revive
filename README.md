# Steambirds Alliance Revive

<a href="https://recomplauncher.com/game/steambirds-alliance-revive"><picture><source media="(prefers-color-scheme: dark)" srcset="https://recomplauncher.com/assets/press/launcher/badge-light.svg"><img alt="Get it on RecompLauncher" src="https://recomplauncher.com/assets/press/launcher/badge-dark.svg" height="48"></picture></a>

> **Join the community on Discord:** [discord.gg/sNwTk7T4mu](https://discord.gg/sNwTk7T4mu)

**Steambirds Alliance** was a free flight-combat game on Steam, made by Spry Fox. Its servers closed in 2021. This community
project brings it back: it rebuilds the server as close to the original as possible and adds a **launcher** to play, host and
create. It is unofficial, and the game is not included: Steam downloads it with your own account.

- [Play](#play): install it, and play alone or with friends
- [Create](#create): make dungeons and enemy AI
- [Build from source](#build-from-source): for programmers
- [Credits](#credits)

## Play

**You need:** Windows 10 or 11, Steam, and Steambirds Alliance in your Steam library (it was free to play).
Nothing else to install.

### 1. Download

1. Open the **[latest release](https://github.com/Vithor14/Steambirds-Alliance-Revive/releases/latest)**.
2. Under **Assets**, click the file named `SteambirdsLauncher-...-win-x64.zip`.

The *Source code* files, and the green **Code** button of the project's front page, are not the program: they will not run.

### 2. Extract and open

1. Right-click the downloaded file, choose **Extract All**, and pick a folder of your own, for example `C:\Games\Steambirds`
   (not inside `Program Files`).
2. In that folder, double-click `SteambirdsLauncher.exe`. Do not run it from inside the zip.
3. The program is not signed, so Windows may warn you the first time. If you downloaded it from the link above, click
   **More info**, then **Run anyway**.

### 3. First run: get the game

A setup window opens and does it with you:

1. **Download the game.** Click **Open the Steam console**, paste the command it copied for you (Ctrl+V) and press Enter.
   Steam downloads about 770 MB. Do not use the *Install* button of your Steam library: that version no longer has the game's
   content.
2. **Prepare it.** Click **Set up now** and keep Steam open. The game opens by itself, runs slowly for a few minutes and
   closes by itself: leave it open, and answer if it asks about language or terms.

Already have that version of the game? Click **I already have the game...** and pick its folder.

### 4. Play

Click **PLAY** on the first screen, choose a server and click the big **PLAY** button.

- **Alone:** choose *This PC*. The launcher starts a server on your computer by itself.
- **With others:** choose a server of the list (the community server, or one on your network or VPN), or type its address in
  **Connect by IP**.

### Play with friends: host a server

1. Open the **Server** tab and click **Start server**.
2. Friends on your home network see your server in their list. Friends elsewhere can join through a free VPN: follow the
   [Radmin VPN guide](docs/radmin-vpn-guide.md), step by step.
3. **Server > Network and multiplayer** shows the address to give them. If they cannot connect, click
   **Allow in the Windows Firewall** there. To host over the internet without a VPN, forward the ports listed on that page in
   your router.

Accounts, planes and progress are saved on the host's PC, one account per Steam account.

### Update

**Settings > General > Update** installs the newest version. Your accounts, maps and settings stay. To do it by hand,
download the new zip and extract it over the same folder.

**RecompLauncher:** you can also install it from [RecompLauncher](https://recomplauncher.com): press Play there and the same
launcher opens. It updates the project by itself ([how it works](docs/recomplauncher.md)).

**Something wrong?** Ask on [Discord](https://discord.gg/sNwTk7T4mu) or open an
[issue](https://github.com/Vithor14/Steambirds-Alliance-Revive/issues).

## Create

Click **CREATE** on the first screen: a map editor for dungeons, a room editor for the random (procedural) dungeons, an enemy AI
editor with a simulator, and a formation editor. They use the game's own art, taken from your copy, and write plain data files
that the server reads, so you can share your dungeons and bosses with the community.

- Maps: [map format](docs/map-format.md) and [map scripts](docs/map-script.md)
- Enemies: [writing an AI or a formation](docs/writing-enemy-ai.md)
- Sharing your work: [CONTRIBUTING.md](CONTRIBUTING.md)
- Every tab of the launcher: [Launcher guide](Launcher/README.md)

## What is in the game

Login and accounts, planes and hangar, XP and permadeath, skills, items and loot, workshop crafting, stores, Pub quests, Rebel
City (the Nexus), the tutorial and its missions, the 17 recreated dungeons and community ones, the Combat Sim, an open world of
the twelve original zones, scheduled events, friends and flocks, and multiplayer for LAN, VPN or internet.

Still missing: some special dungeon scripts, AI for some bosses and a few pieces of the island missions.
[CHECKLIST.md](CHECKLIST.md) has the state of every item, and [docs/notes](docs/notes/) the changes of every version.

## Build from source

For programmers. You need Windows, PowerShell, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and, to build
the plugin, your own copy of the game with BepInEx (a release's setup installs both).

```powershell
git clone https://github.com/Vithor14/Steambirds-Alliance-Revive.git C:\Steambirds
cd C:\Steambirds
.\"Build launcher.ps1"
```

This publishes the server, plugin and launcher into `Launcher\dist`. `Build launcher release.ps1` makes the zip of a release
([how a release is made](docs/releasing.md)). Chat commands: [Chat commands.md](Chat%20commands.md).

| Path | What it is |
|---|---|
| `Server\` | The game server (.NET 8): HTTP login and UDP game servers; maps, enemy AI, loot tables and settings as data files |
| `Launcher\` | WinForms launcher with the map editor, Room editor, Enemy AI and Formation tabs |
| `Shared\` | Code compiled into more than one project, so the server and the launcher agree |
| `QuieterPlugin\` | BepInEx plugin for the game client: client fixes and what only the client can do |
| `GameFiles\` | `SteambirdsGameFiles.exe`: takes the files the server needs from your own copy of the game |
| `docs\` | Design notes; `docs\notes\` has the update and release notes of every version |
| `tools\` | Small helper scripts |

## Credits

Made by the community. Thank you to everyone who made it possible:

- **Melchi** ([@Melchi88](https://github.com/Melchi88)): Workshop crafting and Pub quests, fixes to class abilities, the
  meowzaDB drop rates, the open world in rings with boss arenas and the Meowza island mission, Kai's boss fight and new enemy
  AI options.
- **Ulisesvolador**: the default Nexus (a recreation of Rebel City) and the *Steambirds Alliance Fan Guide*.
- **Yebin**: the arena of The Urchin's Sea and the Godleader Meowza fights.
- **Zacharias Xenakis** ([@Xarishark](https://github.com/Xarishark)): no second Discord status under RecompLauncher.
- **[meowzaDB](https://meowzadb.com/database/)**: the drop rates of the bosses and minibosses.
- **The fan wikis** (wiki.steambirds.com and Fandom): how the dungeons and bosses worked.
- **Spry Fox**, who made Steambirds Alliance.

## License

MIT, see [LICENSE](LICENSE). Steambirds Alliance and its assets belong to their owners; this project contains none of them.

Last reviewed: 21/12/2026.
