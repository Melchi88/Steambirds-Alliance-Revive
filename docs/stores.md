# Stores, purchases and slots

Last reviewed: 20/12/2026.

Client build 201219.1413. Code in `Server\Stores\`. Settings in `stores.json`.
The server side was exercised with a test client that speaks the same messages (see "Tests"). In the game, paint and the paladin EpicA variant were bought; the Variant menu did not send `ServerRequestChangePlaneVariant` `15910`, so the plane stayed on `default`. The other shelves are still unplayed.

## What the client already has, and what the server had to rebuild

The `store` file of the `configBinary` (`SBConfig.storeConfig`, class `StoreConfig`) is complete in every build we
have (190426, 190609, 190709, 190828, 190911 and 201219):

| In the client (no work) | Rebuilt on the server |
|---|---|
| 4 stores: `store_general`, `store_hangar`, `store_storage`, `store_skill_loadouts` | which products each section shows to the player (`StoreShelves.cs`; the original `StoreAlgorithms.UpdateStores` runs on the original server only) |
| their sections (type NORMAL / BANNER / SPECIAL, `product_selection`, `max_product_count`) | the purchase: `GiveProductServer` is an empty method in the client (`StorePurchase.cs`) |
| 294 products, with price tags, limits (`max_per_account`) and what they give (`items`, `unlocks`, `account_items`) | what each account bought, and the slot counts (`StoreAccounts.cs`) |
| currencies `gold`, `iron`, `newscrap` (and the hidden `keys`) | server stock and the host's rules (`StoreStock.cs`, `StoreSettings.cs`) |
| texts: product names, purchase errors | rotating specials: no build has any `fillers`, so the `general_sales` shelf is rebuilt from the host's rules (*Sales*, below) |
| 5 gold packages `dummy_*` (`currency_packages`) | the Steam payment is gone; the host's own list of packages replaces it, on by default and free ("Currency packages" below) |

Builds before 201219 use the currency `scrap` instead of `iron` and `newscrap`; the products are the same.

## Messages

All ids are in `MessageCatalog.cs`. `Game.cs` / `Game.Rpc.cs` hand them to `Stores\StoreHandler.cs`.

| id | name | direction | what the server does |
|---|---|---|---|
| 54295 | `ServerEnterStore(string storeId)` | client -> server | answers `ClientReceiveStoreContent` of that store |
| 54290 | `ClientReceiveStoreContent(string storeId, List<StoreShelve> shelves)` | server -> client | the shelves; the client throws away what it had of that store and uses these |
| 54296 | `ServerPurchaseInStore(storeId, sectionId, productId, priceId, postPurchaseAction)` RPC `string` | client -> server | the purchase |
| 54390 | `ClientNotificationGiveProduct(GeneralID accountId, string planeId, storeId, sectionId, productId)` | server -> client | after a product with account items or unlocks, so the client counts them |
| 48914 | `ClientUpdatePlayerDataSlots(int hangar, int additionalStorage, int additionalCargo, int loadouts)` | server -> client | after the notification above: the real slot counts |
| 54297 | `ServerGetBuyCurrencyPackages(string payment)` RPC list | client -> server | the host's packages (`CurrencyPackages.cs`); an empty list while they are off |
| 54298 | `ServerRequestBuyCurrencyPackage(string id, string extra)` RPC `string` | client -> server | books the package and answers a transaction id, or fails with `purchase_error_payment_failed` and a chat note |
| 54254 | `ClientRequestBuyCurrencyPackageCompleted(string transactionId, bool isFaulted, string error)` | server -> client | 0.6 s after the answer above: the client writes "Your payment was successful" and shows the "+N gold" notification |
| 54299 | `ClientRequestBuyCurrencyPackage(...)` | server -> client | **never sent**: it starts the payment plugin on the client (Steam overlay, or the game's `dummy` test plugin). There is no payment to run, so the currency is booked at once |
| 54300 | `ServerRequestBuyCurrencyPackageResponse(...)` | client -> server | only follows 54299, so it never arrives |

The client opens a store by sending 54295 when the player docks at the General Store, opens the hangar plane list
(`store_hangar`), the Pilot School loadouts (`store_skill_loadouts`) or the Storage window (`store_storage`).

### Bytes of `ClientReceiveStoreContent` (54290)

Lidgren `NetBuffer`, in this order (`StoreWire.WriteStoreContent`; client: `StoreShelveSerializer`,
`StoreShelveItemSerializer`, `ListStoreShelveCopperSerializer`):

```
ushort  54290
string  storeId
varuint shelves.Count + 1            (0 would be a null list: the client does a foreach on it)
  per shelf (StoreShelve):
    string  store_id
    string  section_id               must exist in the store config: an unknown section is a NullReferenceException in the client
    string  active_filler            "" (no filler); the Sales shelf sends the name of the sale (sale_random_<date>, sale_set)
    int32   filler_end_timestamp     0 (no timer); the Sales shelf sends the unix time of its next change
    int32   items.Count
    per item (StoreShelveItem):
      int32   amount                 stock left (only meaningful when has_limited_amount)
      int32   expires_timestamp      0 = never
      int32   sort_order             position in the config file, the window sorts by it
      bool    has_limited_amount     ONE BIT, not a byte
      string  product                starts in the middle of a byte after the bool; write it with NetBuffer.Write(bool) like the client
      int32   discount               percent off, 0-100
