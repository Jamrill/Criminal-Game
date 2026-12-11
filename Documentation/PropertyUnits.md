# Property units — implementation status

## Implemented and batch-validated (2026-11-17)

- `RoomUseAnalysis` classifies rooms from catalogue furniture metadata, including combined living/dining/kitchen rooms. Housing requirements are evaluated per unit, not per storey.
- `PropertyEntrance` marks an explicit private boundary. Ordinary interior doors connect rooms; the principal entrance does not. Alternate routes back into the common hall and overlapping entrances invalidate the unit.
- `BuildingUnits` excludes previews/deleted entrances and rejects identities duplicated across loaded plots. Refresh is driven by the existing room revision, not a per-frame room search.
- `PlayerStatusHUD` shows missing dwelling requirements below the reticle when the player is inside a valid housing unit.
- Construction catalogue includes `Main_Door_Housing` and `Main_Door_Commercial`. Their original door geometry, pivot, transform and mounting bounds are preserved. Separate tinted materials retain the original texture maps; these are provisional finishes, not newly painted textures.
- Main entrances use the +Z side of the imported door plane as their interior sample (R flips the installed door). `interiorPoint` remains editable on the component for authored layouts.
- Build records preserve the entrance's identity, name, category and interior sample. Parent `propertyId` continues to identify the plot for construction persistence.
- Save format 11 stores a monotonic unit-ID allocator. It skips loaded plot/entrance identities, saved/deleted entrances and player-owned property IDs. Old records have an explicit false `hasPropertyEntrance` flag, since Unity's inline JSON deserializer can instantiate an empty nested record even when the field was absent.
- Setup tool is under `Scripts/Construction/Tools/Setup`; it preserves existing generated variants/materials when rerun. No existing scene doors were replaced automatically.

Validation: `RoomUseValidation.Run`, output `Documentation/RoomUseValidation.log`, success marker `ROOM_USE_VALIDATION_OK`, Unity exit code 0. Covers actual building classification, unit boundaries, requirements, overlapping units, common-hall bypass, old save compatibility, identity round trip, non-reuse after reload and real prefab dimensions. This is batch validation, not a visual Play-mode acceptance test.

## Market, permissions and employees (2026-11-18)

- Individual purchases use authoritative prices and effective ownership: explicit unit ownership overrides the building title. Construction transactions check affected footprints and vertical boundaries, including ceilings shared with other units. A private owner cannot edit the common portal.
- Purchases debit the buyer's selected accessible bank account, never cash. Accepted player offers credit the seller's selected bank account; shared accounts are handled without generating money. Bank listeners refresh only after the ownership transaction. Buying a shop reduces that buyer's remaining whole-building quote by the shop's quote (at the same market day). The building's physical total valuation is retained for other buyers and unit pricing.
- Tablet listings include building and valid sections, housing/commercial filtering and address/nickname search. B opens construction only where the current player has ownership; otherwise it opens property details.
- Save format 12 adds a game-time market clock and persistent offers. NPC availability changes daily (deterministic three-day rotation); off-market purchases add 50%. Player properties require explicit seller acceptance, with funds and ownership rechecked on acceptance. Building requests create separate offers for each owner's share. Contacts displays incoming offers; the tablet notification count includes them.
- A generated `Resources/NPC/ShopEmployee` prefab retains the player's visual Animator/avatar but no player controllers, input or UI. One employee is assigned to each valid shop with an unobstructed counter position. Its capsule matches the player model dimensions. Purchases remain in the tablet.
- `PropertyMarketValidation.Run` passes isolated-save transaction, permissions, mixed-owner building offer, tablet purchase and search tests (`PROPERTY_MARKET_VALIDATION_OK`). It does not write player save slots.
- The banking regression additionally checks an empty bank rejects a purchase, cash is preserved, accepted offers conserve bank balances, and owning the shop reduces the remaining building quote. `TabletPlayValidation.StartInput` checks actual focused search caret geometry in Play: shared clipped viewport and all caret vertices inside its vertical bounds (`Documentation/TabletInputValidation.log`). Search and nickname fields use this same configuration, including existing serialized UI instances. The older full `TabletPlayValidation.Start` context fixture currently fails its B prompt setup and is not claimed as passing.
- Reflection capture now selects at most three nearby room zones instead of updating every room. One retiring in-flight zone may temporarily remain. Cubemap faces are time-sliced and refreshes spaced; blending runs at 10 Hz. These budgets are configurable on `ReflectionQualityController`.
- Rendered `BuildingStartupValidation.Performance` passed with 40 rooms, reflection quality 2 and at most three live/selected zones; one employee played Standing Idle without a player context. The 240-frame sample measured mean 5.95 ms, median 4.79 ms and p95 13.89 ms. This controlled batch-editor sample is not a guarantee of interactive editor FPS. Room revision remained stable while stationary and no save slot was created/changed. Log: `Documentation/RoomPerformance.log` (`result=0`).

## Remaining limitations

### Building sale performance and development ownership (2026-11-27)

