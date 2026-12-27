# Steambirds Alliance Revive

<a href="https://recomplauncher.com/game/steambirds-alliance-revive"><picture><source media="(prefers-color-scheme: dark)" srcset="https://recomplauncher.com/assets/press/launcher/badge-light.svg"><img alt="Get it on RecompLauncher" src="https://recomplauncher.com/assets/press/launcher/badge-dark.svg" height="48"></picture></a>

**Steambirds Alliance** was Spry Fox's free flight-combat game on Steam. Its servers closed in 2021. This community project brings
it back with a rebuilt server and a launcher to play, host and create. It is unofficial, and the game is not included: Steam
downloads it with your own account.

**[Download](https://github.com/Vithor14/Steambirds-Alliance-Revive/releases/latest)** ·
**[Discord](https://discord.gg/sNwTk7T4mu)** ·
**[Report a problem](https://github.com/Vithor14/Steambirds-Alliance-Revive/issues)**

## Play

You need Windows 10 or 11, Steam, and Steambirds Alliance in your Steam library (it was free to play).

1. In the [latest release](https://github.com/Vithor14/Steambirds-Alliance-Revive/releases/latest), under **Assets**, download
   `SteambirdsLauncher-...-win-x64.zip`. The *Source code* files and the green **Code** button are not the program.
2. **Extract All** into a folder of your own (not inside `Program Files`) and open `SteambirdsLauncher.exe`. The program is not
   signed: if Windows warns you, click **More info**, then **Run anyway**.
3. Follow the setup window:
   - **Open the Steam console**, paste the command (Ctrl+V) and press Enter. Steam downloads about 770 MB. Do not use *Install*
     in your library: that version no longer has the game's content.
   - **Set up now**, with Steam open. The game opens, runs slowly for a few minutes and closes by itself.
   - Already have that download? Click **I already have the game...**
4. Click **PLAY**, choose a server and click the big **PLAY** button. *This PC* is your own server (it starts by itself). The list
   also has the community server and those on your network or VPN. For any other, use **Connect by IP**.

### Host for friends

- **Server** tab > **Start server**. Accounts and progress are saved on your PC, one account per Steam account.
- Friends on your network see it in their list. Over the internet, use a free VPN ([Radmin VPN guide](docs/radmin-vpn-guide.md))
  or forward the ports on your router.
- **Server > Network and multiplayer** shows the address to send, tests your router ports and has
  **Allow in the Windows Firewall**.

### Update

**Settings > General > Update** installs the newest version and keeps your accounts, maps and settings. The project is also on
[RecompLauncher](https://recomplauncher.com), which updates it for you ([how it works](docs/recomplauncher.md)).

## Create

Click **CREATE** on the first screen for the dungeon, room, enemy AI (with a simulator) and formation editors. Each has a built-in
tutorial and writes plain files that you can share.

[Maps](docs/map-format.md) · [Map scripts](docs/map-script.md) · [AI and formations](docs/writing-enemy-ai.md) ·
[Launcher guide](Launcher/README.md) · [Contributing](CONTRIBUTING.md)

## What is in the game

- Accounts, hangar, XP, skills, items and loot, crafting, stores and Pub quests
- Rebel City, the tutorial and its missions, the 17 recreated dungeons and community ones, the Combat Sim
- An open world of the original zones, and scheduled events
- Friends, flocks, squads and trade, over LAN, VPN or internet
- Launcher in English, Portuguese, Spanish, French and Simplified Chinese

Still missing: some special dungeon mechanics, two dungeons of later builds, the quest set pieces and the original AI of many
enemies. [CHECKLIST.md](CHECKLIST.md) has the state of every item and [docs/notes](docs/notes/) the changes of every version.

## Build from source

You need Windows, PowerShell, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) and, to build the plugins, your
own copy of the game with BepInEx (a release's setup installs both).

```powershell
git clone https://github.com/Vithor14/Steambirds-Alliance-Revive.git C:\Steambirds
cd C:\Steambirds
.\"Build launcher.ps1"
```

The result is in `Launcher\dist`. `Build launcher release.ps1` makes the zip of a release ([how](docs/releasing.md)).
Chat commands: [Chat commands.md](Chat%20commands.md).

| Path | What it is |
|---|---|
| `Server\` | Game server (.NET 8): HTTP login, UDP game servers, and the data files (maps, enemy AI, loot tables, settings) |
| `Launcher\` | WinForms launcher and editors |
| `Shared\` | Code that the server, the launcher and the tools have in common |
| `QuieterPlugin\` | BepInEx plugin for the game: client fixes and what only the client can do |
| `ExportPlugin\`, `GameFiles\` | `SteambirdsGameFiles.exe`, which takes the files the server needs from your copy of the game |
| `docs\`, `tools\` | Design notes and version notes; helper scripts |

## Credits

Made by the community. Thank you to:

- **Melchi** ([@Melchi88](https://github.com/Melchi88)): Workshop crafting and Pub quests, class ability fixes, the meowzaDB drop
  rates, the open world in rings with boss arenas and the Meowza island mission, Kai's boss fight and new enemy AI options.
- **Ulisesvolador**: the default Nexus (a recreation of Rebel City) and the *Steambirds Alliance Fan Guide*.
- **Yebin**: the arena of The Urchin's Sea and the Godleader Meowza fights.
- **Zacharias Xenakis** ([@Xarishark](https://github.com/Xarishark)): RecompLauncher support for the Discord status.
- **[meowzaDB](https://meowzadb.com/database/)**: the drop rates of the bosses and minibosses.
- **The fan wikis** (wiki.steambirds.com and Fandom): how the dungeons and bosses worked.
- **Spry Fox**, who made Steambirds Alliance.

## License

MIT, see [LICENSE](LICENSE). Steambirds Alliance and its assets belong to their owners; this project contains none of them.

Last reviewed: 26/12/2026.