```

Details that matter:

- The bool is a single bit. The next string is not byte-aligned. Writing the whole buffer with the same Lidgren calls
  as the client keeps the alignment (same rule as the unit options in `CLAUDE.md`).
- The shelves of a store are replaced as a whole, so the server sends the store again after every purchase (stock and
  limits change).
- The window shows the price itself, from `product.normal_price` / `additional_price_tags` and `discount`. The server
  cannot show a different price; the only legitimate knob is `discount`. The server charges with the same integer
  formula (`StorePrice.AmountWith`): `rest = amount - amount_subs[owned]` (when `owned < amount_subs.Length`), then
  `rest - rest * discount / 100`.
- Escalating prices count `owned` as the account items named by `amount_sub_item_tag` (`hangar_slot`...). The client
  reads them from `PlayerData.accumulatedItems`, so the welcome message now sends them (before, the dictionary was empty).

### Purchase (`ServerPurchaseInStore`, 54296)

Request after the message id: `string storeId, string sectionId, string productId, string priceId, string postPurchaseAction`,
then the `ushort rpcId`. `priceId` is the id of the price the player chose (`normal` is the gold one, `iron` the second
price of dyes, emotes, variants and consumables). `postPurchaseAction` is `""` for products without choices.

Answer (message 52428): `ushort rpcId`, `bool ok` (one bit), then the `string`:

- success: `ok = true`, string = product id. The client prints "You purchased: X" itself.
- failure: `ok = false`, string = a key of the game's store texts. The client prints `TextMachine.GetStore(key)` in red:

| key | when |
|---|---|
| `purchase_error_no_currency` | the account lacks the currency (**the client then opens its "Buy currency" page, which is empty here**) |
| `purchase_error_limit_exceeded` | game limit `max_per_account`, the host's `maxPerAccount`, or the top of the hangar (20) / skill loadouts (10) |
| `purchase_error_no_inventory_space` | not enough free slots in the plane cargo plus the storage for the items of the product |
| `purchase_error_unknown` | not on the shelf, no such product, purchases off, store off, sold out |
| `purchase_error_payment_failed` | a currency package was requested |

After a refusal the server also writes one chat line with the exact reason ("needs 750 gold, the account has 0").

What the server checks, in order (`StorePurchase.Buy`): purchases on, config loaded, product exists, store on, product
not blocked for this account (sold out, host limit, top of the hangar / loadouts), product on that shelf right now, the
game's `max_per_account`, price id exists, then, under the inventory lock, the currency and the free slots. Only then
anything changes: currency taken, items placed, purchase and stock recorded, unlocks added, messages sent.

Order of the messages after a success, so the window ends in a consistent state: currencies (`ClientUpdatePlayerCurrencies`),
`ClientInvAdd` per item, unlocks, `ClientNotificationGiveProduct`, `ClientUpdatePlayerDataSlots`, `ClientReceiveStoreContent`
of the store, and last the RPC answer.

Why 54390 and then 48914: when the client gets 54390 it adds temporary account items to its own `PlayerData` and
recomputes its slots from ITS base values (hangar 2, loadouts 1). That also makes the next price right at once, because
the temporary items count for the escalating price. 48914 then puts the real numbers (host base + bought).

### What a product gives

| Field of the product | Effect on the server |
|---|---|
| `items` | the inventory items go to the plane cargo, then the storage (or storage first for the actions `storage` and `use_and_storage`) |
| `unlocks` | added to the pilot unlocks (emotes, plane classes), like the unlock items |
| `account_items` | counters of the account in `accounts\<key>\store.json`: `hangar_slot`, `storage_slot`, `inventory_slot`, `skill_loadout_slot` and the markers `store_storage_slot`, `inventory_slot_buy`, `store_bundle_starter` |

`postPurchaseAction` (products with items): `nothing`, `storage`, `use_and_inventory`, `use_and_storage`, `use_instantly`.
`use_instantly` is done by the server when it can deliver the effect (unlocks and plane variants: the 163 variant
products, via `ItemActions`); otherwise the item goes to the inventory and the log says so. Dyes and trails (`deco` actions)
run only on the client: with `use_and_*` the server delivers the item and then sends `ClientConsumedItemOnPickup`, which makes the
client perform the item's actions (repaint the plane). The dye is unlimited, so it stays in the inventory or the storage.
The server saves the paint in the plane (`SavedPlane.Decoration`, `Planes\PlaneDecoration.cs`, `docs/items-and-loot.md`), so it
stays through the plane's next spawn and a reconnect. *(reviewed 23/12/2026)*

## Sales (the Sales shelf; a reconstruction, 0.20.0)

The game's `general_sales` section is a SPECIAL section that asks for fillers tagged `sale`; no build ships a filler, so what the original server sold there is unknown.
`Stores\StoreSales.cs` fills it from `stores.json` (`salesMode`). **`off`**: only what the section's `include` holds. **`random`** (the default of a new install): every day the shelf
shows `salesRandomCount` products (1 to 4, default 4) at the sale discount. The pick comes from the host's local date: the place of a product in the draw is a hash of the date and
of its id (`Shared\Stores\SaleDraw.cs`), so every player sees the same products, a restart changes nothing, the next day brings another set, and a product the host adds or
removes only moves the ones it replaces. The candidates are what the account sees on the other shelves of the store and can still buy, minus the slots (hangar, storage, cargo,
loadouts) and the bundles. **`set`**: the host's own list `sales`, each `{ "product", "from", "until", "discountPercent" }` with `from` and `until` as `yyyy-MM-dd HH:mm` in the
host's local time (empty `from` = already on, empty `until` = no end) and an optional own percent. `salesDiscountPercent` (default 20) comes off **on top of** the store's
`discountPercent` and of the product's own `discount`, and never takes a price below 0. At most four products are on the shelf at once (the ones that start first win). The shelf
also says when it changes next (`filler_end_timestamp`: midnight for the daily pick, the nearest start or end of a planned sale), which the client counts down and then asks for
the store again. The default `stores.json` file has `random`; a `stores.json` from before 0.20.0 reads as `off` until the host changes it. *(reviewed 23/12/2026)*

**Level of a section.** A section's `min_pilot_level` (the game's data has it on `general_keys` and `general_keys_epic`, 20) is refused by the server too: a purchase of a
product that only sits in sections above the pilot's rank gets the unknown-product answer and the log says the rank needed (`StoreRules.PilotLevelNeeded`, `StorePurchase.cs`; the
Sales shelf is no way around it). The client already hides those sections. *(reviewed 23/12/2026)*

## Slots

The slots of an account are the host's base value plus what the account bought:

| Slot | Base (host) | Bought | Where it is used |
|---|---|---|---|
| hangar (planes) | `progression.json` `hangarSlots` (3) | `hangar_slot` | `PlayerData.HangarSlots` (welcome, `Accounts.AddPlane`) |
| skill loadouts | `progression.json` `skillLoadoutSlots` (3) | `skill_loadout_slot` | `PilotProgression.SkillLoadoutSlots()` |
| storage | game base + `items.json` `extraStorageSlots` | `storage_slot` (6 per purchase) | `InventoryStore.StorageCapacity` |
| plane cargo | game base + `items.json` `extraCargoSlots` | `inventory_slot` (4 per purchase) | `InventoryStore.CargoCapacity` |

The original had 2 hangar slots and 1 loadout as the base (`global.baseNumHangarSlots`, `baseSkillLoadoutSlots`) and
sold the rest. The host's base replaces them; the store still sells more (and the price of the first purchase is
the first step of the escalating price, whatever the base is).

Hard caps: 20 planes and 10 loadouts in total (the clamps the server already had). Reaching them takes the product off the shelf.

## Currency packages (the "Buy currency" window; a reconstruction, on by default)

The game's store window has a "Buy currency" button (`UGUIStore`, `BuyCurrencyTransport`): the client lists the
packages of the payment method `steam` (the only one it registers), the pilot picks one and the original server ran the payment (a
transaction, `ClientRequestBuyCurrencyPackage`, the Steam overlay, the client's answer, then `...Completed`). The client's own code has
the server half too (`PaymentServer`, and a `dummy` plugin for tests: admins only, 10% random failures), which is how the flow above
was read. That backend is gone, so the host writes the packages and the pick books the currency at once (`Stores\CurrencyPackages.cs`). *(reviewed 21/12/2026)*

`stores.json`: `currencyPackagesEnabled` (**true**, the default since 0.20.0: the pilot picks a package and gets the currency, nothing real is
charged; `false`: the window opens empty, like the game without payments) and `currencyPackages`, a list. Each package: `id` (unique), `currency` (`gold`, `iron` or `newscrap`), `amount`, `price` (the number the window shows after "$": a
label, nothing real is charged; 0 shows "$ 0"), `label` (the ribbon, for example "Most Popular"), `payCurrency` + `payAmount` (an in-game
currency the account pays; empty = a free gift, so a host can sell gold for iron) and `maxPerAccount` (0 = no limit; counted in
`accounts\<key>\store.json`, `Purchases["currency_package:<id>"]`). The default list is the game's own five gold packages (4800, 10000,
15500, 21000, 54000), free. A package with no `id`, no `amount` or an unknown `currency` is left out; `purchasesEnabled: false` refuses
the pick. The launcher edits all of it in Server > Store > Currency packages. *(reviewed 21/12/2026)*

## Currency rule (no Steam packages)

Gold used to come from Steam microtransactions (packages `dummy_*`, messages 54254 and 54297-54300), iron from pilot XP
(`global.pilotXpPer1Currency` = 10, id `iron`; paid by the server when a plane is retired or falls, `PlaneRetirement.PayCurrencyForPilotXp`, message
`54391`, `docs/progression.md`) and `newscrap` from recycling items.
The real-money packages are not coming back (the host's own list above replaces them). The rule is the simplest one, and configurable in `stores.json`:

- `"priceMode": "currency"` (default): the account pays with its own `gold` / `iron`. The host gives gold with `/currency gold N`,
  `startingCurrencies` in `items.json`, or the account editor of the launcher (one field per currency).
- `"priceMode": "free"`: every product costs 0 (the server sends `discount` 100, the window shows "100% off").
- `"discountPercent"` and the per-product `"discount"`: any value from 0 to 100.

## `stores.json`

Created with comments the first time; the launcher builds its "Stores" page from it (one field per top-level key, the
comment above is the explanation). The server reloads it by itself.

| Key | Meaning |
|---|---|
| `purchasesEnabled` | `false`: stores open, every purchase refused |
| `priceMode` | `currency` or `free` |
| `discountPercent` | percent off every price |
| `showPreRelease` | also sell the products the game marks `preRelease` (some trails and emotes) |
| `currencyPackagesEnabled`, `currencyPackages` | the "Buy currency" window (above; on by default, free) |
| `salesMode`, `salesDiscountPercent`, `salesRandomCount`, `sales` | the Sales shelf (*Sales*, below): `off`, `random` or `set`, the percent, how many products and the planned sales |
| `stores` | per store: `enabled`, `sections` -> per section: `enabled`, `include`, `exclude` (product ids or `tag:<tag>`) |
| `products` | per product: `enabled`, `discount`, `stock`, `maxPerAccount`, `items` (replaces what the product gives; the window keeps the original name, icon and price) |

Notes:

- `include` adds to what the game's rule already puts in the section. `general_sales` (type SPECIAL, filled by fillers on the original
  server) is the Sales shelf: the server fills it by `salesMode` (*Sales*, below) and still shows what the host adds to its `include`; pair that with a `discount` in `products`. Do not add
  products without a `banner` image to a BANNER section (`general_banner`).
- `stock` is for the whole server; the sold units are in `data\store_stock.json` (`/store restock` refills).
- `maxPerAccount` counts purchases of that product (`accounts\<key>\store.json`, `Purchases`).
- A section keeps the game's `max_product_count`. When there are more products than that, the server shows the first ones by
  `sort_order` (the original picked at random and changed the pick over time).

## Files

| File | Role |
|---|---|
| `Stores\StoreCatalog.cs` | the `store` config of the configBinary: currencies, products (with the automatic tags of `StoreManager.ExtendProductWithDefaults`), stores, sections, price formula |
| `Stores\StoreSettings.cs` | `stores.json` and its default text |
| `Stores\StoreShelves.cs` | the shelves of a store for the current account |
| `Stores\StoreRules.cs` | limits (game and host) and the price of a product |
| `Stores\StorePurchase.cs` | the purchase and the messages after it |
| `Stores\StoreAccounts.cs` | `accounts\<key>\store.json`: account items, purchases, history |
| `Stores\StoreStock.cs` | server stock (`data\store_stock.json`) |
| `Stores\StoreWire.cs` | the bytes |
| `Stores\StoreHandler.cs` | entry points (open store, RPCs) and the `/store` chat commands |

Changed in existing files: `Game.Rpc.cs` (store open and RPC hand-over), `Game.Shots.cs` (command), `Program.cs` (start),
`PlayerData.cs` (accumulatedItems, slot counts), `Progression\PilotProgression*.cs` (loadouts), `Items\InventoryStore.cs` (capacities),
launcher `ServerTab.cs`, `SettingLabels*.cs` (the labels, one part file per group of settings files) and `lang\*.json`.

## Chat commands (`/store`, `/loja`, `/shop`)

`/store info` (state, slots, currencies), `/store list [store]`, `/store buy PRODUCT [PRICE]` (first shelf that has it,
price `normal` or `iron`), `/store reset` (forgets this account's purchases), `/store restock` (refills the server stock).
Gold for tests: `/currency gold 20000`. They follow `network.json` `chatCommands`.

## Launcher

- **Server > Store** (`UI\StorePage.cs`, `StoreProductsView.cs`, `StoreShelvesView.cs`, model in `Core\StoreRules.cs`): edits every key of
  `stores.json`. Products, prices and sections are read from the game's `configBinary` (`Core\GameData\GameConfig.Store.cs`).
  Saving replaces only the top-level values and keeps the comments (`JsoncFile.ApplyChanges`).
  - *General*: purchases on/off, price mode, discount on every price, pre-release products.
  - *Prices and products*: one row per product: sold, discount %, stock, max per account, and read-only game price and
    the price the player pays now. Filter by text or category; one bar applies a discount, a stock or a limit (or resets it), or sells or stops selling,
    to every row shown.
  - *Shelves*: stores open/closed; sections on/off with include and exclude (the product picker).
  - *Sales* (0.20.0, `UI\Store\StoreSalesView.cs`): the three modes as a switch (off, random every day, set by me), the sale percent, the count of the daily pick with a
    preview of the next seven days (the same draw as the server, `Shared\Stores\SaleDraw.cs`) and, for the set mode, the planned sales in a grid (product, starts, ends, own
    percent, price on sale, state) with *Add products...* (the picker, then the dates window), *Change dates...*, *Remove*, and a preview of the shelf now and when it changes next.
  - The product picker (`UI\Store\StoreProductPickerForm.cs`, used by Sales and by the shelves' include and exclude): a card for each product (name, prices, a note when it is
    disabled, pre-release or not sold) with category pills that count, a search box, keyboard control and multi-pick. The pictures on the cards are drawn by the launcher from the
    game's data (dyes in their own color, trails, keys, emotes, bundles, slots, plane variants): the icons of the game's items are prefab art that the plugin does not export.
  - *Currency packages* (0.20.0): the switch and the list of the "Buy currency" window, one row per package with its own fields.
  - The price can only go down: the game window draws prices from its own config, so the discount is the only dial.
- **Server > New account defaults** (`UI\NewAccountsPage.cs`): *Starting money* writes `startingCurrencies` of `items.json` with the page\'s own Save
  (one field per currency of the game); in **Server > Accounts**, *Money of the selected account* writes `Currencies` of its `inventory.json`
  (server stopped; a copy goes to `server\_backup`).

## Not done

- The payment steps of the original (54299, 54300) are not rebuilt: nothing is charged in real money, and a package gives its currency at once.
- The launcher's product pictures are its own drawings (see *Launcher*); the game's item icons would need a plugin export of the prefab art.
- The original server's own sales (which products, how long, how deep a discount) are in no game file: *Sales* is a reconstruction the host can change.

## Tests

Server side, done with a test client against a running server (not part of the repository): open the 4 stores,
refuse without gold, buy hangar slots (750 then 1750 gold), a loadout (500), storage (750), the beginner bundle (7500,
second time refused), a key, `maxPerAccount`, `stock`, disabled product, disabled section, sale shelf, discount (10% and 50%),
`use_instantly` of a plane variant, dye to storage, free mode, purchases off, `/store` commands. The slot counts and
the gold left matched the formulas above.

### In-game tests, in this order

Marked: done in the game on 23/11. The others are still to play.

1. Start the server (Server tab of the launcher): the log shows `[STORE] store config of the game: 294 product(s), 4 store(s)` and `stores.json` is created.
2. In the game, `/currency gold 20000` and `/store info` (hangar 3, loadouts 3).
3. (done) Dock at the Store: the General Store opens with the banner (Beginner Bundle), sections (Upgrades and Boosts, keys, emotes, dyes, variants) and prices in gold and iron (13 shelves, 250 products).
4. (done) Buy a key or a dye: gold drops, the item shows in the cargo (or storage), "You purchased" in the chat.
5. No gold (`/store reset` does not give gold back; use `/currency gold -20000`): buying says "You can not afford it" and opens the empty "Buy currency" page (expected).
6. Hangar: open the plane list, the buy-slot button shows the right price (750); after buying, the list has one more slot and the next price is 1750.
7. Create planes until the hangar is full and check that the bought slot allows one more.
8. Pilot School: buy a loadout (500); the new loadout is active and the next price goes up.
9. Storage: the buy-space button gives 6 slots. Cargo: buy `store_inventory_slot` in the General Store (4 slots, up to 3 times).
10. Beginner Bundle: it can be bought once; the second time says "You own it already".
11. Emote (unlock) and plane variant with "Use instantly": the unlock shows without restarting (23/11: the paladin `EpicA` variant was bought and unlocked on the server, but the player could not switch to it; see `CHECKLIST.md`, section 2).
12. (done) Dye with "Just put into storage" and "Use and put into inventory": the item goes where it was told and, with "Use and ...", the plane is painted at once.
13. Leave and come back (and change Nexus, tutorial, dungeon): slots and prices stay the same (they come from the `accumulatedItems` of the welcome).
14. `stores.json`: `priceMode` `free`, `discountPercent`, `stock`, `maxPerAccount`, `general_sales` with `include`; save with the server running and reopen the store. The same from the launcher, Server > Store (Overall, Prices and products, Shelves): saving makes the game react without restarting the server and the comments of `stores.json` stay.
15. Launcher, Server > Accounts: *Starting money of new accounts* writes `startingCurrencies` of `items.json` and a new account gets it; the money of an existing account is edited in the "Edit account..." window.
16. Two players: each account keeps its own purchases in `accounts\<key>\store.json`; the `stock` of a product is shared by the whole server.
