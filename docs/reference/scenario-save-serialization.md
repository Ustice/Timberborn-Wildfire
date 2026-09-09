# Scenario save serialization

Analysis performed on 2026-09-09 using 33 existing `.timber` archives (30 distinct SHA256 hashes), five before/after comparisons, and the installed native serializers. This establishes concrete inputs for expanding the scenario generator. It does **not** establish that newly authored worlds load, simulate, or survive reload.

## Sources and reproducibility

The corpus includes `Maps/Fuel.timber`, Fuel's empty/populated/food variants, Wildfire testing variants, QA Tunnels and Booms, the Forest 50x50 fixture, generated TWF-119/TWF-133 scenarios, and the recent Folktails/Iron Teeth QA saves. All originals were read only; their hashes were checked again after inspection.

| Serialized game version | Archives | Use |
| --- | ---: | --- |
| `1.1.2.4-52e959e-xsm` | 11 | Current healthy population, Warden placement/supply/return |
| `1.0.13.1-b769e88-xsm` | 11 | Fuel terrain, forests, food, stores, tunnels and explosives |
| `1.0.13.0-1e60728-xsm` | 10 | Earlier populated settlements and TWF-119 |
| `0.7.8.0-547e472-xsm` | 1 | Historical large-colony shape, not a current template |

The checked-in [inspector](../../scripts/inspect-timberborn-scenarios.ts) reuses the generator's archive reader. It reports archive/member hashes and sizes, version, dimensions, packed-array shapes, template/component/field coverage, named inventory records, duplicate IDs, and candidate entity references. It can compare entities by ID and components by canonical JSON, ignoring object-key and entity-list order. Array order remains significant.

```bash
bun scripts/inspect-timberborn-scenarios.ts \
  "$HOME/Documents/Timberborn/Maps/Fuel.timber"

bun scripts/inspect-timberborn-scenarios.ts --compare \
  "$HOME/Documents/Timberborn/ExperimentalSaves/Wildfire Iron Teeth QA 2026-09-07/Response supplied 2fd29af.timber" \
  "$HOME/Documents/Timberborn/ExperimentalSaves/Wildfire Iron Teeth QA 2026-09-07/Charged withdrawal 85961c2.timber"
```

Output is JSON on stdout; the inspector never extracts or writes archive members. Local detailed evidence is under `qa-evidence/scenario-serialization-2026-09-09/`: `corpus.json`, `inspection.json`, five comparison reports, and `native-provenance.json`. Those artifacts retain source paths and hashes; complete player saves are not checked in. Large/opaque singleton values such as Wildfire snapshots are represented by hashes, not interpreted as ordinary editable JSON.

Native inspection used `ilspycmd 11.0.0.9375` on installed `Timberborn.WaterSystem`, `Timberborn.MapIndexSystem`, `Timberborn.TerrainSystem`, and `Timberborn.BlockSystem` assemblies. Their hashes are in the provenance artifact. Decompiled implementation stays in `/tmp/wildfire-scenario-native-inspection/`, outside source control. The findings below summarize it.

## Archive envelope and version boundaries

Both maps and saves are ZIP archives with `world.json` and `version.txt`. The observed map has `map_metadata.json` / `map_thumbnail.jpg`; saves have `save_metadata.json` / `save_thumbnail.jpg`. World roots contain `GameVersion`, `Timestamp`, `Singletons`, and `Entities`. Preserve the source's archive members and version declarations until a deliberate migration is performed.

Do not classify by directory or filename: `Maps/Wildfire Forest 50x50 QA.timber` actually contains **save** metadata and singleton state, and is byte-identical to its ExperimentalSaves counterpart. Of the 33 inspected archives, 32 are saves and one is a map.

The generator already validates the native save-metadata timestamp shape `MM/dd/yyyy HH:mm:ss`. That validation alone says nothing about the contained world's compatibility. Older examples also differ in singleton names and goods catalogs; copying old entities into a current save is not an established migration.

## Terrain and coordinate systems