- A sale previously rescanned every placed object for staircase openings for every room floor and ceiling. Openings are now collected once per storey; non-stair objects are rejected before capture or wall-prefab lookup. Furniture deletion invalidates room usage, not structural geometry or wall variants.
- Wall contacts use a spatial lookup and upper walls are grouped by elevation (tilted walls retain the general path). Floor coverage collects slab bounds once per refresh and performs exact polygon tests only for nearby slabs. Exhaustive-reference checks retained the same wall variants before/after sales (318/317 walls).
- On the existing building, controlled edit-mode room recalculation after a sale went from approximately 1.13–1.17 s to 0.07–0.11 s. Rendered isolated Play tests sold furniture, a wall and an upper floor; room revisions remained stable afterwards. The 90-frame post-settle samples had p95 2.49–3.30 ms and max 2.98–4.07 ms. These samples exclude the first half-second after each transaction and are not a guarantee of interactive editor FPS or of zero click-frame spikes.
- `BuildingSaleValidation.Regressions` passed geometry, foundation coverage, room-use classification, sale transactions and exhaustive wall-cap comparison (`Documentation/BuildingSaleRegressions.log`, `BUILDING_SALE_REGRESSIONS_OK`). `BuildingSalePlayValidation.Run` passed the live-sale stability and ownership-tool checks (`Documentation/BuildingSalePlayValidation.log`, `BUILDING_SALE_PLAY_OK`). No scene or player save slot was written by these tests.
- Editor menu: `Tools/Criminal Game/Desarrollo/Poseer todos los edificios (Play)`. It grants buildings and their units to the local player (shared organization in Coop), including buildings loaded later in the same world while enabled. It neither spends money nor saves automatically. Toggle it off to stop future grants; already granted ownership remains in memory and persists only if the player saves normally. Disabled for network guests. Both this tool and the five-million tool are compiled out of exported builds; the latter now resolves the local player's economy instead of an arbitrary player's service.

### Cooperative organization foundation (2026-11-26)

- Confirmed design: Steam AppID 480 for development, host-saved world, host may start alone, up to four concurrent players with late joins. Steam lobby and transport are now implemented; see `SteamCoop.md` for test instructions and remaining interaction coverage. Real two-account verification is pending by user choice.
- Save version 13 adds persistent world identity and one organization per cooperative world. Properties/nicknames and the selected bank account are shared. Cash, inventory/equipment and the character-created flag remain individual. No character creator is implemented by this change.
- Loading older cooperative data merges distinct selected bank balances once, moves private property titles into the organization and closes obsolete intra-organization offers. Individual games retain separate ownership/accounts. No existing save file was written during validation. An out-of-range combined bank balance rejects migration instead of clamping away money.
- `PropertyMarketValidation.Run` passed the single-player market regression plus shared purchase, common-area protections, shared nicknames, individual equipment/cash, JSON reload without duplicated funds and late-member access. See `Documentation/CoopOrganizationValidation.log`, marker `PROPERTY_MARKET_VALIDATION_OK`. These are local data tests, not a Steam connection test.

- Upper-storey principal entrances still need deliberate authoring. Do not infer a whole storey as a dwelling. The user is editing the layout; this performance/market update does not rebuild it.
- Multi-storey dwelling connectivity through stairs is not implemented by the current door-only room graph.
- Multiple criminal organizations are not implemented; the cooperative world currently shares one organization.

## Existing building access update (2026-11-17)

User authorized modifying the existing building to give residential access its own exterior door while retaining an interior connection to the shop.

- Scene `10_World_City` now has an independent portal on the west facade, at plot-local X=-22, Z=-8, leading directly into the stair vestibule. The existing east shop entrance is retained.
- Closed the missing 4m south wall between the vestibule and shop/bathroom area. Existing corner/T packing is used instead of overlapping separate walls.
- Replaced the existing interior shop/vestibule door with the commercial principal-door variant, identity 1000000. It retains the previous construction identity, position and rotation.
- The room detector now finds 40 spaces. The commercial unit has 7 connected rooms and excludes the common vestibule. No upper-storey apartments have been declared yet; their stair/corridor arrangement still requires deliberate separation before enabling individual purchases.
- Backup before modification: `Documentation/BuildingAccessBackup/10_World_City.before-access.unity`. The setup refuses to overwrite the backup. The user's other authored changes were not rebuilt from the original generator.
- `BuildingAccessSetup.PlayTest` checks both opened-door passages with capsule overlaps, then runs the existing startup/Play/exit regression without creating or changing save slots. The headless run passed but emitted URP errors with a null graphics device; rendered validation uses a separate log.
- These are scene changes, not a migration of existing save slots. Previously saved construction records can override the scene's doors/walls when loaded.
- Rendered verification completed successfully: `Documentation/BuildingAccessRenderedPlay.log` reports both `BUILDING_ACCESS_PASSAGE_OK` checks, 40 runtime rooms, 60 stable frames and `BUILD_STARTUP_PLAY ... result=0`. The null-device RenderTexture errors did not recur in this run.
