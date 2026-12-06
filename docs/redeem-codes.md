# Redeem codes

Built in 0.13.0 (`Server\Codes\`), compiled, **not played in the game yet**.

## What the game does

The Options menu has a "Redeem code" button. It sends `ServerRedeemCode` `30006` (a string and the RPC id) and shows the string the server answers. The original handler is empty in this build, so the codes of this server are the host's own: nothing here is a reconstruction of an original code.

## The host's file: `server\redeem-codes.json`

A host setting (JSON with comments), created with an example the first time the server starts and reread when it changes. In the release it is a default file (`server\defaults\`, never replaced by an update).

| Key | Meaning |
| --- | --- |
| `enabled` | Off: the button answers that codes are off. |
| `maxWrongTriesPerMinute` | A player who types this many wrong codes in one minute waits for the minute to end (5). |
| `codes` | The list. Each code has the keys below. |

A code:

| Key | Meaning |
| --- | --- |
| `code` | What the player types (any case, spaces ignored, up to 64 characters). |
| `message` | Optional line the player reads. Without it the server lists the rewards. |
| `maxUses` | Total uses by everybody (0 = no limit). |
| `oneUsePerAccount` | True (default): an account uses it once. False: again and again until `maxUses`. |
| `notBefore`, `expires` | Optional UTC dates, `"2026-12-24"` or `"2026-12-24T18:00:00Z"`. |
| `planeXp` | Plane XP for the plane in the air. With no plane the code is refused and **not** used up. |
| `pilotXp` | Pilot XP. |
| `currencies` | `{ "newscrap": 500 }`: currency id and amount. |
| `ingredients` | `{ "ingredient_whitesteel": 5 }`. |
| `items` | Item ids of the catalog (`catalog\item_catalog.md`). What does not fit in the cargo goes to the pilot's pending reward items, with a chat line. |

The server checks the file when it loads it and writes `[CODE]` lines to its log: a code with no text, a code that appears twice (the first counts) and keys this version does not use.

## What the server remembers: `server\redeemed-codes.json`

Uses per code and per account (account id and pilot name), written by the server with an atomic save. It is not a setting: leave it alone, change it only with the server stopped. Delete a code's entry to let it be used again. It is gitignored and never released.

## How a code is checked

`Server\Codes\RedeemCodes.cs`, in this order: codes on, a code typed, the wrong-try limit of the player's connection, the code exists, `notBefore`, `expires`, `maxUses`, `oneUsePerAccount`, a plane for `planeXp`. Then the rewards are paid (`PilotProgression.AwardPlaneXp`, pilot XP, the currencies and ingredients through `InventoryStore` with the client updates, items through `ItemDelivery`), the use is recorded and the log gets a `[CODE]` line. Every answer is a plain string for the client's window.

`/redeem CODE` in the chat does the same (it works while the Options menu is out of reach).

## Launcher

Server > Loot and economy > Redeem codes (`Launcher\UI\RedeemCodesPage.cs`) makes and edits the codes without opening the file.

- **The list** shows each code with its uses, its state (Active, Not open yet, Expired, Used up) and a short text of what it gives. Add a code, Duplicate and Remove are under it. The uses come from `redeemed-codes.json` and refresh by themselves while the server runs.
- **The editor** (right side) has the code, the text the player sees, how many times it works in total, one use per account, the opening and closing dates (UTC, `2026-12-31` or `2026-12-31 18:00`) and the rewards: plane XP, pilot XP and three lists for currencies, ingredients and items. The item and ingredient lists offer the names of `server\catalog\item_catalog.json` once the server has written it; any id can still be typed.
- **Save** refuses a code with no text, a code that appears twice (the same rule as the server: spaces ignored, upper case) and a date the server could not read. It rewrites only the `codes` list of `redeem-codes.json` and the two top settings, so the comments of the file stay (comments inside the old `codes` list are lost). The server rereads the file when it changes: no restart. A change made to the file outside the launcher is loaded again; with unsaved edits on the page the status line warns instead (Save would write the page over the file, Undo changes loads the file).
- The page also has the on/off switch, the wrong tries a minute and buttons that open `redeem-codes.json` and `redeemed-codes.json`.

The rules a code is checked by (spaces and case, the 64 character limit, the date format) live once in `Shared\Codes\RedeemCodeRules.cs`, compiled into the server and the launcher, so the page and the server cannot disagree.
