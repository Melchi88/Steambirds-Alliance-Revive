# Steambirds Alliance Revive 0.20.1

**Status: not released.** English notes for GitHub: `release-notes-0.20.1.md`.

Base: 0.20.0 (26/12/2026). Client **201219.1413**. Steambirds Quieter **1.46.0**.

## Help

- **Fix:** an animated help diagram no longer stops the launcher with "Out of memory". GDI+ refuses to draw a circle whose radius is almost nothing, once the 720-wide sheet is scaled to the page, and .NET turns that refusal into `OutOfMemoryException`. The map editor's dungeon diagram did this when the exit ring first appeared; the spark of a shielded gate and any other ring, dot or pie that grows from nothing could do the same. `Sketch` now leaves out a circle of radius under 1, and a diagram that still fails to draw leaves the rest of the page standing (`UI\Help\HelpFigure.cs`).

## Enemy AI: Jinn, the four phases

- **Jinn (`raijin_ai`, by Melchi88) is rebuilt as four phases**, replacing the gun-group AI of 0.13.0. He waits, shielded, until a pilot comes
  within 20 units or shoots him. Each phase (limits at 75%, 50% and 25% health) opens shielded and ends when its Flame Disc is destroyed:
  the shield drops and he creeps slowly toward the nearest pilot, locked on them until the next limit. One big hit never skips a phase.
- **Phase 1 (100% to 75%) is written**, with two new AIs, `raijinring_ai` (the Flame Disc) and `raijinringminion_ai` (the five small Flame
  Discs that circle it), which follow Jinn's state:
  - 5 s after the fight starts he calls six Holy Serpents, which come out of his middle. He turns to the pilot and keeps facing them all through phase 1 (but for the full turn below), at an even 48 degrees a second, slow
    enough for a pilot who boosts to get behind him. A shielded Flame Disc sits right behind him (2.4 units) and keeps that place as he
    turns, ringed by five small discs that circle it a lap every 1.2 s. Shielded, he loops: vortex 2 s, vortex2 alone 2 s, then vortex
    again while the small discs swing out wide (6 units, a lap every 4.8 s, spread evenly 72 degrees apart) firing tracers for 4 s, then
    they ease back in over 3.6 s, turning faster as their circle gets smaller, and lose their shield for 6 s while he fires vortex2 for 3 s.
  - When the last small disc dies the Flame Disc vanishes. After 4 s Jinn turns a full circle in 3 s, and halfway round a new disc and small
    discs appear behind him; he locks on the nearest pilot, starts firing his bfg (not before) and calls three Holy Serpents. The disc circles him
    at 6 units, a lap every 6 s, with its small discs firing tracers; they swing out on the second lap, which is cut short (4 s) and
    tighter (4.5 units). The third lap goes straight on from there: the disc eases out to 5.2 units in 2 s, a lap every 8 s, unshielded,
    with the game's weak spot rings (`weakspot_stateful`) on it for 1 s, then off for 3 s, over and over until it is destroyed.
    He fires bfg during the first two laps and bfg2 from the third on, until the waves of the burn window, where the bfg is back.
  - When it is destroyed his shield drops with one ring of shieldgone shots, the serpents and small discs vanish, and he fires vortex for
    2 s, then wave and wave2 in bursts of 1 s with 0.5 s pauses until 75%, with bfg2 during the vortex and bfg during the waves. They keep their own rhythm there: a
    state's `reload` reloads every gun of the state, so his bfg fired twice in a row at the start of the burn window and at each burst of
    waves; the ring of shieldgone shots now has a short state of its own and the states after it do not reload. That ring never came
    out before: shieldgone deals no damage in the game data, and the server only fires such a mount when the state lists it in
    `harmlessGuns`. It does now, and every phase's shield drop fires it once (phases 2 to 4 too).
  - The Flame Disc fires its own gun (main) all the time it is there.
  - From the disc's third lap the five small discs circle it in a "C", 7 units out and a lap every 4.8 s, with room inside for a few pilots to shoot the disc (the new *Spread over* option below).
