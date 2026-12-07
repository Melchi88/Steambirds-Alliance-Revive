# Discord feed of the deaths

A host can post **every death on their server** to a channel of their own Discord server: *John Doe died in the Bomb Factory at level 12*,
with the GIF of the death attached when there is one, and (if the host wants) a second line with the items the death cost. A death that has no
GIF is posted as plain text. Everything is set up in the launcher, in
**Server > Deaths > Discord**, which also holds the step-by-step guide to get the webhook address from Discord.

It sits on top of the death clips (`docs/admin-tools.md`, *Death clips*): the GIFs are the ones the players' games already make. The feed
adds nothing to the game or to the plugin; it is the server (and the launcher) only.

## What the host does

The guide in the tab, in short:

1. In Discord, open the server and the channel for the deaths (for example `#deaths`). You need the *Manage Webhooks* permission there.
2. Channel settings (the gear next to the name) > Integrations > Webhooks > New Webhook, pick the channel. The name of the webhook does
   not matter: the bot name set in the launcher is what the channel shows.
3. Click **Copy Webhook URL**.
4. In **Server > Deaths > Discord**, paste the address in the box (the *Paste* button reads the clipboard) and press **Send a test message**.
   A message must show up in the channel.
5. Turn on **Post every death to Discord** and press **Save**. The server reads the change at once; no restart.

The tab also opens Discord's own page about webhooks, checks the shape of the address while it is typed, and says in plain words what went
wrong when a test message fails (unknown webhook, no connection, too big, slowed down by Discord...).

## What is posted

