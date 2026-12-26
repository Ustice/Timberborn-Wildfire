# Owned paid reconstruction

The original owned reconstruction slice is explicit development QA for a fully destroyed, cold Hauling Post or Small Warehouse. The normal owned runtime now also exposes **Rebuild from scratch** in the selected damaged building's panel. That player action accepts partial damage and explicitly discards the surviving structure for its full original construction cost. The panel covers both factions’ Hauling Posts, aboveground storage, single wooden Platforms, straight and vertical Power Shafts, dwellings and Smelters. Both factions can also rebuild Gear Workshops and Wood Workshops. Folktails can rebuild Lumber Mills, Paper Mills, Printing Presses, Grills and Bakeries. Iron Teeth can rebuild Industrial Lumber Mills. A powered workshop stops transmitting power during reconstruction. Breeding Pods have separate stock and progress and are excluded. See the [Iron Teeth platform test](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#replacing-a-burned-platform). Proportional repair remains separate work.

Both routes require empty non-construction inventories and no structural dependents. Unsupported families, surviving usable stock, and dangerous cells reject before native mutation. Original construction backing may be empty for an imported finished body, or exactly its fully paid native cost. Partial, excess or foreign backing rejects. Neither accepted form is salvaged, credited or transferred to the replacement.

The session uses the exact retained owner and canonical damage. The adapter verifies its original native construction cost, captures the blueprint and placement before deletion, and disables native recovery. Finished construction inventory is already-paid body backing; it is discarded with the destroyed body. No salvage is added to the replacement.

The native replacement has a distinct Guid, starts unfinished with empty inventory, and requires its full original cost from ordinary builders. A typed player-preference snapshot preserves requested workers, worker type, workplace priority, volunteer consent, and pause through native setters and exact readback. Storage preferences retain the selected good, hauler priority, and one settled storage mode through native setters and exact readback. Workshops retain the selected recipe and hauling preference where available. The workshop must have an entrance, nobody inside, no surviving stock and no reserved delivery capacity. Both the selection panel and the final transaction check these conditions. Starting over discards any interrupted batch and fuel already in use. The full-cost route does not use the legacy batch transfer helper. The replacement receives no owned material before native completion. Subsequent lifecycle reconciliation retires the old origin and archives its exact remaining GPU material. The completed replacement is an ordinary fresh native material birth; it never inherits the old target, damage, or archived slots. This is full-cost reconstruction, not proportional repair or a new material-transfer protocol.

Preparation is read-only under the shared resource guard. Native mutation and identity receipt run under its mutation scope. Failure after deletion or creation prevents replay and saving. The development command is `qa-owned-rebuild <owned-cell-index>`; advance once afterward to reconcile the native lifecycle. The command does not pass arguments to the game launcher.

The player action resolves the exact selected Guid, settles native parallel work, and rechecks retained damage and every owned cell's heat before mutation. Normal paused saving admits the new native membership without advancing the GPU; the next step archives the retired material. This allows immediate save/reload after clicking rebuild. Housing retains player pause through native setters. The panel displays the exact native resource cost and gives specific refusal reasons for stock and structural dependents.

## December 19 · When homes support other buildings

After the warehouse fire and restoration of the Printing Press, a paused
0.1.0.88 survey on Mac Experimental found damage in all 19 Folktails homes.
Timberborn's own support check found that 16 homes (74 of 101 beds) held up
paths, roofs or other buildings. Only three Triple Lodges passed that check.
District access, occupancy and actual delivery still need separate checks.

The recovery panel checks the stack on selection or first damage and on
**Recheck supports**. A recheck can reveal **Rebuild from scratch** but can
never place an order. The actual order checks the stack independently.
This avoids a stack search on every panel update.

### In-place repairs are still experimental

In a private managed replay we restored each home's saved definitions, slot
bindings and damage ledger against the same field. The first run matched
zero homes because the Unity instance names ended in `(Clone)`. The adapter
now verifies the exact blueprint or its exact instance name. A scripted
backend accepted 19 separate full-price repair receipts covering 136 cells.
Other cells kept their material and all owner and slot identities stayed
unchanged. The bills came to 398 logs across nine Lodges, two Mini Lodges
and eight Triple Lodges. Payment callbacks were simulated.

Separate Unity shader tests exercised a two-cell building and an unsafe
upper floor. Managed tests exercised both factions, an interrupted payment,
a simultaneous bucket, save and reload, and a second fire. Players still
use replacement only. Native builder deliveries, cancellation, demolition,
reloading unfinished work and the return of residents remain to be proven
before enabling repairs in place.