- **Jinn's Holy Serpents have their own AI** (`raijinminion_ai`, by Melchi88), in every phase: born in Jinn's middle facing
  straight out, shielded for about 2 s, they fly out for 1 s (5.5 units), then in runs of 3 s at 5.5 units a second and make every turn on the spot before they fly on. They only shoot
  ahead: splash1 straight ahead all the time, flash1 (aimed) only while turning to and running at a pilot they saw. When a run ends, a
  serpent more than 15 units from Jinn turns to face him and runs back; one with a pilot in the cone in front (20 units, 60 degrees
  wide) turns to that pilot and runs at them; otherwise it turns 90 to 180 degrees to a random side and runs on. The cone is looked at
  when a run ends, not all along it. A reconstruction, checked in the simulator, not played in the game.
- **Phase 2 (75% to 50%) is written**, in the same three files:
  - At 75% his serpents go, six new ones come out, and he turns a full circle in 3 s where he is, shielded and not firing. He then faces the
    nearest pilot and a shielded Flame Disc appears in front of him with five small discs circling it tight, firing tracers all the time.
  - Before each launch the disc aims for 1 s on Jinn's nose, and the game's red rectangle (`dangerRect_3`, 9 units long) turns with it as he
    turns to the pilot. It is launched the way it points at the end.
  - The disc shoots straight ahead at 12 units a second for 1.1 s (about 13 units) the way Jinn pointed. From there it circles him, clockwise,
    wherever he creeps, and closes in on him (1.5 units a second, never nearer than 5.2 units), at the speed of
    its unshielded lap in phase 1: 45 degrees a second at 5.2 units, about 4.1 units a second.
  - Its small discs, still shielded, fly out from it in straight lines in 0.5 s, 72 degrees apart, to 7 units. Then its shield drops, with
    the weak spot rings on it for 1 s, then off for 3 s, as in phase 1, and they circle it out there for 8 s, a lap every 4.8 s.
  - Then the disc is shielded again and a striped red circle (6 units) marks it for 2 s. Meanwhile the small discs spiral back to it in 3 s, faster and faster (75 to 270
    degrees a second). They stay shielded and circle it tight until the disc is launched again.
  - 2.5 s after the circle is gone the disc, still shielded, glides back to Jinn in 1.5 s, moves in front of him
    and is launched again once he faces the nearest pilot, until it is destroyed.
  - All that time Jinn, shielded, creeps after the nearest pilot firing his bfg, or bfg2 while the disc has no shield. Whenever the disc is destroyed the small discs vanish, his
    serpents are replaced by six new ones, shieldgone fires once, the shield drops and he locks on the nearest pilot: bfg all along, with wave and
    wave2 for 1 s and 0.5 s pauses, until 50%.
  - The numbers to tune are listed at the top of `raijin_ai.json`. Checked in the simulator, not played in the game.
- **Phase 3 (50% to 25%) is written.** Everything in it but the burn window is shielded, and phases 1 and 2 play as before:
  - Jinn glides back to where he appeared in 3 s, however far he is, turning a full circle on the way. There his serpents are replaced by six
    new ones and he fires his three main guns (main, main2 and main3) together for 4 s.
  - Then three **Jinn Infernos** (`raijinthunderball`, new AI `raijinthunderball_ai`) come out of him at once, each its own way. They cannot be
    destroyed, fire both their guns all the time and fly after the nearest pilot at 4 units a second, turning only 30 degrees a second, so they
    overshoot one who dodges. They burn out after 9 s. A shielded Flame Disc
    appears right behind him with its five small discs, and he creeps after the nearest pilot firing his bfg.
  - 1 s later the small discs are thrown out, in half a second, to a pentagon 10.24 units round the place where Jinn is at that moment, a size at
    which the burst_2 shots of each small disc end where those of the next one end. It stays there while
    he and his disc go on. They face outward, lose their shield and fire burst, burst_2 and burst2 (rings of shots built round the way
    they point) until all five are destroyed or 45 s have passed since the Infernos came out; then they and their disc vanish.
  - He glides back to where he appeared in 3 s and repeats the second half of phase 1 with the same numbers: the full turn with a new disc, the
    lock, three more serpents and bfg, the disc's laps at 6 and 4.5 units, then unshielded at 5.2 with the small discs in a C and bfg2.
  - When the disc is destroyed everything he summoned vanishes (serpents and any Inferno left too), shieldgone fires once, the shield drops
    and the burn window of phase 1 runs until 25%: vortex with bfg2 for 2 s, then bfg with wave and wave2 for 1 s and 0.5 s pauses.
  - The numbers to tune are listed at the top of `raijin_ai.json`. Checked in the simulator, not played in the game.