`Singletons.MapSize.Size` stores horizontal `X`, `Y`. `Singletons.TerrainMap.Voxels.Array` is a space-separated packed Boolean list (`0` or `1`), **not a heightmap**. Every inspected archive has 23 serialized terrain layers. Examples:

| Dimensions | Terrain tokens |
| --- | ---: |
| 50 × 50 × 23 | 57,500 |
| 100 × 50 × 23 | 115,000 |
| 128 × 128 × 23 | 376,832 |
| 256 × 256 × 23 | 1,507,328 |

Installed `MapIndexService.Pack` / `Pack3D` establish archive indexing:

```text
archive index = x + y * width + layer * width * height
```

Runtime arrays include a one-cell horizontal margin. Their index is `(y + 1) * (width + 2) + x + 1 + layer * (width + 2) * (height + 2)`. A serialized **array position** and a runtime **referenced index** are different things.

Block coordinates use X/Y for the map plane and Z for elevation. Actor `Character.Position`, `Walker` positions, and Warden approach/destination vectors use Unity coordinates: X/Z on the map plane, Y for elevation. Translate these explicitly. `BlockObject.Save` additionally includes native `BaseZ`; its loader subtracts that template-derived offset. Do not infer every template's placement origin from its visible model.

Terrain generation can express flats, channels and overhangs by editing voxels. It must also account for existing objects, water/soil state and coordinate designations. Resizing changes all spatial arrays and referenced indices; a same-size, local terrain edit is the smaller first implementation.

## Water and soil serialization

Current observed `WaterMapNew` contains `Levels`, `WaterColumns.Array`, and `ColumnOutflows.Array`. A packed array has `width * height * Levels` tokens. Levels represent stacked column slots, not the 23 terrain voxels. Each nonempty column records its own floor elevation.

The installed `WaterColumnPackedListSerializer` writes:

```text
0                                      # empty column
waterDepth:contamination:overflow:floor:oldWaterDepth
```

For example, `0.690307:0:0:3:0.6909341` has floor **3**, depth **0.690307**, and previous depth **0.6909341**. The final field is not an elevation. Native decoding also accepts four fields (previous depth defaults to current depth) and three fields (floor defaults to zero). The 0.7.8 archive contains four-field columns; both sampled 1.0.13 and 1.1.2.4 families contain five-field columns. Missing format fields must follow verified loader rules, not guessed defaults.

`ColumnOutflows` is a separate compound format:

```text
0                                      # no directional targets
bottom:left:top:right[:additionalFlow...]
each flow = 0 OR runtimeIndex3D|flowAmount
```

The directional order and `Index3D` meaning come from the installed serializer. `0` is a missing target (native index -1), while `0|0.25` is a real flow to index zero. Preserve or deliberately rebuild runtime-index references when changing dimensions or column structure. The native writer collapses a value with all four directional targets absent to `0`, even if additional outflows were supplied. Arbitrarily invented outflow records need not survive a native round trip.

Related spatial state includes:

- `WaterEvaporationMap.Levels` / `EvaporationModifiers.Array`;
- `SoilMoistureSimulator.Size` / `MoistureLevels.Array`;
- `SoilContaminationSimulator.Size` / `ContaminationCandidates.Array` / `ContaminationLevels.Array`;
- `PlantingService.PlantingMap`, `TreeCuttingArea.CuttingArea`, and Wildfire crop/forestry designations.

Read each service's own level count. The historical 256×256 example has five water/evaporation planes but four soil planes. Zero-filling all these arrays to the same length is not justified.

The existing [map-fixture exporter](../../scripts/export-timberborn-map-fixture.ts) uses the final water token field as elevation and derives Y from the full flat index without separating column planes. That simplified reader is unsuitable as the new scenario water codec. This analysis did not change its behavior.

## Building creation and sparse defaults

Entities have a unique `Id`, a native `Template` name, and a `Components` object keyed by serializer component name. Saves omit many defaults. An absent component is not evidence that the entity lacks that runtime component.

The newly placed Warden is serialized as:

```json
{
  "Id": "7f7df8f2-00d6-43eb-93bf-74030fa53399",
  "Template": "Wildfire.WardenStation.IronTeeth",
  "Components": {
    "BlockObject": { "Coordinates": { "X": 29, "Y": 31, "Z": 4 } },
    "Workplace": { "DesiredWorkers": 1 },
    "WorkplaceWorkerType": { "WorkerType": "Beaver", "WasSet": false }
  }
}
```

This is an observed existing entity, **not** an instruction to reuse its ID for new instances. A new instance needs a fresh unique identity and validated placement.

Installed loader evidence makes two defaults explicit:

- `BlockObject.Load` defaults omitted orientation to `Cw0`; flipping is constrained by the template.
- `BlockObjectState.Load` defaults missing `BlockObjectState` or missing `Finished` to **finished**. Native saving only writes the unfinished case. In QA Tunnels and Booms, an unfinished tunnel has `BlockObjectState: { Finished: false }` plus construction progress and construction inventory. A generic `Constructible.Finished` flag, as used by the old art-preview script, is not this native saved-state contract.

The native `BlockObject.AddToServiceAfterLoad` validates placement and feature-toggle compatibility; invalid loaded blocks can be deleted with a loading issue. A game reaching its main view therefore does not prove every generated building survived. Acceptance must verify exact expected IDs/templates/coordinates afterward.

Use a version/faction-specific catalog of admitted entity shapes. Match native footprint, support, orientation, entry geometry and template dependencies. Building specs supply runtime components omitted from saves; the scenario definition should express player-relevant configuration rather than fabricate every component.

## Inventories, workers and active jobs

The stock shape is component-specific:

```json
"Inventory:Wildfire.WardenStation": {
  "Storage": { "Goods": [{ "Good": "Water", "Amount": 20 }] }
}
```

Other examples include `Inventory:Stockpile`, `Inventory:ConstructionSite`, and actor `Inventory:Wildfire.WardenEquipment`. Stockpile configuration also includes `SingleGoodAllower.AllowedGood` and `StockpileVisualizers.CurrentGood`. Residual construction inventory can appear on completed buildings; summing every `Storage.Goods` array is not a native available-stock count. Capacities and allowed goods come from native template/component initialization.

References are distributed through actor state:

| Saved path | Observed encoding |
| --- | --- |
| `Worker.Workplace` | building GUID |
| `Citizen.AssignedDistrict` | district GUID |
| `Dweller.Home`, `Enterer.CurrentBuilding` | building GUID |
| `BehaviorManager.RunningBehavior` | GUID plus `:ComponentName` |
| `GoodReserver.*Reservation.Inventory` | GUID plus `:Inventory:Name` |
| `Walker.CurrentDestination.Accessible` | GUID plus component name |
| `Wildfire.WardenExecutor.Station` | station GUID plus `:WardenStation` in the captured old sortie |

The GUID scanner finds these string forms, including colon-qualified inventory names. It is intentionally a **candidate** scanner: it does not prove template components exist, parse opaque Wildfire snapshots, or find numeric outflow references and every possible mod encoding. Some older Fuel saves have unresolved notification subjects referring to absent entities. Do not blindly reject or delete every GUID-shaped string as a broken live reference. No current 1.1.2.4 sample has an unresolved candidate, and none of the 33 archives has duplicate entity IDs.

A charged Warden also serializes phase, target cell index, elapsed phase time, approach and destination, behavior ownership, movement and equipment. The current source has subsequently moved behavior ownership to the actor; captured old station-owned references are historical compatibility inputs, not the preferred new job layout. See [behavior ownership](../qa/warden-behavior-save-owner.md).

For new scenarios, retain a healthy population and let native work assignment establish jobs after setup. Do not clone a worker in the middle of a task or move a building without auditing inbound references and outstanding reservations. For interruption/reload tests, use the actual saved active state deliberately.

## Observed transitions

All Warden pairs below share game version 1.1.2.4 and dimensions 100×50. These are archive comparisons, not newly executed gameplay tests.