- **The sentence** comes from a template, `message`, default `**{player}** died in **{theplace}** at level {level}`, which reads
  *John Doe died in the Bomb Factory at level 12*. Words in curly brackets: `{player}`, `{theplace}` (where, as it reads after *in*: *the
  Bomb Factory*, *Rebel City*, *the Open World*, *the Training Grounds*), `{place}` (the same without the article: *Bomb Factory*; the one to
  use in a sentence in another language), `{plane}`, `{level}` (the plane's), `{pilot}` (the pilot's level) and `{reason}`. `**text**` is
  bold. The tab shows a preview with a sample death. The article rule (`DiscordDeathText.ThePlaceName`): a dungeon, the Training Grounds and
  the Combat Sim take *the* (a name that starts with *The* keeps one, a name with a possessive such as *Meowza's Throne Room* takes none),
  Rebel City takes none, and the world takes *the* only under its default name *Open World* (a host's own world name stays as it is). A
  `discord.json` that still holds the first wording of the sentence (`**{player}** died in **{place}**, level {level}`, from the test
  builds) is moved to the new one when it is read.
- **The items the death cost** (`showLostItems`, off by default): when it is on and the plane was lost with items, a second line is added,
  from the template `lostItemsMessage` (default `Lost: {items}`): *Lost: Heavy Cannon, Plasma Engine, Repair Kit x2*. The list is the
  equipped items that were not salvaged, the cargo that was not kept and what did not fit in the storage (`items.json` decides all three:
  `docs/items-and-loot.md`), each name once with its count, in English, at most 15 different names and then *+N more*. The starter gear
  (tier 0 weapons, armor and engines) is not listed; a tier 0 consumable is. No line is added when nothing was lost: permadeath off, the
  Combat Sim, or every item saved.
- **The GIF** is attached when the death has one and `sendGif` is on. Otherwise the death is **posted as text only**: no GIF is never a
  reason to skip a death.
- A GIF bigger than `maxUploadMegabytes` (default 8; Discord takes 10 on a server without boosts), or one that Discord refuses as too
  big (HTTP 413, code 40005), is left out and the text is posted.
- Practice rooms (the Combat Sim and the Training Grounds) are not posted unless `combatSim` / `tutorial` are on.
- The deaths of the game on the host's own PC are posted too (`ownDeaths`, on by default).
- Names of players cannot do anything in the channel: they are escaped (no `@mentions`, no links, no formatting) and every post says
  `allowed_mentions: { parse: [] }`.

## Where each GIF comes from

The server never asks a game for anything. For a death, `DeathClips.Died` notes it first (the same note the death clips use), then the feed
decides how the GIF will arrive:

| The player's game runs on | The GIF | Wait |
|---|---|---|
| another PC, and the host keeps death clips (`death-clips.json` > `enabled`) | the game POSTs a copy to `/ozy/revive/death_clip` (`DeathClips.ReceiveAsync`); the feed gets the file when it is saved | up to `gifWaitSeconds` (default 20) |
| this PC (the host's own game) | read in place from `%USERPROFILE%\AppData\LocalLow\SpryFox\Steambirds Alliance` (the `GifCapture-<time>.json` the plugin writes next to each GIF: `kind` `death`, the player, a time within 15 s of the death); nothing is copied | up to `gifWaitSeconds`, looking once a second |
| another PC, and the host keeps no death clips | there is no GIF to wait for | none: posted at once, as text |
| any, with `sendGif` off or `gifWaitSeconds` 0 | none | none |

When the wait ends without a GIF the death is posted as text (the log says so).

Until Steambirds Quieter 1.31.1 every death of the host's own game was posted as text: the game never wrote the GIF of a death in a dungeon,
which sends the player back to the Nexus a moment after the crash (*Death clips* in `docs/admin-tools.md`). The plugin now writes it itself
about a second after the crash, well inside `gifWaitSeconds`; if a death of the host's game is still posted as text, the game's
`LogOutput.log` says why (*No death GIF: ...*).

The lost items come the same way, by themselves: `Game.RecordDeath` notes the death (`DeathClips.Died`, which returns its id), lets the account
lose the plane and its items (`PilotProgression.PlaneDestroyed`, then `InventoryHandler.PlaneDestroyed`, which returns the names of what was
lost) and then hands the list over (`DeathClips.ItemsLost` -> `DeathDiscord.ItemsLost`, an empty list when nothing was lost). That is the
same call, a few microseconds later; a death whose list never comes (an error in between) is posted without it after 5 seconds. The launcher warns, under the GIF options, when death clips are
off on the server, because then every death of a player on another PC is text only.

## Posting

One queue and one worker post one message at a time with a pause of 0.7 s between two (Discord allows about five a second per webhook), so a
burst of deaths cannot flood the webhook; more than 50 waiting are dropped with a log line (Discord unreachable, or a very busy server). A 429
(*slow down*) waits for the time Discord gives (up to 30 s, five tries at most) and tries again; a 5xx answer is tried once more after 2 s. A failure is only logged and written to `discord-status.json`; **nothing here can
stop, slow or fail a death**: the work runs on its own tasks.

The settings are read again just before each post, so a host who switches the feed off, or changes the sentence, is obeyed by the deaths that are
still waiting.

## The files

| File | Who writes it | Notes |
|---|---|---|
| `Server\discord.json` | the launcher (the server never creates it) | the host's settings, with comments (below). **Holds the webhook address.** |
| `Server\discord-status.json` | the server | how the last post went (time, ok, the failure, the text, with GIF or not, counters). Holds no address. The tab shows it. |

`discord.json` keys: `enabled`, `webhookUrl`, `botName` (default *Steambirds deaths*; Discord refuses a name with `discord` or `clyde` in it, so
those are not used), `message`, `showLostItems` (false), `lostItemsMessage` (`Lost: {items}`), `sendGif`, `gifWaitSeconds` (0 to 120, default 20), `maxUploadMegabytes` (1 to 100, default 8), `ownDeaths`,
`combatSim`, `tutorial`. The server reads the file again when it changes (at most once a second). A file the server cannot read keeps the
feed off, and the tab says so.

## The webhook address is a password

Whoever has the address can post in that channel. So:

- It lives **only** in `Server\discord.json` on the host's PC. It is never sent to a player, never put in `/revive/info`, never logged (the log
  and the tab show the webhook id and the first four characters of the token only), and a failure text has it removed before it is stored or shown.
- It is not in the repository (`.gitignore`), not in a release zip (`Build launcher release.ps1`: `$excludedRootFiles` and the forbidden file
  names; `Build launcher.ps1` does not copy it into `dist`), not in `server\defaults\` (so a fresh install has none), and not in the `saves` of
  `recomplauncher.json` (so not in a backup of the saves: after a reinstall the host pastes it again).
- The address box hides it (dots) until *Show* is pressed, so a host who streams their screen does not leak it.
- The feed only talks to `https://discord.com/api/webhooks/...` (and `discordapp.com`, `canary.discord.com`, `ptb.discord.com`): any other host,
  scheme or port in the file is refused before a request is made, so the file cannot make the server post somewhere else.
- If it leaks: delete the webhook in Discord and make a new one.

## Code

- `Shared\Discord\` (compiled into the **server** and the **launcher**, so the two agree): `DiscordWebhook.cs` (address check, masking, the
  request, the failure kinds), `DiscordDeathText.cs` (the sentence and the sample death), `DiscordSettings.cs` (the keys, their limits, the
  file text with its comments).
- `Server\Admin\DiscordSettingsFile.cs` (the live settings), `DeathDiscord.cs` (what is posted and how each GIF arrives),
  `DeathDiscord.Sender.cs` (the queue, the post, `discord-status.json`). `DeathClips.cs` calls `DeathDiscord.Died` for every death,
  `DeathDiscord.GifSaved` when a copy is saved and `DeathDiscord.ItemsLost` with what `Server\Items\InventoryHandler.cs`
  (`PlaneDestroyed`) says the death cost (`Server\Game.Units.cs`, `RecordDeath`, ties the three together).
- Launcher: `UI\DeathsPage.cs` (the two tabs, *Death clips* and *Discord*), `UI\DiscordFeedPage.cs` (the guide and the form),
  `Core\DiscordFeedFile.cs` (reads and writes `discord.json`, keeping its comments, and reads `discord-status.json`).

## Checked

- Server and launcher build. A test harness (77 checks) ran the real code against a local fake webhook: the request JSON and the multipart
  body, the escaping of names, the 429 retry, the too-big fallback to text, the queue, the wait for an uploaded GIF and for the host's own GIF,
  the text-only post when nothing arrives, the masking of the address in every output and the refusal of addresses that are not Discord's;
  the article rule, the items line (on, off, nothing lost, the list never told, counts, *+N more*, escaped names) and the move from the first
  wording of the sentence. The list of lost items that `InventoryHandler.PlaneDestroyed` builds was read, not run (it needs an account).
- The launcher tab was checked in the real window (English and Portuguese, dark and light): the guide, the address check, show / hide,
  paste, **Send a test message** against Discord (an unknown webhook answers 404 and the tab says so), save (the file with its comments),
  the status line, the long failure texts wrapping, the *death clips are off* warning, and the items option (the preview shows the second
  line, the items line is gray while the option is off, a file without the new keys is written again whole).

Not done: a post to a real channel (the test message and the deaths have only been aimed at the fake webhook and at a webhook Discord does
not know) and a real death played with the feed on. Not built: more than one channel, a different message for each place, posting other
events (a boss killed, a dungeon completed), and sending anything without the host's own webhook.
