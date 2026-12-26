# Nexus = Rebel City (`Server\Nexus.cs`)

Last reviewed: 20/12/2026.

Rebuild of the Open Beta Rebel City (client 201219.1413): the measurements it was made from, the plan, the protocol and what the buildings do. The floor collision (`collisions` in the map) is still untested in the game.

**The plan is a map file**, `Server\maps\nexus.json` (format in `docs/map-format.md`). This page describes that file. The default Nexus since 0.11.0 is the community version `nexus_by_ulisesvolador.json`, a recreation by Ulisesvolador made on top of the project's `nexus` (which stays in the list); the file is chosen by `nexusMap` of `dungeons.json` (Server > Maps and dungeons), and a name without a file goes back to the default (`Shared\Maps\DefaultMaps.cs`).
- The file uses u = A + 3 and v = B + 3 relative to the coordinates (A, B) of this page.
- `Nexus.cs` only reads the file and sends floor, decorations, buildings and collisions. In the file the fields are in English (`floor`, `decor`, `buildings`, `spawn`, `collisions`; `docs/map-format.md`).
- The map is edited in the launcher's map editor.

## Sources
- The original map only lived on the server (WorldLayout.PlaceManualScatters and manual tiles). The `nexus` territory and the plans come empty in the client.
- Videos:
  - Vithor's live "Jogando Steambirds Alliance uma ultima vez pt 2" ("Playing Steambirds Alliance one last time, part 2", https://youtu.be/knlklAYgedk). From 13:02 on it goes through all the buildings.
  - "Steambirds Alliance 2021/02/19 (The last 30 minutes before shutdown)" (https://www.youtube.com/watch?v=8BstykM2Gts).
  - "Empty Rebel City" (https://www.youtube.com/watch?v=JiQo5tyHI-I).
- Milestones of the part 2 video:
  - 13:04–13:12: eagle plaza between the Store and the Hangar (smooth runway, no helipad).
  - 14:26–14:40: Flock Hall (docks at 14:29, leaves at 14:40).
  - 14:42–14:53: Storage.
- A screenshot of a recreation of Rebel City seen from above: stone island, cross of runways, carrier at the end of the runway.
- Texts with the floor arrow: the Nexus ClientMapInfo puts each one at a fixed offset from the building.

| Trigger | Offset | Extra |
|---|---|---|
| `store`, storage, pub, crafter | +4, −3 | |
| hangar | −3, −4 | rot −90 |
| pilotschool | −3, −3 | rot −90 |
| combatsim | +3, +3 | ArrowDown |
| flockhall | +5.1, −5 | |
| megacarrier | −1.5, −4.5 | ArrowDark |

- The buildings announce the trigger by themselves (`Building.AnnounceClientTrigger`, InvokeRepeating).

## Scale and territory
- `nexus` territory (37): groundTag/cliffTag/scatterTag `_none_`, wallTag `nexus`, groundFloorHeight 0.5.
  - `cameraSideLengthOverride` 11: closer camera, ~49 px per unit at 720p.
  - Cells without a tile show the orange sky.
- Buildings: art of 6 × 6 un (half a tile = one floor slot), 12 un apart.
- RebelCity_Runway_* pieces of 6 × 6 (Filler, FunnelA/B, Arrow1/2, Insignia, StraightA1/A2/B, Corner1/2): geometry ±3.08 with the border.
- The Cap is half a slot: 3 un from the tip to the wide side, border up to 3.08, fittings up to 3.45 under the neighboring piece.
- Straight/Corner/Cap have wooden trusses underneath (up to z 25). The surface of the runways is at z −0.029 local.
- The meshes exported by AssetRipper (glTF) have x mirrored relative to the game (the floor eagle shows its beak on the other side in the video).
- Height:
  - Slot pieces: `localPosition` z = groundFloorHeight under the tile root (z 0).
  - Scatter with full precision: direct world position (the sketch sends z 0.5, the same height).
  - −z is up.
- The art of each building is not in the entity's prefab (FlockHall.glb, Tavern.glb… only have `artParent`). `Building.Init` calls `SetupArtObject(artPrefab.name)` and takes the art from the "Planes" pool.
- Building pieces that also exist as ground assets: RebelCity_Building_Tavern 12847, Store 17504, Hangar 16084, Crafting 19831, CombatSim 31070, Storage 45440, School 53437.
- Guild props: GuildSign 14286, Guild_PurpleBanners 13767, Guild_TealBanner 49464, Guild_BridgeLights 29884, GuildWindowGlow 40066, Guild_Lights 61055.
- RebelCity_Building_FlockHall is not a ground asset.
- Background decorations, the "solid" part (at ground level or above, plan rotation 0, around the origin), and height above the ground. The rest of the mesh is a cliff that goes down to 16.

| Decoration | A | B | Height |
|---|---|---|---|
| BackWall01 | −4.5..3.5 | −4.2..6 | 6 |
| BackWall02 | −3.5..5 | −5..3.2 | 7.7 |
| BackWall03 | −7..6 | −3.5..5.2 | 3.9 |
| BackWall04 | −7.2..5.2 | −3..7 | 5.3 |
| BackWall05 | −7.8..3.5 | −5.2..10.8 | 10.1 |
| BackWall06 | −4..6 | −4..6.8 | 8.2 |
| BackWall7 | −4.5..10.2 | −3.8..10.2 | 11.9 |
| BackWall08 | −4.2..4 | −6.2..5 | 5.2 |
| BackWall09 | −3..2.8 | −3.5..4 | 5.1 |
| LowerRock | −11.5..10.2 | −10.2..11 | 13.2 |

## Flock Hall
- The art RebelCity_Building_FlockHall is 6 × 6 and 5.3 tall: square base, water tower, tank with a heart emblem and a round orange lid, pipe, lit door.
- The building's own art arrives from the pool with the 7 renderers turned off (7 renderers, none on). No client code turns those renderers on (searched in ArtInfo, Entity, Building, LODMesh, ClientEventManager).
- **That is on purpose** (Ulisesvolador, 06/12/2026): the Flock Hall the players saw in the original is not that art. It is several ground-asset props laid over each other on the map around the building's spot: GuildWindowGlow, GuildSign, Guild_TealBanner, Guild_PurpleBanners, FanHousing, SmokePipe and OrangeBanner, standing on the BackWall pieces. `nexus_by_ulisesvolador` places them (decor entries near u 9, v 27). The building entity itself only docks the plane and opens the Flock Hall window.
- An older plugin turned that leftover art on. It was a different, unfinished model and it needed the plugin on every player's PC, so it was removed (1.31.0): the map shows the Flock Hall, the plugin does nothing for it.
- The project's own `nexus.json` carries the same seven props at the same spots (copied from `nexus_by_ulisesvolador`, note "Flock Hall prop"), without the BackWall pieces of that map's city.
- In the video (14:29–14:40), the Flock Hall stands at the end of its street, fitted between city buildings: green roofs, towers with vertical windows, a chimney with steam, a building on stilts with a red staircase on the right.
- The yellow lit door faces the street, with a round tank with an orange lid beside it. It matches the game's art.
- On an elevated building near the Store there is a helipad with an "H" and lights at the corners. The new Nexus has it (done 21/12/2026).

## Plan coordinates
(A, B) in units:
- A: axis a of the grid (diagonal +x +y, toward the carrier).
- B: axis b (−x +y, toward the Flock Hall).
- Slots centered at multiples of 6. In the world, A+3 and B+3 (the center of the slot is 3 un from the edge of the tile).
- Rotation in the world = rotation in the plan + 45.

| Building | Prefab | (A, B) | Rotation (front) |
|---|---|---|---|
| Store (storeId `store_general`) | 24 StoreBuilding | (0, 12) | 315 (−B) |
| Storage | 14 StorageBuilding | (12, 12) | 315 |
| Pilot's Pub | 23 Tavern | (−12, 12) | 315 |
| Workshop | 26 Crafter | (24, 12) | 315 |
| Flock Hall | 28 FlockHall | (6, 24) | 315 |
| Hangar | 12 Hangar | (12, 0) | 45 (−A) |
| Pilot School | 27 PilotSchoolBuilding | (24, 0) | 45 |
| Combat Sim | 29 CombatSimBuilding | (−12, 0) | 225 (+A) |
| Mission carrier | 30 MegaCarrierBuilding | (39, 6) | 45 |

- Main runway at B = 6 (A −27 to 33), crossing at (6, 6).
- Flock Hall pier at A 3..9 (B 15 to 27, with the Flock Hall in the last slot).
- Eagle (Insignia, rotation 0: head toward +B) at (0, 0), on the plaza. The plane is born on top of it.
- Decorations (scatter with full precision: position/rotation in the world, z 0.5): TavernStore (−6, 12), StorageCrafting (18, 12), Bunker (−12, −6), GunTowers (−30, −3) and (−30, 15), FlagTrio (−21, 13), TallFlag (27, −1), houses on the cliff, FreeRock under the floor (island).
- No helipad on the plaza (the video shows only runway at 13:04–13:12).
- Caps at the tips: (−30, 6) rot 225 and (36, 6) rot 45, at the center of the slot after the runway. The origin of the Cap mesh is at the narrow tip; the wide side is 3 u toward local −x.
- City (all with rotation 45). The positions put the solid part about 0.25 u from the floor without covering it; a cliff that goes down more than 0.3 u can pass underneath.
  - Left of the pier (the lowest ones, between the camera and the Flock Hall): BackWall09 (−0.25, 19.5), BackWall08 (−1.5, 28).
  - Behind the Pub and the Store: BackWall04 (−11, 18.5), BackWall03 (−22, 20), BackWall01 (−31, 21.5).
  - Right of the pier: BackWall02 (13, 21), BackWall06 (12.75, 28), BackWall7 (23, 19.25) behind the Storage and the Workshop.
  - Right behind the Flock Hall: BackWall05 (6, 32.75).
  - Hills: LowerRock (−10, 33), (8, 44), (34, 24.5).

## Protocol
- Floor: ClientReceiveTerrainTiles with pieces per slot and scatter. No drawn walls; only the map's `collisions` (**not tested in the game**: city backs, hills, towers, bunker and props between the buildings, never the buildings, so docking works). Risk: the wall art comes from the Nexus territory (`wallTag nexus`); without art only the error "No walls found" shows in the game log and the colliders still exist.
  - Pieces per slot with flag 8 (rotation). Without it, the client rolls a spin and a mirror, and the MeshCollider ends up with a negative scale.
  - Scatter with flags 8|4: float position x, y, z; rotation required.
  - Since v5 the message is written by `Maps.Map.WriteFloor`.
- Buildings: SpawnUnitsBatch with the prefab, shortIds 70001+ (in file order), team 0, server authority.
  - unitOptions null (only the store sends the storeId string); position + velocity 0 + rotation.
  - Sent once per connection, with the floor, before the player picks a plane. The client's plane-selection camera looks for the Hangar and snaps to it; without that entity it stays on the world origin, off the city. Respawning the plane does not send the buildings again.
- Death in the city: after the death window the client fades to black and sends `ServerSendMeToNexus`, the same request a death anywhere else sends. The server reconnects the player to the Nexus (no plane is carried, because the one that fell is already dead) so the selection screen can open. Ignoring the request left the black screen up.

## Docking at the buildings
- Pub (QuestGiverBuilding, giverId `tavern`) and Workshop (Workshop, `crafter`):
  - On docking, the client sends `ServerEnterQuestGiver` and only opens the window when `ClientReceiveGiverQuests` of that giverId arrives (54192: string giverId + Int32 count + entries).
  - Pub: `Quests\QuestHandler.cs` answers `ServerRequestGiverQuests` (54191) and `ServerEnterQuestGiver` (54195) with the Pub quests (`docs/quests.md`); with `quests.json` off, or for any other giver, `Game.Rpc.cs` answers with the empty dictionary (Int32 0), which still opens the window. Closing the window releases the plane.
  - Workshop: `Crafting\CraftingHandler.cs` answers with the game's crafting recipes (`docs/crafting.md`).
- Storage:
  - `UGUIStorage` always reads slot 0 of the plane's cargo and of the storage (`InventoryPosition.FirstIn(Cargo)` is always valid).
  - The welcome (`PlayerData.cs`) sends the storage slots: base 16 (`GlobalConfig.baseNumStorageSlots`) plus the ones bought in the `store_storage` store. The plane's cargo has 12 (plus the bought slots).
- Store, Pilot School, Flock Hall, Combat Sim and carrier open the window directly; closing the window releases the plane. The Store and the stores of the Hangar, the Storage and the Pilot School really sell (`docs/stores.md`).
- The Hangar uses `StartHangarPlaneSelection`.
- Flock Hall: flocks exist (`Server\Social`, `docs/social.md`), including `ServerFindFlockSuggestion`.
- The giant carrier asks for `ServerListMissions` (12000). `Dungeons\MissionTransport.cs` answers with one mission per open dungeon and `ServerMissionJoin` (12001) leads to the dungeon (`docs/dungeon-server.md`); the empty answer (`MissionsAndLookAhead`: bool true + varint 0 + varint 0, no null marker) applies when `entryMode` is `portals`.

## Client uploads and diagnostics
- When something breaks, the game sends the log by itself:
  1. `POST /ozy/user_uploads/upload` (path `errorlog`) returns `UploadSlot {upload_url, finish_url, download_url, uploadid}`.
  2. PUT of the file at upload_url.
  3. POST at finish_url.
- The server (`Program.Http.cs`) returns URLs at `/ozy/user_uploads/put/<id>` and writes the files to `Server\client-uploads`.

## Nexus combat (host option, 0.13.2; not played yet)

In the original game the Nexus is peaceful, and the client keeps it so by itself: `EntityHandler.SendGunFire` never sends a shot made in the Nexus (the main gun fires, but only that screen sees it), `UnitScript.applyController` does not send the plane input and ignores the secondary weapon slot there, `UnitScript.doManeuver` refuses every maneuver but `dock`, and `UnitScript.doDropCloudRaw` does not send a cloud skill. All four read `GameClient.ConnectedServerRole`.

- **Host switch:** `network.json` `nexusCombat` (default false), Server > Network and multiplayer > Nexus in the launcher. The server reads it again by itself and puts it in `GET /revive/info`.
- **Client:** Steambirds Quieter 1.33.0 (`QuieterPlugin\NexusCombat.cs`) rewrites the role read of those four methods (Harmony transpiler: `ldfld ConnectedServerRole` becomes `NexusCombat.RoleFor`), which answers the open world instead of the Nexus while the host allows it. The plugin asks `/revive/info` when the player arrives at a Nexus and every 30 seconds there; until it answers, the Nexus stays peaceful. Taxiing, docking, the menus and the music still see the Nexus.
- **Server:** the shots (`PlayerRelay.PlaneShot`, bullet ends), clouds (`Game.CreateCloud` to the observers) and maneuvers (the plane state in the relayed updates) reach the other players of that Nexus as in the other rooms. With the switch on, a player whose plane spawns in a Nexus with no enemy instance of their own joins the instance of another player of that Nexus (`NexusCombat.ShareEnemies`, `Enemies.AddMember` + `SendStateTo`), so turrets and mines are seen by everybody; a player who arrived while it was off keeps their own until they come back. With it off, `NexusCombat.Blocks` drops a shot relay, a cloud or an ally made in the Nexus. A chat line tells arriving players when it is on.
- The planes of the players are one team everywhere, as in the original game: nobody damages another player, in the Nexus too. A player with an older plugin still
  sees the others but cannot shoot there.

## Pending

- Confirm in the game: the runway tips, the city around the Flock Hall, the Nexus collisions and the Mission Transport list (state: `CHECKLIST.md`).