| Pair | Observed difference |
| --- | --- |
| Healthy start → Placed Warden | One station added; no entities removed; only one existing actor's movement/walker components changed. Only `DateSaltService` changed among singletons. Terrain, water and Wildfire snapshot were identical. |
| Connected Warden → Supplied Warden | Same 936 entities; station gains named Water20 inventory and an assigned worker reference appears. 296 entities changed as ordinary simulation elapsed. |
| Response supplied → Charged withdrawal | Same 963 entities. Station 2 Water20→19, worker equipment absent→Water1, active Warden phase5/Returning and destination recorded. Station 1 remains Water20. |
| Charged withdrawal → Returned charged | Same 963 entities; station/equipment quantities remain 19/1. Warden executor state disappears from the returned worker, while the charged equipment persists. |
| Fuel → Fuel with beavers | 26 entities added, one path removed; additions include 12 adults, seven paths, four gatherer flags, a bridge, bush and turbine. This is not an isolated population-only transformation. |

Key source hashes:

| Archive | SHA256 |
| --- | --- |
| Healthy start dbe2b5f | `fec30ceac28ef8aad07e3e32795e0ddabc5aae11e01c47d456514d15e33cf8cd` |
| Placed Warden b21f118 | `e77410b6857a3dff4112c7984ee3e98ca090a4702250cfd6ee2ca3fa374674b8` |
| Response supplied 2fd29af | `2b19c1310df22166a635f867822158c63273eff74ad1d7514e0bc4f808ce8588` |
| Charged withdrawal 85961c2 | `04f482ae91e5f685204135764278326fe6e78c84c6133b64e740f4062fd827ef` |
| Returned charged 85961c2 | `01b47304e145d381870a3d265dc01b8e6b3b249f7349d63515a956c91c0322a9` |

## Recommended generator boundary

The next implementation now exists as the bounded [Warden clearing authoring profile](../qa/generated-warden-scenario.md). That page records generation and native acceptance status. The analysis and historical statements below describe the earlier checkpoint-selection generator.

The current generator copies archives and selects **existing, unmoved** entity checkpoints. Its `generated` report field does not mean it created entities. The inspector and this analysis add the foundation for actual authoring; terrain and building mutation are not activated by this change.

Implement the next generator slice around a current healthy Ironteeth save, same map dimensions, a versioned scenario definition, and a limited catalog: Warden station, Path, native water storage, and selected trees. Generate fresh entity IDs, explicit placement/configuration, and a manifest of expected native survivors. Use native load/save to prove sparse default initialization before broadening the catalog. Include one real water-supply connection and allow native staffing/hauling to occur during acceptance.

Then add a versioned voxel/water codec with small local terrain operations, owned water/soil reinitialization policy, and the explicit difference between packed offsets and runtime target indices. The Fuel examples provide rich geometry and stores, but need current-game migration/revalidation before serving as 1.1.2.4 building templates. Arbitrary resizing and cloning active populations are larger followups.

Every plan must explicitly choose between **fresh scenario initialization** and **continuing a saved incident**. Current recent saves contain `WildfireRuntime.Snapshot` beginning `WF\t1`, including dimensions/tick and opaque encoded fields. Copying that snapshot unchanged after arbitrary terrain/entity edits can preserve old fire state. Erasing it from an active incident can discard intended history. Do not quietly select either policy; implement and validate the appropriate fresh initialization or coherent restore path together with actor jobs/designations.

## Executed validation and limits

- Read 33 archives, compared five pairs, and verified unchanged source SHA256 hashes.
- The focused Bun inspector/generator tests cover layered arrays, sparse fields, named inventory, reference candidates, identity alignment, component changes and malformed envelopes.
- Six [native serialization cases](../../tests/Wildfire.Timberborn.Tests/NativeScenarioSerializationTests.cs) execute the installed water/outflow serializers. They establish field order, old-format defaults, missing-target/index-zero distinction, additional flows and native extra-only collapse. The initial extra-only round-trip assumption failed; the final test records the actual native behavior.
- TypeScript checking passes. Native serializer tests run under .NET with installed assemblies; they do not run Unity water scheduling or instantiate a colony.
- No new map/save was authored, no game/Unity session was launched, and no gameplay suppression or persistence acceptance is claimed by this analysis.
