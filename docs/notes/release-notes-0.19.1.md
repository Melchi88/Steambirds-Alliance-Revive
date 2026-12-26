# Steambirds Alliance Revive 0.19.1

**Status: not released.** English notes for GitHub. Full log: `docs/notes/update-notes-0.19.1.md`.

On top of 0.19.0. Client **201219.1413**. Plugin **Steambirds Quieter 1.43.0**: PLAY installs it.

## Play

- **Dungeon keys summon a drop ship:** it comes up under your plane, opens its doors and waits 60 seconds for everybody in the Nexus, then leaves. Fly into it to go to the dungeon.
- **Common enemies stay out of the boss fights:** in the open world, near a living boss's arena they turn around and fly away.
- **Time to loot:** after an event boss is killed, no enemy or boss spawns near its arena for 5 minutes.
- **Boss deaths:** bosses that leave a wreck play the game's light-beam prelude before the final explosion.
- **Bosses fly where they mean to:** a boss is no longer shoved off its way by the units it summoned.
- **Jinn** is rebuilt as four shielded phases. Phase 1 is a shield loop around his Flame Disc and its five small discs, a disc that circles him, then the burn window. His Holy Serpents fly out from him in short runs, chase a pilot they spot ahead and turn back when they stray too far. In phase 2 he shoots a disc ahead, a red rectangle showing the way first, that throws its small discs out around it, then draws them back in a spiral under a red warning circle; the disc goes back to him and it all repeats until it is destroyed. In phase 3 he returns to the middle of his arena, fires all his main guns, lets out three Jinn Infernos, balls of fire that hunt the nearest pilot, and throws his small discs out to a pentagon that faces and fires outward until they are destroyed or 45 seconds pass; then a disc circles him again as in phase 1. In phase 4 he fires his main guns, lets out six Infernos while he turns a full circle, and chases a pilot, faster than before, until all five small discs behind him are destroyed; then a last disc circles him, and he fights on without a shield until he falls.

## Hosts

- `world.json` `bossArenaFleeDistance` and `eventBossQuietSeconds`, and `dungeons.json` `keyCarrierSeconds` are new settings; older files get them by themselves.
- `/maxstats` puts the stat upgrades of your current plane at its class caps. `/enemy`, `/spawn`, `/guntest`, `/wreck` and the waves now place units around your plane in the open world.

## Editors

- **Enemy AI:** *Only vanish* lets a state send away the summons of one unit only, and *Stays near home* keeps a unit on its ground.
