# Steambirds Alliance Revive 0.20.0

**Status: not released.** English notes for GitHub. Full log: `docs/notes/update-notes-0.20.0.md`.

On top of 0.19.0. Client **201219.1413**. Plugin **Steambirds Quieter 1.45.0**: PLAY installs it.

## Thanks

**Thank you, Zacharias Xenakis ([@Xarishark](https://github.com/Xarishark)).** Under RecompLauncher, players now see only the game's Discord status, not a second one (pull request [#15](https://github.com/Vithor14/Steambirds-Alliance-Revive/pull/15)).

## Play

- **Enemies use the game's own rules:** slow, confuse, burn and the other status effects now work on them, units that cannot be confused are no longer stunned, new enemies take no damage for a second or two (they glow) and some regenerate.
- **Enemies can change size, opacity and tint** when a map's AI asks for it (needs the updated Steambirds Quieter plugin, which PLAY installs).
- **Open world:** no group spawns beside your plane, enemies the game leashes turn back when you pull them too far, enemies far from every pilot stand still until someone comes near (the game's own rule), and hosts get a home leash distance, an island timer (it warns you in the chat first) and a difficulty option, both off.
- **Portals:** live player counts on the Rebel City and world portals; a dungeon run takes no more pilots than its limit; the carrier of an item stays 30 seconds.
- **Bosses:** every boss, miniboss and boss part takes less damage the more pilots fly near it (the game's own ladder), and a host can change it unit by unit in Settings > Units. The Meowza fights go for the pilot with the best equipment, as the old Meowza did.
- **Mines:** the blast of the engineer's and the raptor's mines slows the enemies it reaches, more at a higher mine level.
- **Highlands robots:** the Robot of Unusual Design lays two laser towers when you fly within 15 units of it, and again every 6 seconds, and the mine-laying one lays up to three mines as it flies (from the game's own 2019 scripts).
- **The Dig:** the Abandoned, Ancient and Legendary Supplies stay shielded until you fly within 5 units of them (the game's own 2019 script), and a shot from further away does nothing.
- **Squads:** the radar shows your squad, and pilots within reach of each other fly together as the game's own rule says; in a squad the weaker pilots are lifted towards the strongest one near them, no higher than what a plane of the dungeon's or biome's tier has, and the stronger ones are lowered to that tier (the lowering needs the updated plugin). A host can turn it to grouping only or off.
- **Dungeons:** after the boss of Meowza's Throne or The Three Brothers a carrier opens to the next dungeon of the chain, a host can make a dungeon open only for some minutes of every hour, and in Rebel City the quest arrow points at the carrier of the dungeon your mission needs.
- **Weekday events:** besides double XP, the day's place gives better loot (one tier up) and more of its own catalysts.
- **Death:** a new server uses the rule of the game's last build: a plane that crashes stays in the hangar, its items wear one level and half of its upgrades are lost (a host can change every part).
- **Store:** a daily Sales shelf (four random products at 20% off, a new set every day), a host can plan sales with dates instead, the keys need rank 20 on the server too, and "Buy currency" is on and free.
- **Social:** each flockmate near you gives your plane up to 10% more XP (50% at most), trades in the open world cost a token, the chat has a speed limit that tells a spammer their lines are being dropped, and a friend can join you with Join Server even in a full open world, dungeon run or Rebel City.
- **Dungeon keys summon a drop ship:** it comes up under your plane, opens its doors and waits 60 seconds for everybody in the Nexus, then leaves. Fly into it to go to the dungeon.
- **Common enemies stay out of the boss fights:** in the open world, near a living boss's arena they turn around and fly away.
- **Time to loot:** after an event boss is killed, no enemy or boss spawns near its arena for 5 minutes.
- **Boss deaths:** bosses that leave a wreck play the game's light-beam prelude before the final explosion.
- **Bosses fly where they mean to:** a boss is no longer shoved off its way by the units it summoned.
- **Jinn** is rebuilt as four shielded phases. Phase 1 is a shield loop around his Flame Disc and its five small discs, a disc that circles him, then the burn window. His Holy Serpents fly out from him in short runs, chase a pilot they spot ahead and turn back when they stray too far. In phase 2 he shoots a disc ahead, a red rectangle showing the way first, that throws its small discs out around it, then draws them back in a spiral under a red warning circle; the disc goes back to him and it all repeats until it is destroyed. In phase 3 he returns to the middle of his arena, fires all his main guns, lets out three Jinn Infernos, balls of fire that hunt the nearest pilot, and throws his small discs out to a pentagon that faces and fires outward until they are destroyed or 45 seconds pass; then a disc circles him again as in phase 1. In phase 4 he fires his main guns, lets out six Infernos while he turns a full circle, and chases a pilot, faster than before, until all five small discs behind him are destroyed; then a last disc circles him, and he fights on without a shield until he falls.
- **Rei** is rebuilt as a shielded loop that runs four times. Forks of lightning branch out of him while his three Defence Orbs are out; destroy them and his shield drops for 15 seconds, or until he loses a quarter of his health; plasma balls hunt you and Suppressors spread lightning walls meanwhile. Two rings of storm clouds hide him in the first and third loop, a web of lightning spreads across the arena in the second, and in the last three broken circles of shielded planes turn, open and close round him, with gaps to slip through, while lightning bolts curve out of him to where you are.

## Editors

- **Help with tutorials:** every editor (Map, Room, Enemy AI, Formation and Settings > Units) has a step-by-step tutorial with animated diagrams, pictures of the editor with numbered parts, buttons that show you where something is and a ready-made example to load (nothing is saved until you do). A line at the top offers it the first time, and the whole help was brought up to date and translated into Portuguese.
- **Enemy AI:** a long list of new things an AI can do, taken from the game's own scripts (damage taken per state, health changes, markers, variables, words between units that a map script can hear, which pilot to go for, random ways out, bullet speed and reach, the look of a state), and a strip with the game's rules for the unit you edit.
- **Unit types:** the fields the server already read now have a place in the editors, in the map editor's Unit types page and in a *More settings* part of the Enemy types list: passes through walls, boss minion, aim lead, how close it comes and when it starts attacking, the status paint, the wreck of a death with its effects, and the game's own rules for the unit (regeneration, seen by the AI, never freezes, counts as a kill, immune to effects), each with the game's value beside it.
- **Weapons:** the weapon list is now a card for each mount, with its color in the simulator, its element (Burn, Slow, Lightning...) and, when you open it, its strength, scatter, turn, piercing and the rest of what the game does with the bullets; buttons pick all, none, the inverse or one element, and a wide view gives the editor the whole window. The simulator scatters, turns and pierces its shots the same way.
- **Map editor:** a *Hints* tab to add the game's own hints, bubbles, conversations and fireworks to a map, a script action to start the auto-teleport, and a *Next dungeon* section that the server now follows.
- **Undo and Redo** in the Enemy AI tab (Ctrl+Z, Ctrl+Y).
- **Enemy AI:** *Only vanish* lets a state send away the summons of one unit only, and *Stays near home* keeps a unit on its ground.

## Launcher and server

- **Help in the Client and Server tabs:** every **?** was rewritten to say in plain words what the setting does, its default, when it takes effect and whether players need a newer plugin, with pictures and animations where they help. Press **F1** (or **Help (F1)**) for the help of the page on screen, with a step-by-step tutorial to play on a server or to host your first one. Clicking a **?** again now closes it, and **F1** works right after you switch tabs (in the editors too). All in English and Portuguese.
- **A Crafting page** (turn Workshop recipes on or off and choose what each one makes) and a **Sales tab** in Store, with a new product picker and one compact bar to change many products at once.
- **New settings pages:** Server > Quests, *Home leash*, *Freeze*, *Difficulty*, *Hints and events* in Open world, *Difficulty*, *Joining* and *Freeze at* in Maps and dungeons, and *Currency packages* in Store (on by default, free).
- **Settings > Units:** a *Role* column (boss, miniboss, boss part, spawn, common) and a *Crowd resistance* column, so a host can give any unit the game's ladder, none, or a formula of their own, without touching a dungeon or the world.
- **Portuguese** texts for everything new.
- **Three more languages:** the launcher now speaks Spanish, French and Simplified Chinese, the other languages of the game (Settings > General). They were translated with AI: tell us what reads wrong.
- **Your public IP, when your router is ready:** Server > Network and multiplayer now tries every port of your running server through your router, marks each one open or closed, and adds your public IP to the addresses to share when they are open. No website is asked. (On a router that does not let a PC reach its own public IP it says "not confirmed" and lets you copy the IP.)
- **"How other players join", redesigned:** the addresses as tiles with a Copy button, a checklist that shows what is still missing, and a title you can click to fold it away (folded, it still shows the address to send).
- **One Discord status under RecompLauncher:** it no longer adds a status of its own while the game runs (with a RecompLauncher version that reads this setting).
- **A lighter server tick** in a busy open world: about 40% faster and about fifty times less memory allocated per tick.
- **The Enemy AI tab opens about half a second faster**, and the checks of the AI and formation files are in Portuguese too.
- `world.json` `bossArenaFleeDistance` and `eventBossQuietSeconds`, and `dungeons.json` `keyCarrierSeconds` are new settings; older files get them by themselves.
- `/maxstats` puts the stat upgrades of your current plane at its class caps. `/enemy`, `/spawn`, `/guntest`, `/wreck` and the waves now place units around your plane in the open world.

## Updating from 0.19.0

The update brings the release's maps, enemy AI, formations, rooms and loot tables. If you changed one of them, your copy goes to `server\_backup\update-<date>`. Your settings stay, and your older settings files get the new keys with their comments.