- **Phase 4 (25% to 0%) is written.** Everything in it but the burn window is shielded, and phases 1 to 3 play as before:
  - At 25% Jinn is shielded at once and turns to the nearest pilot where he is, firing his three main guns (main, main2 and main3) together for 4 s.
  - Then six **Jinn Infernos** come out of him at once, the same as in phase 3 (they burn out after 9 s). As they do he turns a full
    circle in 3 s firing vortex and vortex2, his serpents are replaced by six new ones, and a shielded Flame Disc appears right behind him
    (2.4 units) with its five small discs.
  - Then he creeps after the nearest pilot, locked on them, at 1.2 units a second, twice his usual creep, firing XXXgun, XXXgun2 and XXXgun3 (three streams fixed on
    his body: 60 degrees to each side of his nose, and straight back) and his bfg. As he starts, the small discs lose their shield; they keep circling their
    disc tight, without tracers. He does not stop until all five are destroyed, with no time limit; their disc then vanishes.
  - He repeats the second half of phase 1 where he is, with the same numbers: the full turn with a new disc, the lock, three more serpents and bfg, the
    disc's laps at 6 and 4.5 units, then unshielded at 5.2 with the small discs in a C and bfg2.
  - When the disc is destroyed everything he summoned vanishes (any Inferno left too), shieldgone fires once, the shield drops and the burn
    window of phase 1 runs until he is destroyed: vortex with bfg2 for 2 s, then bfg with wave and wave2 for 1 s and 0.5 s pauses. An Inferno also goes out if he dies.
  - The numbers to tune are listed at the top of `raijin_ai.json`. Checked in the simulator, not played in the game.
- Jinn's files are still marked not finished, so a world with *Only spawn finished units* leaves him out. The whole fight is a reconstruction.
- Jinn never leaves the arena painted under him (20 units from where he appeared), and a change of phase sends only his Holy Serpents
  away: shots he summons as units will fly on.
