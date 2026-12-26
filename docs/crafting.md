# Crafting at the Workshop

Last reviewed: 20/12/2026.

Code in `Server\Crafting\`, host settings in `Server\crafting.json`, each account's partial progress in
`accounts\<key>\inventory.json` (`craftingProgress`). Build 201219.1413. Not tested in the game yet.

## How the original worked

A crafting recipe is a **quest**. All of them are in `Quests/quests_crafting` of the configBinary (580 entries, 181 of them
`obsolete`, so 398 active). They inherit `crafting_template`: `type: crafting`, `permanent: true`, `completeAtGiver: crafter`,
`replayConfig`/`replayInstance: immediate`. The quest giver `crafter` (config `questGivers`: `categorize`,
`sortAcquiredAboveOther`, `showDescriptions: false`) is the Workshop of Rebel City. A recipe is never used up: once crafted it can
be crafted again right away.

A recipe is a list of goals the player hands in:

| Goal type | Fields | Paid from |
|---|---|---|
| `collect` | `target`, `items[].id` | cargo items; equippable items are picked by the player in the Workshop |
| `ingredient` | `target`, `ingredient` | the ingredient wallet (`ClientUpdateIngredients`) |
| `currency` | `target`, `currency` | a currency (only `craft_summon_orbitroid`: 30000 newscrap) |

`partialCompletionAllowed` (the 16 `craft_craft_nanite_*` recipes: 5 `upgrade_*` each) lets the player hand in part of a goal
and come back later. The client keeps what was paid in `PlayerQuestData.goalProgress` and says so in the confirmation box
("Partially crafting a new item...").

This matches the patch notes of the crafting update: ingredients take no cargo space, tiered items are upgraded with copper up to
T8, catalysts are needed for SPEC and ELEM items, the old crafting items were migrated (`obsoleteMigrateTo` on the old items in
`Items/crafting` and on the old recipes), a confirmation box was added, and recipes you cannot use are hidden.

### Recipe families

| Family | Ids | Cost |
|---|---|---|
| Copper upgrade path | `NEW_fusion_<type>_<N>`, N = 1..8, 12 main families (laser, machinegun, shotgun, sniper, triple, wasp, strike, sword, armor, 3 engines) and 14 secondaries | the T(N-1) item + copper: 1, 3, 5, 15, 25, 75, 175, 375 |
| SPEC weapons | `NEW_craft_<spec>_8`, `NEW_fusion_<spec>_9`, `_10` (10 specials: laser_moon, machinegun_wide...) | T8: elemental steel + island catalyst + dungeon catalyst; T9/T10: previous tier + steel + catalysts + `catalyst_E` |
| ELEM gear | `NEW_fusion_<type>_<element>_9`, `_10` (9 families x 5 elements) | previous tier + the element's steel (red fire, blue water, yellow lightning, white ice, purple poison) + dungeon and boss-arena catalysts + `catalyst_E` (weapons) or `catalyst_M` (armor) |
| Unique T10 | `NEW_fusion_<name>_10` (22: hadouken, laser_snake, machinegun_kraken...) | T9 item + Dark Steel + catalysts + `catalyst_M` |
| Boss trails | `NEW_craft_trail_*`, `craft_trail_orbitroid_wake` | 50 boss gems |
| Nanites | `NEW_craft_craft_nanite_copper` (500 copper), `craft_craft_nanite_*` (5 `upgrade_*`, in parts) | |
| Ingredient bundles | `craft_catalyst_*_x10` | 10 of a catalyst |
| Conversions | `convert_<steel>`, `convert_copper` | an old `ingredient_*_x10_ingpickup` item |
| Others | `craft_summon_orbitroid` (Pain Idol), `craft_token_of_note` (feather event) | |

### What each recipe makes (reconstruction)

The client config has **no output**: `rewardCategory` only groups the recipe in the Workshop (`craft_category_*` texts). The
output came from the original server. It is rebuilt here, in this order (`CraftingRecipes.FindOutput`):

1. `crafting.json` `outputs` (the default file lists the 12 recipes the next rules do not cover).
2. The recipe name without `NEW_` and then `fusion_` or `craft_`: `NEW_fusion_laser_8` -> `laser_8`,
   `NEW_craft_trail_boss_avatar` -> `trail_boss_avatar`, `craft_craft_nanite_damage` -> `craft_nanite_damage`. All 350 tier
   recipes match an item of the game, and the texts agree (`NEW_fusion_laser_fire_9` = "Fusion: Flame Laser II").
3. A recipe that only hands in an ingredient pickup item gives that ingredient (`convert_copper`: one
   `ingredient_copper_x10_ingpickup` -> 10 copper).

The defaults in `crafting.json`: the 9 bundles make `ingredient_<catalyst>_x10_trade` (tradeable "Synthetic Bone (x10)"),
`craft_trail_orbitroid_wake` makes `trail_wake` ("Craft: Wake Trail"), `craft_summon_orbitroid` makes `summon_orbitroid`
("Pain Idol": used at the Mysterious Spiky Box at the end of The Three Brothers, it opens a carrier to The Urchin's Sea,
`docs/dungeon-server.md`), `craft_token_of_note` makes `create_flock_token`. The server log says how many outputs came from each rule.

The output is always pristine (condition 0, never supercharged), as the client's confirmation box says.

## Messages (client build 201219)

Field order read from the IL of `Assembly-CSharp.dll` (`WorkshopUI`, `QuestManager`, `QuestInstance` and the serializers).
`Server\Crafting\CraftingWire.cs` has the byte layout.

1. Docking: `ServerEnterQuestGiver("crafter")` `54195` (and `ServerRequestGiverQuests` `54191` when the building appears). The
   server answers `ClientReceivePlayerQuests` `54090` (recipes paid in part) and `ClientReceiveGiverQuests` `54192` with every
   enabled recipe. Key = config id (a permanent quest uses its config id as the instance id and is always visible); `configHash`
   is never read by the client. The Pilot's Pub (`tavern`) still gets an empty list from `Game.Rpc.cs`.
2. The client hides what is not relevant (`QuestInstance.ShouldShowInCraftingUI`): a recipe whose `collect` goal needs an
   equippable item is hidden while the player has none, unless "Show all recipes" is on. Obsolete recipes never show.
3. Selecting a recipe asks `ServerRequestQuestRewards` `54197`; the answer `ClientReceiveQuestRewards` `54198` carries the
   output (`QuestRewardData`: type Item / Ingredient / Currency, id, amount) for "Crafts into:".
4. Craft (after the confirmation box): `ServerAcceptQuestAtGiver` `54194` for a recipe not started, `ServerCheckQuestAtGiver`
   `54193` for one in progress. When the recipe needs equippable items, the player picks them and the `...WithLocatedItems`
   versions (`54188`, `54189`) carry their `InventoryPosition`s. The positions do not say plane or storage (the picker shows
   both): the server tries the live plane first, then the storage.
5. The server pays (`CraftingHandler.Pay`, all inside the inventory lock; nothing changes when it refuses): ingredients and
   currencies from the wallet; items from the picked positions, then the plane cargo, then the storage (never a favorite). A goal
   without `partialCompletionAllowed` must be paid in full. The output item needs a free slot in the cargo or the storage (slots
   freed by the payment count).
6. Answers: `ClientRemoveInventoryItem` per item paid, `ClientUpdateIngredients` (whole wallet), `ClientUpdatePlayer`
   currencies, `ClientInvAdd` for the output, `ClientReceivePlayerQuests` (the recipe leaves the list, with `completedOutcomes`
   true so it is not shown as abandoned) and `ClientReceiveQuestCompletionInfo` `54196` (the "Crafted:" splash). A refusal
   goes to the chat ("Crafting: you are missing 15 ingredient_copper.").

## Ingredients and where they dropped

56 ingredients in `ingredients` (stack caps: copper 1000, sim gems 2000, catalysts 100, the rest 300). Their texts
(`Texts/en-US/ingredient`) say where they were found:

| Ingredient | Found in |
|---|---|
| `ingredient_copper` | island missions |
| `ingredient_<red/blue/yellow/white/purple>steel` | Daily Bounties |
| `ingredient_darksteel` | Weekend Bounties |
| `ingredient_catalyst_D_<dungeon>` | one per dungeon (bomb = Bomb Factory, obstacle = Laser Playground, arena1 = The Arena, grind = Home for Special Children, sky = Apex Military Academy, eye = Crypt of Cathulhu, ice = Frozen Owl Monastery, fire = Reeducation Camp, snake = Venom Compound, thief = The Vaults, arena2 = The Elder Arena, space = Super Secret Base, temple = Temple of Bast, rescue = The Dig) |
| `ingredient_catalyst_B1_*` / `B2_*` / `B3_*` | Boss Arena missions L1–L12 / L13–L19 / L20 (`_1` = 1 boss or miniboss, `_2` = 2 bosses, `_3` = 3 bosses) |
| `ingredient_catalyst_O_*` | regions of The Island (Mecha Hunting Grounds, Local Guard Post, Poison Farms, Dog Base, Graveyard, Fishing Zone, Robot Factory, Hospital Area, Egyptian Dig, Noble Estates, Imperial Palace) |
| `ingredient_catalyst_E` (Soul Crystal) | event boss missions |
| `ingredient_catalyst_M` (Meowzanium) | final boss missions |
| boss gems (`doomsdaygem`, `arenagem`, `venomgem`...) | their boss (already in `loot_tables\meowzadb\`) |

**Drops (28/11, a reconstruction):** `Server\loot_tables\ingredients\` holds `extra` loot tables, rolled on every kill on top of
the unit's own loot, with server conditions on the kill (`place`, `dungeon`, `region`, `boss`, tier). They drop ingredient
pickup bags (`ingredient_<id>_x<N>_ingpickup`); the amount goes to the wallet on pickup.

- Copper: 35% of regular enemies in the open world, 15% in dungeons, 1 / 3 / 5 / 10 by tier (0-3, 4-6, 7-8, 9-10); bosses 15
  (tier 6 or less) or 25. The copper path T1 -> T8 costs 674.
- `catalyst_D_<x>`: in its dungeon, regular 4% (1), bosses 3 (70%) or 5.
- `catalyst_O_*`: in its world region (the zone under the enemy), regular 5% (1), bosses 3.
- `B1`/`B2`/`B3`: every boss outside the tutorial, by boss tier (0-6, 7-8, 9-10), kind `_1`/`_2`/`_3` at 45/35/20%, 3 each.
  There are no Boss Arena missions to drop them from.
- `catalyst_E`: half of the open-world bosses (2). `catalyst_M`: bosses of `DungeonFinalBoss*` and `Dungeon3Brothers` (3).
- Steels: from the Pub's bounties, as in the original (`docs\quests.md`): each boss bounty pays the steel its text names
  (20), the squad bounties 20 (Dark Steel on weekends), "Special Mission: The Dig / The Vaults" 5 of each elemental steel
  (`quests.json` `bountyRewards`). Until 28/11 a stand-in table (`steels.json`) dropped them from bosses; it is gone.

The boss gems for the trails come from `loot_tables\meowzadb\`. For testing, `/ingredient ID N` adds any ingredient.

## crafting.json

```jsonc
{
  "craftingEnabled": true,          // false: the Workshop shows no recipe (reforge and supercharge stay)
  "disabledRecipes": [],            // recipe ids the Workshop leaves out
  "outputs": {                      // recipe id -> what it makes
    "craft_summon_orbitroid": { "type": "Item", "id": "summon_orbitroid", "amount": 1 }
  }
}
```

The server rereads it when it changes. An output whose id is not an item (or ingredient) of the game is left out, with a line in
the log.

**Launcher (0.20.0): Server > Crafting** (`UI\Crafting\CraftingPage.cs`, `CraftingOutputForm.cs`, model `Core\CraftingRules.cs`, recipes read by
`Core\GameData\GameConfig.Crafting.cs`). One row for each of the 398 recipes: a tick turns it on or off, then its name, category, cost (the game's own, read only; a `*` marks a cost
that can be paid in parts, the nanites) and what it makes, in green when `crafting.json` says it, in gray when the server finds it from the recipe's name and in red when there is
nothing (the Workshop leaves such a recipe out). The filters (search, category, only recipes with rules) and the buttons turn every recipe shown on or off, set what the
selected recipe makes (an item, an ingredient or a currency, with the item catalog's names to pick from) or take its output rule back to automatic. The page rewrites only
`craftingEnabled`, `disabledRecipes` and `outputs` and keeps the comments of the file, moving the comments of a recipe whose rule goes to the next one. It watches the file: when it changes
outside the launcher the page warns that saving writes over it, and *Undo changes* reads the file again. *(reviewed 23/12/2026)*

## Testing in the game

1. Start the server: the log shows `[CRAFT] 398 crafting recipe(s) in the game ..., 398 with an output`.
2. `/ingredient ingredient_copper 500`, have a `laser_0` (or any T0 item) in the cargo, dock at the Workshop: the recipe list
   opens with categories; "Fusion: ..." T1 shows for the item you own.
3. Select it: "Crafts into:" shows `laser_1`. Craft, pick the item, confirm: copper drops by 1, the T0 item leaves, `laser_1`
   appears with the "Crafted:" splash.
4. Nanites: put 2 `upgrade_damage` in the cargo, craft `craft_craft_nanite_damage` (partial); the recipe stays "in progress" at
   2/5, also after logging out and in. Add 3 more and craft again: `craft_nanite_damage` arrives.
5. A conversion: an `ingredient_copper_x10_ingpickup` item in the cargo -> `convert_copper` gives 10 copper. Such an item is
   normally eaten on pickup, so it only sits in the cargo when it was put there by hand (account editor or `inventory.json`).
6. Full cargo and storage: crafting an item recipe is refused in the chat and nothing is spent.

## Not done

- The original drop rates of copper and catalysts and the bounties' steel amounts (all reconstructed), and Boss Arena
  missions (the real source of the `B` catalysts).
- Old saves: the original migration of old crafting items and recipe progress (`obsoleteMigrateTo`) only matters for accounts
  of the original game; this server never had them.