## December 19 · Power through a damaged district

We reopened the [day 456 Folktails district](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-19--from-a-warehouse-fire-to-a-carrot-field)
from 0.1.0.86 in two private builds on Mac Experimental 1.1.2.9.
Seven of its 103 damaged sites were wood or paper workshops. The installed
blueprints and native tests cover eight additional faction templates,
including the Industrial Lumber Mill. The two live trials were Folktails.
Use the [workshop replay](../../scripts/qa/season/README.md#rebuilding-the-paper-district)
to compare a fixed recipe with a selected recipe.

The Paper Mill at (84, 63, 5) had consumed the ingredients for a batch
that was 79% complete. Rebuilding left an empty site with the same flip,
orientation, worker request and brigade preference. No salvage appeared.
Builders delivered four gears first, then finished the full 15 gears,
40 logs and 40 planks by fire step 1853. All five connections to the
neighboring Lumber Mill, Gear Workshop and Triple Lodge returned. At dawn
the mill held six fresh paper and the other 102 damage records were intact.

The second build added the power warning. At 1920 × 1080 the Printing Press
showed the cost and warning above **Rebuild from scratch**. The old press
had consumed paper and was 6.875% through a book. The replacement started
at zero with Books selected and two requested workers. By dawn it had
12 of each material and 1.25 hours of work. Reloading kept the entire
construction record, inventory and pending settings.

By day 458 the site held 28 gears, 24 metal blocks and 24 planks. At
fire step 2775 the press finished with 30 gears, 30 metal blocks and
50 planks. All five connections to the adjacent press and shaft returned.
At day 459 two workers had jobs there and the press held 12 paper.
The original network showed zero supply. We saw no book production by
the end of the trial. A restored connection alone cannot supply power.

### Getting the press running

Continued this Folktails save on the 0.1.0.88 preview with the original
compute bundle. On day 459 all four Geothermal Engines were closed by
fire. The press had paper but the network supplied zero power. Replaced
the engine at (98, 70, 5) through the recovery panel. The new site started
empty. The first delivery was two logs. At dawn on day 460 builders had
delivered 32 logs and 30 planks. The exact site, work and payment survived
reload. Builders supplied the remaining 18 logs without intervention.

At fire step 3622 the engine supplied 400 hp through its two original
connections. At step 3640 the same press had converted one of its 12 paper
into a book. All four original fields and the 101 unrelated damage records
survived through day 461. Both base factions passed the blueprint checks.
Only Folktails ran this live trial.

On a separate paused copy the district's Weather Station had its signal off.
Connecting the damaged engine disabled **Rebuild from scratch** and showed
the instruction to disconnect. Submitting a stale order also failed safely.
The only saved change was the new wire. Disconnecting it restored the
original state exactly and allowed the order. Players must reconnect
automation themselves after rebuilding.

## December 15 · Empty storage

The panel covers all three sizes of warehouse and tank for both factions, both Folktails piles and both Iron Teeth industrial piles. The installed 1.1.2.9 blueprints confirm 16 paid templates. The Underground Pile cuts into terrain and stays excluded. The panel explains whether goods, an incoming delivery reservation or someone inside is holding up replacement. The native adapter repeats the checks before preparing the order and before disabling recovery.

The [native component check](../../scripts/qa/native/README.md#rebuilding-empty-storage) preserved all 32 preference combinations across two editor processes. Assembly tests separately checked an empty inventory with a reserved delivery, cancellation, actual stock and an occupant. Native inventory saves omit capacity reservations, so an empty save alone cannot demonstrate that the live check works.

Across 318 archived end saves, 7,156 finished storage observations covered 67 distinct identities and 13 of the 16 templates. Each had full construction backing and a stockpile damage record. Nine distinct stores took damage. Of 42 damaged observations, 32 still held goods. Repeated saves include the same incident. These counts show why the stock check matters and do not estimate how often fire strikes.

For live verification use disposable copies of the day 217 Iron Teeth Small Tank at (51, 56, 16) with Badwater selected and the day 81 Folktails Large Pile at (29, 27, 3) set to logs. After cooling, verify the prices of 15 and six logs respectively and check supports. Use the paused comparison below, then reload and follow the builders through payment. The checker looks for the stockpile owner and compares the selected good, priority and all four modes. Refuse the nearby industrial pile with 20 Scrap Metal and the warehouse with 200 Berries. Check whether native Empty can move the goods while the store is closed. The earlier Small Warehouse trial below remains the live storage proof.

## December 15 · Housing recovery

The installed 1.1.2.9 blueprints have four Folktails dwellings and four Iron Teeth dwellings. The panel reads housing capacity from the selected home and cost from its building specification. Native blocking releases resident assignments. Before replacing a home, check that no adults or kits are assigned and nobody is still inside. Repeat both checks before disabling good recovery. The game assigns residents again once construction is complete and the home is available.

The native assembly checks exercised adult assignment, child assignment and physical presence separately. Each blocked replacement until cleared. An offline review of 318 archived end saves found 2,295 finished housing observations across four templates with matching construction stock and structure identities. All 63 with positive damage were Folktails Lodges without assigned residents. These observations include repeated copies of the same colony. They cannot establish physical vacancy or a successful replacement.

## December 20 · Rehousing a family after a grove fire

On Mac Experimental .141 we loaded a disposable day 81 Folktails dawn
with 11 burning cells on the far hillside. The empty Lodge at (39, 13, 4)
was cool and closed for damage. Its panel offered three beds for 12 logs.
A private observer called the same **Rebuild from scratch** handler as the
button. The replacement showed 0/12 logs and 0% progress. At fire step
16,751 the original damage record was gone. Other entities, smoke, fuel
and the two clocks stayed unchanged. We reloaded the new site before
unpausing and set construction priority to very high.

The large pile was empty. The Lumber Mill had 13 logs in its input stock.
After 465 fire steps the site still had no logs. In a second copy we added
12 logs to the pile before unpausing. Builders made six deliveries of two
logs each. The home reopened 147 steps after the order. Five steps later
two adults and a kit had beds.

We also reloaded the second copy after the first delivery. The site kept
its identity, priority, two logs and 0.0375 hours of work. The same builder
carried the next two logs with the same reservation. Eight logs remained
in the pile. The paused fire and smoke fields matched exactly. The Lodge
finished one native tick earlier in this run, at fire step 16,897 versus
16,898. The same three residents moved in. The fields differed at these
two completion times.

This checks one freestanding Lodge with the Mac player package and a
separate observer. Repeat the offer on the release candidate and test a
Rowhouse, occupied-home refusal and load-bearing refusal separately.

### Builder access with the Lodge still selected

We paused the same dawn and removed the path at (28, 27, 3). The district
could reach eight construction access points before the edit and none
afterwards. Restoring the path restored access. In .141 the panel
missed the warning on disconnection and kept a stale warning on
reconnection. Reselecting the Lodge after each edit corrected the text.

With the navigation listener in place, the open panel showed the warning
after the cut and cleared it after the repair. Reselecting gave identical
results. The offer stayed at 12 logs and the button remained available
so players can queue work ahead of a path. After reconnection the order
created an empty site and passed the paused comparison below.

### Checking the saves

Run the paused comparison locally with two saves from the same load. The final argument is the width of a square map. Use 50 for the Lodge trial and 128 for the earlier platform. The check requires the original damage to retire, the replacement to be empty and unpaid, and the other entities and fire fields to stay unchanged. It also checks orientation, pause setting and the native receipt. Check the actual panel and resupply separately.

```sh
python3 -B scripts/qa/season/rebuild.py before.timber ordered.timber game.log 50
```

For a partially supplied replacement, save with a second delivery on the
way. Reload and save again before advancing time. Use the replacement ID
from the original `wildfire_owned_player_rebuild` log entry. The check
requires a loaded carrier with a matching reservation. It compares the
site, its incoming reservations and cargo, and the paused fields and clock.
Both checks reject resident assignments to an unfinished home. Check for
beavers physically inside the old home separately in the game.

```sh
python3 -B scripts/qa/season/rebuild.py --delivery partial.timber restart.timber "$replacement" 50
```

## Normal player control and paused save

On `6b475480`, all 2,160 native tests pass, including empty/full construction backing, safe refusals and uncertain mutation handling. Focused paid-replacement tests also verify immediate paused save/restore for partial and total damage. All 45 installed files match (`owned-player-rebuild-backing-parity.json` under `qa-evidence/owned-native-staging-2026-09-11/`).

The cold Barrack from the completed owned Warden incident retains 14 fuel bands across five of its twelve cells. Its normal panel offered a full-cost replacement for **40 Logs**. The first build refused its empty imported construction backing; the refusal preserved the exact building, all inventories and the complete Wildfire snapshot (`owned-player-rebuild-refusal-parity.json`). Supporting empty backing does not grant a refund or reduce replacement cost.

The corrected normal action replaced `848d864c-e012-4153-b87c-b4e3f8e5f0b2` with `db7ec8cf-7101-489f-81da-01b87cc3380f`. The native panel showed 0% construction and Logs 0/40. At unchanged tick 250, `QA-Owned-PlayerRebuildPending250` contains exactly that one new unfinished entity, no new inventory stock, and the old identity retired with its twelve GPU slots unchanged pending the next handoff. No recovered stack appeared. Normal UI reload and paused save into `QA-Owned-PlayerRebuildReload250` preserve the complete Wildfire snapshot, every inventory, and the replacement entity exactly. Both snapshot hashes are `cf912d56623e234c68249e20d9a2712c8a65cef2a24fefa064af95ec774dfbe9` (`owned-player-rebuild-{pending-native,pending-owner,reload-parity}.json`). Ordinary builders then delivered the full 40 Logs. The fixture initially had only five available Logs; a normally placed, connected Lumberjack Flag harvested trees to supply the remaining construction. No additional goods were authored for this run. At tick 1126, `QA-Owned-PlayerRebuildPaid27` contained 27 Logs and 1.22500014 build hours. Normal reload into `QA-Owned-PlayerRebuildPaid27Reload` preserved the entire replacement, all inventories and the complete checkpoint exactly (`5dbb41366847f378d5b1844bd1d384a0b120c54f1d636fe0f8edd7c3e257416f`).

At tick 1884, the same replacement was finished and housed six residents. Its fresh target 984 had twelve slots, total fuel 96 and zero damage. The original target 497 had no active slots; its twelve archives retained the exact original packed cells and companions, including 14 remaining fuel bands. The Lumberjack Flag was paused after supplying construction and retained 20 Logs. `QA-Owned-PlayerRebuildFinished` reloaded on `332a15b8` into `QA-Owned-PlayerRebuildFinishedReload` with the complete replacement, every inventory and the Wildfire checkpoint identical. Both snapshot hashes are `97f8fe0d8fd22f6726324cb666f51340fd845956a7862ea26ac5b86175cafa85`. The native panel still showed six residents and no fire closure. Evidence includes `owned-player-rebuild-{paid27-parity,finished-reload-parity,finished-old-owner,finished-new-owner}.json` and `owned-player-rebuild-finished-occupied.png`.

This run also exposed a startup presentation defect: ordinary harvested stumps were incorrectly charred by construction of the legacy tree adapter before owned initialization. `332a15b8` selects the owned adapter directly for owned saves. Reload now restores ordinary brown stumps while preserving the exact saved authority; only identities recorded as charred by owned consequences receive burned presentation. All 2,160 native tests pass, and all 45 installed files match this build (`owned-startup-presentation-parity.json`). The logging/construction run used accelerated native simulation and is not a performance benchmark.

The earlier development-command slice passed all 2,057 native tests and 70 script tests. Those tests cover original retirement, exact archives, no material while unfinished, distinct completed ownership, complete restore, rejected hot/partial damage, safe preparation failure, and fail-stop mutation failure. All 45 deployed files matched.

## Native payment, completion and two reloads

`QA-Owned-PaidRebuildFixture` copied the cold damaged Hauling Post checkpoint. Its district-center output was deliberately authored to contain 20 Logs and 10 Planks as finite QA supplies; the owned checkpoint was unchanged. Normal builders performed all subsequent delivery and construction. Fixture authoring is recorded in `structure-rebuild-fixture.json`.

The original Hauling Post `42c27595-04d0-4a11-867f-4475f6b57971` was replaced by native unfinished entity `4ad48f30-9ed8-4338-88e3-e549585fdcb2`. The native panel showed 0% construction, Logs 0/20 and Planks 0/10. Tick 76 retired the original owner and archived its 18 slots byte-for-byte. No recovered stack appeared; every other inventory was unchanged. The replacement had no inventory stock, owner binding, or active fuel. Actual GPU restore was exact.

Ordinary construction reached 18 Logs, 10 Planks and 1.71875 build hours (the panel showed 85%). `QA-Owned-RebuildDeliveryFast` at owned tick 78 contained a 4,532,287-byte payload (`73018ec3e44f5011ac7594b28459eed75f678797860fb417d557cfbe4242fc01`). Normal UI reload and explicit resume preserved that payload, every inventory, and the entire replacement entity exactly. Construction materials still supplied no owned fuel.

Builders then completed the same replacement Guid with the full 20 Logs and 10 Planks. It became target 964 at tick 79, with 18 fresh slots, total fuel 90, no inherited damage, and no fire blocker. The native panel showed Workers 5/5. All 18 original archives remained exact and retained under the retired original identity; the old damage registration was retired rather than transferred to the replacement.

`QA-Owned-RebuildFinished` contained a 4,533,825-byte payload (`8e9941628e325d9f979fb5eaac537b563314c29f590dfefeede19b54d4328168`). A second normal UI reload and explicit resume into `QA-Owned-RebuildFinishedReloaded` preserved that payload, every inventory, and the complete replacement entity exactly. Native readback confirmed the new identity, fuel five in cell 32611, no fire blocker, and player pause off. Evidence is under `qa-evidence/owned-native-staging-2026-09-11/structure-rebuild-*` and the `QA-Owned-Rebuild*` saves.

This proves the full-cost empty-Hauling-Post route. Other building families, stock conservation across reconstruction, partial repair, structural dependents, and automatic production dispatch remain open.

## Nondefault workplace preferences

The follow-up settings build passed all 2,057 native tests and all 45 deployed files matched. `QA-Owned-RebuildSettingsFixture` copied the cold damaged original with three workers requested, VeryHigh workplace priority, and player pause enabled. Worker type remained Beaver and Iron Teeth volunteer consent remained false.

Native reconstruction created `c746b496-7539-4d3d-9d75-6d0305813ac4`. `QA-Owned-SettingsBefore` and `QA-Owned-SettingsPending` had identical Workplace, WorkplaceWorkerType, WorkplacePriority, PausableBuilding and Wildfire.FireBrigadeWorkplace fields across the replacement. The native panel showed Workers 0/3, highest workplace priority, Paused, and zero supplied construction materials.

Normal UI reload/resume into `QA-Owned-SettingsReloaded` preserved the complete replacement entity, every inventory, and the 4,530,425-byte owned checkpoint (`49307c294aeb0177eec64f41f935a7b87739e0ffc67cd2c0428fe2852f2cac2a`). After explicitly using the native Resume control and prioritizing construction, ordinary builders completed the full 20-Log/10-Plank cost. `QA-Owned-SettingsFinished` retained three requested and assigned workers, VeryHigh workplace priority, Beaver worker type and volunteer consent false. Its actual GPU restore was exact. Evidence is under `qa-evidence/owned-native-staging-2026-09-11/structure-settings-*`. Bot selection and affirmative Folktails volunteer consent remain outside this live fixture.

## Empty Small Warehouse and surviving-stock refusal

The storage extension passed all 2,057 native tests, and all 45 deployed files matched. The corrected fixture selected empty Small Warehouse `6d96d17e-f979-4b10-902d-f057fd67e528` at (26,24,4), with Bot heads selected, hauler priority enabled, and Supply mode. An earlier coordinate mismatch ignited the stocked warehouse at (21,24,4); save readback identified that mismatch before reconstruction. Its 30 Fertile Ash provided a separate refusal case: rebuild rejected, preserving that entire warehouse, every inventory, and the owned payload. Two unrelated beaver model rotations normalized during native reload.

At tick 189, the intended empty warehouse had canonical damage one, fuel zero, heat zero, and its fire blocker active. Native reconstruction created `b1a9b9c4-ea8b-4e51-963d-7817bc35a7d4`. The panel showed 0% construction, Logs 0/3, Bot heads 0/30, hauling priority and Supply mode. Tick 190 retired the original identity with its one spent slot archived exactly. The replacement had no stock or owned fuel while unfinished. Actual GPU restore and native UI reload into `QA-Owned-StoragePendingReloaded` preserved the complete replacement, every inventory and the 4,533,573-byte owned payload (`7530596c51e51de741dcd8d92b6abecc30af801ea3c74092c5cf2980372802bf`).

Ordinary builders supplied the full three Logs and completed the same replacement. At tick 191 it became fresh target 965 with fuel two, zero damage, and no fire blocker. Its selected good, hauling priority, and Supply mode remained intact. Actual GPU restore and a second native UI reload into `QA-Owned-StorageFinishedReloaded` preserved the complete replacement, every inventory and the 4,534,853-byte owned payload (`72bd8336096123f523375225065274119bf9fd4a1a75d1c3854d823758cbcd28`). Evidence is under `qa-evidence/owned-native-staging-2026-09-11/storage-rebuild-*` and `storage-correct-*`.

This proves empty Small Warehouse reconstruction and safe refusal of surviving stock. Transferring surviving stock, proportional repair, and other building families remain separate work.
