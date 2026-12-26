# AIs of the open world

Last reviewed: 20/12/2026.

Put here the AI files made for units of the open world (`Server\world.json`). A unit nobody picked an AI for runs the one AI of this
folder whose `units` list names it; with none, the default AI of Settings > Units (`generic\generic_chase.json` until the host picks
another). A host can choose another AI for any unit in Server > Open world. See `Server\ai\README.md`.

Every file here is a reconstruction (the original AI is not in the game files), and its `description` says what a watcher sees.
Since 0.13.0 the folder holds the AIs of 20 world bosses (`<unit>_ai.json`: crawler, gargantua, hypnotist, jester, kaiju, kaiju3B,
kraken, notra, pharaoh, phoenix5, raceboss, raijin, raijin3B, solarissun, spiderboss, sprinkles, tank, teslahq, thunderboss and
thunderboss3B). Each one goes through the gun groups its unit data names, one state per group, and fires everything, faster, near the end
of the boss's health.

Four of them have a fight made for them:

- **Kai** (`kaiju`, since 0.18.0): `kaiju_ai` and the `kaiju*_ai` units it summons (the Hydrosphere, the Timed Bombs, the Tidal
  Cannons and Destroyers, the bubbles of the Breathing Vortex, the grenade hands, the orbs and the spear missiles).
- **Jinn** (`raijin`, all four phases written, still marked not finished): `raijin_ai`, four phases (limits at 75%, 50%,
  25%). Phase 1 is three AIs: Jinn keeps the clock, his Flame Disc (`raijinring_ai`) follows his state and summons five small Flame
  Discs (`raijinringminion_ai`), which follow the disc's state: a shield loop around the first disc, then a second disc that circles
  Jinn and drops its shield on its third lap, then the burn window. In phase 2 the disc shoots ahead, circles Jinn, throws its small discs out to circle it wide, draws them back in a spiral, then goes back to him and starts again until it is destroyed; Jinn fires `bfg2` instead of `bfg` while it has no shield (`summonInState`). In phase 3 he goes back to where he appeared (`arriveSeconds`), fires `main`, `main2` and `main3`, and lets three Jinn Infernos out (`raijinthunderball_ai`); the small discs of a new disc hold a pentagon fixed on the map (`absolute`), facing outward, for up to 45 s, then he repeats the second disc and the burn window of phase 1. In phase 4 he fires his three main guns again, lets six Infernos out in a full turn with `vortex` and `vortex2`, and chases a pilot at twice his usual creep firing `XXXgun`, `XXXgun2`, `XXXgun3` and `bfg` until the five small discs, circling the disc behind him without a shield, are destroyed; then he repeats the second disc and the burn window of phase 1 until he is destroyed. He stays on his arena (`homeLimit`) and a phase change sends only
  the Holy Serpents (`raijinminion`, `raijinminion_ai`: 1 s out from Jinn's middle, then runs of 3 s at a pilot seen in a cone, or after a random
  turn, and back to him past 15 units; every turn on the spot; flash1 only at a pilot in front) away (`despawnSummonsUnit`). *(reviewed 24/12/2026)*
- **Rei** (`thunderboss`, all four loops written, still marked not finished): `thunderboss_ai`, one loop four times (limits at 75%, 50%, 25%), the
  states `pN_return`, `pN_guard`, `pN_orbs`, `pN_nova`, `pN_burst` and `pN_open`. His shield holds until the three Defence Orbs (`thunderbossorb_ai`)
  are destroyed; `pN_open` ends after 15 s (the same loop again) or at the limit (the next one). He stays where he appeared. `thunderboltmini_ai` is one fork of
  lightning (three at a time while the orbs are out), `thunderbosscloud_ai` and `thunderbosscloud_outer_ai` the two rings of clouds of loops 1
  and 3, `thunderbossgridleader_ai` the lightning web of loop 2 (it summons the thirty `thunderbossgrid_ai` planes, which read its
  state), `thunderbossshieldblade_ai` (with `_middle_ai` and `_outer_ai`, one for each circle) and `thunderbolt_ai` the planes and the bolts of loop 4 (the bolt's
  root, which puts down its four pieces, `thunderbolt_zap5_ai` to `thunderbolt_zap20_ai`), `thunderbossthunderball_ai`, `thunderbosslightningwall_ai` and `thunderminion_ai` what comes out while he can be hurt. *(reviewed 26/12/2026)*
- **The Time Ghost** (`clockboss`, since 0.16.0): `time_ghost_ai` with the `time_ghost` formation (`..\..\formations\world\time_ghost.json`),
  `time_ghost_number_ai` for its twelve numbers and `time_ghost_hour_ai` / `time_ghost_minute_ai` for its hands.