- **New Enemy AI options, for any unit** (server, simulator and the Enemy AI tab, in every language of the launcher):
  - *Closes in by (units/s)* (`closeRate`) and *Turns up to (degrees/s)* (`revolveTo`), on an orbit with *Lock to the circle*: the circle shrinks
    or grows at a pace instead of in a set time, so states in a row go on as one, and the turn can speed up as the circle closes. Jinn's
    small Flame Discs spiral back into their disc this way, and the disc closes in on Jinn. Checked in the simulator and the real window,
    not played in the game.
  - *Arrives in (s)* (`arriveSeconds`), on a path: the whole way takes exactly that many seconds, however far it is, with the body spinning or
    facing the player meanwhile. One point 0 0 brings a boss back to where it was born (Jinn's phase 3). Checked in the simulator, not
    played in the game.
  - *Fixed on the map* (`absolute`, until now only for wander) on an orbit with *Lock to the circle*: the circle stays around where its center
    was when the state started, through every such state in a row. And *Around* has a new place, `summonerSummoner`, the unit that summoned
    its summoner. Jinn's small Flame Discs hold their pentagon with both. Checked in the simulator, not played in the game.
  - *A summon of its own is in state* (condition `summonInState`): a summoner can follow what its summons do, the other way round from
    *Summoner is in state*. Jinn changes his gun with his disc's shield. Checked in the simulator, not played in the game.
  - *Closer to its summoner than (units)* (condition `summonerWithin`): the other side of *Farther from its summoner than*.
  - *Only vanish* (`despawnSummonsUnit`): with *Its summons vanish*, only the summons of one unit go and the others stay. The editor's
    problem list warns when the AI never summons that unit.
  - *Stays near home (units)* (`homeLimit`, Whole AI > The unit): the unit never goes farther than this from where it was born, along x or y,
    whatever it does or whatever pushes it. Made for event bosses on their painted arena. Checked in the simulator, not played in the game.
  - *Spread over (degrees)* (`arc`, on an orbit with *Lock to the circle*): the units of one kind its summoner made share that many degrees of
    the circle, evenly from end to end, instead of the whole circle: five on 180 make a C, with the open side behind the center. They
    move there in *Closes in over*. On a circle that revolves the arc is centered where the units are, and their order is counted from one
    of them, not from a fixed heading: units that started the state a tick apart could take the same place, which bent Jinn's C.
    Checked in the simulator and the real window, not played in the game.
- **A locked orbit keeps up with a center that moves:** its units aim at where the center will be instead of trailing it by a quarter
  second of its flight, so they stay on their circle around a boss that flies. The Ambassador's cats and Jinn's small Flame Discs
  (which bunched up on one side of a moving disc) show it; around a center that stands still nothing changes. In the same way a place
  held on the summoner's body (no revolve) follows a summoner that turns instead of trailing it, so Jinn's Flame Disc stays right behind
  him as he turns (the Ambassador's cats and Meowza's health nodes keep their places better too).
- **A unit is no longer pushed around by what it summoned.** The server keeps enemies from stacking by pushing where they fly to away from any
  neighbour within 4 units, and a boss's own summons counted: Jinn's Flame Disc right behind him kept him flying the way he already pointed
  and its small discs swung his nose left and right, so he did not creep at the pilot (phases 2 to 4). Now he goes straight at them. It holds for
  every unit with summons (`Server\Enemies.Near.cs`); the summons still keep their distance from it, and other enemies push it as before. Found in the
  game; the fix was checked in the simulator with the server's push added, not played yet.

- **The simulator wakes new units as the server does:** a new unit does nothing for its first 0.3 seconds (or until its launch pod lands, when
  it comes in one, and it cannot be hurt before that). The simulator started its AI at once, so a chain of units that call one another could
  look right there and break in the game, as the first versions of Rei's lightning bolt did. The two now read the same numbers
  (`Shared\EnemyAi\AiBirth.cs`); nothing changes on the server.

## Enemy AI: Rei, the four loops

- **Rei (`thunderboss_ai`, by Melchi88) is rebuilt as one loop that runs four times** (100% to 75%, to 50%, to 25%, to his death), from a video of
  the fight. It replaces the gun-group AI of 0.13.0. He waits, shielded, until a pilot comes within 20 units or shoots him. He never leaves the
  spot he appeared on: he only turns to face the nearest pilot.
  - Shielded, he fires rings of stars while three Defence Orbs (`thunderbossorb`, 2 and 3) circle him. When all three are destroyed a striped
    red circle and rings of green stars show that the shield is about to go, he fires 108 lasers at once, and the shield drops.
  - While the orbs are out, three forks of lightning (`thunderboltmini`, new AI `thunderboltmini_ai`) branch out of him every 3.2 seconds, one
    ahead of him and the other two 120 degrees to each side: faint red for a second, then they strike.
  - **He can be hurt for 15 seconds or until his health reaches the limit of the loop, whichever comes first.** Three Rei Plasmas
    (`thunderbossthunderball`) fly out of him and hunt the nearest pilot, and three Suppressors (`thunderbosslightningwall`) drift away from him
    with their lightning walls. Then the shield is back and all he summoned is gone. When the time ran out above the limit, the same loop
    starts again.
  - Loops 1 and 3: two rings of six storm clouds (`thunderbosscloud`) hide him, the inner one turning clockwise and the outer one
    counter-clockwise, both fast (110 degrees a second) and so close together that
    their clouds overlap. They only form once a pilot is within 12 units.
  - Loop 2, the Defence Grid (`thunderbossgridleader`, `thunderbossgrid`): thirty small planes fly out to three rings, which turn
    slowly (the inner and outer ones clockwise, the middle one counter-clockwise), and a web of lightning lights up between them from the inside out, each part shown in red a second before (the inner sides, whose warning the game data aims at
    the pilot, by the dots of the inner ring). It goes out for 4 seconds and starts again. When the shield breaks the planes fly back to him.
  - Loop 4: twenty-four shielded planes (`thunderbossshieldblade`) circle him in runs of two to five on three circles, close and then
    wide. The circles turn slowly (10 degrees a second), each the other way from the one inside it, and the gaps between the runs never close,
    so there is always a way to fly and shoot through. While the planes are wide, the three Defence Orbs go out to 4.5 units and stay still;
    when the planes close in, the orbs come back and circle him as before. A lightning bolt
    (`thunderbolt`) strikes every 3 seconds from 11 seconds on: four pieces, each longer than the one before
    (its mounts zap5, zap10, zap15 and zap20), come out of him one right after the other, curving to one side, through the place where the
    nearest pilot will be when they show. The first three curve gently, 22 degrees at each joint, and the last one turns as far as it takes: with a
    near pilot the first three pass beside them and the last one comes back across them. The game's own rectangles for them (`dangerRectMid_1` to `_4`) flash twice, then they strike
    in the same order; then six plasmas come out, with one of
    his minions (`thunderminion`).
  - When he is destroyed he says his last words, with his portrait.
  - The numbers to tune are listed at the top of `thunderboss_ai.json`. Tuned over several test fights in the game.
- Rei's files are marked finished, so he also appears in a world with *Only spawn finished units*. The whole fight is a reconstruction. Golden Rei
  (`thunderboss3B`) keeps the AI he had.

## Open world: boss arenas and event bosses

- **Common enemies stay out of the boss fights.** An ordinary enemy that comes within 10 units of the arena of a living world boss or event
  boss stops chasing and shooting, turns around and flies straight away from it. Once clear it rests, and does not come back for a pilot
  who is still in the fight; a pilot outside who comes close, or a shot, wakes it. Bosses, their minions, the units a biome keeps (the
  Five Star, the train) and turrets are not affected, except Doctor Octo and the Jester: they have no arena of their own, so they and their minions keep out too. An event boss with no arena of its own has the zone around itself, wherever it flies.
- `world.json` `bossArenaFleeDistance` (default 10, 0 to 300, 0 = off) sets the line; it is in Server > Open world > World settings too
  and applies at once. An older `world.json` gets the key by itself. Not in the original game. Not played yet.
- **The ground of a killed event boss stays clear for 5 minutes.** Common enemies and bosses used to spawn there as soon as it died. Now
  nothing new spawns within the arena's safe zone (`bossArenaSafeZone`, 60 units) and common enemies still keep out of it until the time is
  up. An event boss with no arena of its own leaves the same zone around the place it died. World bosses at their own arenas and what the host
  places by hand are not held back. `/worldinfo` shows the seconds left.
- `world.json` `eventBossQuietSeconds` (default 300, 0 to 3600, 0 = off) sets the time; it is in Server > Open world > World settings too and
  applies at once. An older `world.json` gets the key by itself. Not in the original game.

## Boss deaths

- **Bosses that leave a wreck also play the game's `explosionPrelude`** (light beams and a glow that swell, shrink back and end
  in a last pulse, 4 seconds in all). It starts 3 seconds before the wreck is destroyed (3 s after the boss falls with the usual 6 s, and
  later or sooner for a wreck that lasts longer or shorter, `/wreck` with a time included), so the light shrinks back as the final
  explosion goes off and its last pulse plays under the blast: open world, dungeons, the drill of The Dig and `/wreck`. The final explosion
  and the 6 seconds are unchanged. `/wreck` without a time now lasts those 6 seconds too (it was 20), so it ends with the final explosion. No config of the game uses that effect, so its place is a reconstruction. Not played yet.

