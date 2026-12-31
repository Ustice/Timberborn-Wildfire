# Beaver exposure and work speed

Each fire step samples the neighborhood around each resident. The [sampler](../../src/Wildfire.Timberborn/Beavers/TimberbornBeaverFieldExposureTelemetry.cs) sums the observations once and gives the snapshot its fresh array. The public factory copies caller-owned lists so later edits cannot change a published report.

The [workspace](../../src/Wildfire.Timberborn/Beavers/ResidentSamples.cs) keeps a reusable list of neighborhoods. It reads the committed step directly, counting a shared tile for each resident. Cold, flame-free tiles with empty transport contribute a clear reading immediately. The sampler reuses other readings across overlapping neighborhoods until that survey ends. GPU inspection and verification collect the full set of distinct indices. A nested read gets its own workspace. Each classification keeps the original cell indices for its resident, even after the resident moves. The [sampling tests](../../tests/Wildfire.Timberborn.Tests/TimberbornBeaverFieldExposureTelemetryTests.cs) cover overlapping neighborhoods, movement during a read and reuse on the next step.

## Recovery comes first

The [batch](../../src/Wildfire.Timberborn/Beavers/BeaverExposureBatch.cs) checks which residents have an active reaction or a remaining dose. A resident who was absent from the sample keeps their history. A resident seen in clear air can recover even beside flames or over tainted ash. If the same worker appears more than once, any respiratory exposure keeps the smoke penalty active.

The [history](../../src/Wildfire.Timberborn/Beavers/BeaverExposureHistory.cs) records the order residents first received a decision. Reloading establishes that order from the first valid entry per resident in the save. The batch sorts only the residents recovering this step into callback order, so a plume does not require scanning every past resident.

The dispatcher finishes selecting recoveries before it calls any native worker. It ranks new work after those callbacks finish. A nested dispatch gets its own batch. On return, the dispatcher clears the references and keeps the storage for another step.

## Who gets the next decision

Residents with no previous success go first. The rest follow in order of oldest saved `LastDecisionTick`, then ordinal beaver ID. Tick zero counts as a real decision. Repeated observations for one resident retain their original order.

Only successful applications spend the budget. This includes `NoOp` when it advances the dose. Cooling residents and unsupported actions leave room for later workers. Once the budget runs out, the dispatcher stops calling the actuator. Persisting the last successful tick lets later workers progress across a reload as simulation time advances.

## Heat, smoke and failures

The worker-speed actuator declines heat actions. For mixed exposure, the [dispatcher](../../src/Wildfire.Timberborn/Beavers/TimberbornBeaverFieldBehaviorDispatcher.cs) can then apply smoke once under the same budget and cooldown. This fallback requires an explicit unsupported result, which guarantees that nothing changed. Failed delivery stops the batch. [Native smoke delivery](../qa/smoke-native-delivery.md) covers callback failures and the save guard.

## Reading the counters

[Exposure metrics](../../src/Wildfire.Timberborn/Beavers/BeaverExposureMetrics.cs) record an observation before calling the actuator. The callback can see that observation immediately. Dose, penalties and recovery advance only after successful delivery. The first clean sample releases the work penalty. Later clean samples can still reduce the dose. Clearing the dispatcher resets these counts and keeps the lifetime totals for saves and loads.

[Step traces](../../src/Wildfire.Timberborn/Beavers/BeaverExposureTrace.cs) format the sample and dispatch summaries in diagnostic builds. Player builds skip taking a counter snapshot for those messages. The explicit per-resident sampling option works independently.

`DecisionsEvaluated` includes cooling and deferred candidates. `UnsupportedDecisions` counts final unsupported outcomes. A successful smoke fallback counts as smoke. The legacy `FireHeatActiveFlameContacts` diagnostic estimates nearby flames from the neighborhood maximum. [Flame injuries](../../src/Wildfire.Timberborn/Beavers/BeaverFlameInjuries.cs) use direct contact separately.

[Batch tests](../../tests/Wildfire.Timberborn.Tests/BeaverExposureBatchTests.cs) cover missing and duplicate observations, nested dispatch, tick zero and snapshot ownership. [Capability tests](../../tests/Wildfire.Timberborn.Tests/TimberbornBeaverUnsupportedDispatchTests.cs) exercise mixed hazards and 130 residents competing for a bounded number of decisions across cooldown and reload.
