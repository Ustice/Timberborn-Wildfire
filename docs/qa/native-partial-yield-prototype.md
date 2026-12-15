# Native partial yield and standing timber

## Standing timber in normal settlements

Each newly crossed log threshold can consume standing wood during the owned fire step. The native adapter requires a mature tree, a single accounted good (Log), matching Cuttable and Yielder components, a positive remainder and no reservation. It records only the amount actually removed. A skipped threshold expires with that step. Further damage can cross a new threshold, but loading a save, waiting for a reservation to expire or growing a sapling cannot spend an earlier one. Full burnout uses the existing stump action. Ordinary tree and crop ReduceYield requests remain unavailable in the live adapter.

The [season trial](../../scripts/qa/season/README.md#standing-timber-in-a-settlement) checks the actual native cutting yields against the named save supplement and the fire damage records across two game sessions.

`TimberbornPartialYieldLoss` writes only the installed native `Yielder._yield` GoodAmount after checking its named component/resource, positive request, native reservation and Enabled state. It preserves `_initialYield`, native grower state, GoodStack and reservations. No YieldDecreased/Gathered/WasCut event is fabricated. The exact tree/crop internal entry resolves the current original Guid/family, selects the component by the native Cuttable/Gatherable yielder name and resource, and rejects a mismatched or ambiguous reference. Annual crops such as installed Carrot use Cuttable; repeat-yield plants can use Gatherable. The crop entry supports either exact native form. The caller must hold the existing shared outer resource guard.

The legacy and 1.1.2.9 profiles in `TimberbornYieldContract` each check a complete set of eleven assemblies and the private field shapes before mutation. A mixture of the two builds fails verification.

## Timberborn 1.1.2.9

CuttableSpec and GatherableSpec opt out of positive yield persistence. In the installed game, a plant reduced from five to three loads at five even before a grower runs. Zero still saves and loads. Repeating native Load alone cannot fix this. The helper never changes the native persistence flag.

For these opt-out plants only, each positive remainder below capacity goes into the named entity component `Wildfire.PlantRemainderV1:<name>` with its good and original capacity. The decorator restores it before native initialization only if the original good, capacity and full initial yield agree. An existing native zero, conflicting capacity or invalid amount rejects the load. Full and depleted plants need no supplement. A subsequent save after depletion contains just the native zero for that yielder. Loading without the mod loses the positive remainder on this build.

`NativePlantWorldTests` passes a synthetic dead pine through the installed world.json reader and writer in fresh managed contexts. A cuttable log survives two stream rewrites alongside zero gatherable resin. Depletion persists across another rewrite. The fixture does not run a settlement, simulate walking or claim a worker picked up a log.

Reserved, inactive, missing-capability and no-yield outcomes return no removed quantity. Requests that would reach or cross zero return **DepletionRequired with zero removed**. They do not silently leave one unit after a partial application. The depletion/growth transition remains the next bounded native lifecycle proof, not permanent immunity for the final unit.

Tree results now carry an actual YieldLost receipt. The sink increments its applied ledger by that amount, rejects negative/over-request/contradictory/unknown-status receipts, and never infers yield loss from terminal or visual success. Existing successful fake APIs explicitly report the loss they model.

## Earlier build evidence

These results predate the plant persistence change. See the current tests above for 1.1.2.9.

- Actual helper5→3, zero harvest/yield-added callbacks, initial capacity5.
- Actual Yielder.Save/Load using native EntitySaver/EntityLoader/SerializedEntity and GoodAmount serializers restores3; next native ResetYield returns5. This is native in-memory serialization, not a world save file or live-game reload.
- Actual native GoodCarrier.PutGoodsInHands → Yielder.DecreaseYield → installed Gatherable harvest handler carries remaining3, leaves yield0, emits Gathered once and does not enable a leftover stack. This exercises the real native methods in their native completion order, not full YielderRemover navigation/reservation lifecycle.
- Reserved/inactive/depletion requests preserve quantity, initial capacity, Enabled and reservation; mismatched name/resource/version reject; multiple named yielders cannot redirect loss or resolve ambiguously.
- Exact adapter entry rejects absent identity and skips the missing original; positive Unity entity resolution remains game QA.
- A deliberate caller failure after the real field write poisons the same NativeResourceTransaction and blocks save/replay. The test does not claim a native quantity callback, because this helper intentionally emits none.
- Partial fake receipt requests [1,2,1] with actual [0,1,1], proving only the remaining deficit is retried. Terminal/visual results do not invent yield.

## Remaining work for repeat harvests

A native owner Guid survives harvest/regrowth. Cumulative damage/applied-loss state alone cannot identify a new named yield generation or retire old unavailable requests. Native YieldAdded follows ResetYield, but earlier observers can throw after the native value changes and before a later Wildfire listener. Activation therefore depends on the shared durable lifecycle/history design; resetting a Guid ledger to zero or relying on an unverified event-order assumption is insufficient.

The actual Yielder-only saver/loader fixture does **not** prove final whole-crop quantity after every native component loads. GatherableYieldGrower saves ripe progress1; its Load → FastForwardGrowth(1) → TimeTrigger.Finish can invoke Yielder.ResetYield. The actual native template factory puts the named Yielder before GatherableYieldGrower: a managed reproduction confirms saved3 becomes5 after ripe grower loading. The separate native PreInitialize correction rereads the same original native loader before model/reservation initialization; see [load correction evidence](native-gatherable-yield-load.md). Load-time YieldAdded must not be mistaken for a new gameplay generation.

Zero depletion also needs explicit native growth behavior. Changing quantity to zero alone can leave a finished crop timer stalled until reload. Raising Gathered as a substitute falsely reports harvest and runs unrelated consumers. The next audit must prove a narrow native grower restart/depletion operation, its exact reserved/disabled/dead eligibility, and its callback/save boundaries before wiring it into production.
