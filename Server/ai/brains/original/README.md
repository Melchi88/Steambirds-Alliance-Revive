# Original boss scripts

Last reviewed: 20/12/2026.

The AIs here are converted from the scripts the game's own config carried until version **190510_2231** (May 2019). Each file is named
`orig_<version>_<unit>.json`, so it never collides with an AI made by hand. What a script holds is small: shields, summons, a few guns that
turn on and off. Movement and most attacks are in no version of the game, so each file borrows them from what the project already used and
says so in its `description`. They are not proof of how the fight was in the final game: see `docs\original-boss-ai.md`. Eleven units that are
not bosses were added on 24/12/2026 (the Robot of Unusual Design and its mine layer, the Hound of Meowza, five locked treasures, a missile's
jet and two quest set-piece units): `docs\original-boss-ai.md`, *The eleven small units*. The three supply chests of The Dig name three of them.
*(reviewed 24/12/2026)*

## When one of them runs

1. A map or `enemies.json` type that names it (`"ai": "orig_190510_..."`), or a host who picks it in the launcher.
2. In the open world and for `/enemy <unit>`, only when `brains\world` has no AI for that unit.

So an AI made by hand always wins in the open world, and the original one is an option beside it.

## The resistance ladder

21 of the files carry `crowdResistance`, the ladder the bosses' older scripts ran (the more pilots within 30 units, the less damage the
boss takes: 3 pilots 90%, 5: 80% ... 36: 10%). Ten of them had it in their own older scripts: `sneezy`, `iceboss`, `smokeboss`, `octopus`,
`phoenix5`, `wavemaster`, `turbineking`, `bombboss`, `bansheeleader5` and `escortevilorb`. The script of 190510_2231 no longer has it, so the
numbers are those of the 2018 scripts, and the file's `description` says so. Eleven more got a copy as a reconstruction, because they name the
server's `standardBoss` table, which is in no file: `phoenix3`, `dragonsnake03`, `dragonsnake03_big`, `hypnotist`, `notra`, `sprinkles`,
`spiderboss`, `solarisplanet`, `solarisplanet2`, `solarissun` and `bansheeleader5treasureroom`; their `description` says so too, and deleting
the block takes it back. The other 15 files never had it (the eleven small units and four more). Where it comes from and what differs:
`docs\original-boss-ai.md`, *The resistance ladder*. *(reviewed 24/12/2026)*

## Remaking a fight

Do not edit these to match a video. Make a new AI for the unit in `brains\world` or `brains\dungeons\<dungeon>` (copy the original one
as a start, with **Duplicate** in the Enemy AI tab and **Move to folder**) and, for a dungeon, name it on the unit type of the map. The
file here stays as the record of what the script said.