## Dungeon keys

- **A dungeon key summons a drop ship instead of moving you to the dungeon at once.** The carrier comes up right under your plane (beside you when another carrier, another player, the spawn point or a building's dock is in the way, so it takes nobody along by accident) with the game's own
  animation (15.5 seconds, nobody can enter yet), opens its doors and waits 60 seconds with the yellow countdown on it; at 0 it closes its
  doors and leaves. Fly into it to go to the dungeon. Every player of that Nexus sees it and can take it, also one who arrives while it waits.
- A key is not spent when a drop ship to the same dungeon is already coming up or waiting in that Nexus; the chat says so. Keys still only work in the Nexus.
- `dungeons.json` `keyCarrierSeconds` (default 60, 10 to 99) sets how long it waits. The place and the 60 seconds are a reconstruction; the
  animations and the countdown are the client's (`Server\Dungeons\KeyCarriers.cs`).

## Chat commands

- **`/enemy` and `/spawn` work in the open world.** The units appear in the ring around your plane and roam freely. They were
  held in a small square at the middle of the map, wherever you were. Dungeons are unchanged (the ring stays inside the room). Not played yet.
- **`/guntest`, `/wreck` and the waves (`/wave`, `/next`, `/boss`, `/encounter`)** had the same fault and the same fix. Not played yet.
- **`/maxstats`** puts every stat upgrade of the plane you are flying (maximum health, steam, damage, elemental damage and resistances...)
  at the cap the game gives its class, and refills its health and steam. Your other planes, the plane's level and its items stay as they are.
  It follows `chatCommands` of `network.json`, and the server console refuses it (`Server\Items\InventoryHandler.MaxStats.cs`). Not played yet.
