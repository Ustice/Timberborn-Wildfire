# Normal owned runtime and verification

Complete WF2/OWNED4 saves now load through the normal Timberborn runtime. The loader stages native definitions and GPU material history, restores retained presentation and structure closures, publishes the visual buffers, and attaches the owned fire system to the shared resource coordinator. Legacy saves and new settlements still use the existing route. Per-step owned observation cost must be reduced before enabling this route for new settlements.

## Dispatch and persistence guarantees

The whole dispatch excludes saves. The GPU step runs before the owned consumer acquires the native mutation latch, allowing water and ash executors to use their existing resource commit boundaries. Owned burn consequences then run under the same coordinator. Only an explicit unapplied step remains retryable. A committed or uncertain step with incomplete consequence or presentation delivery invalidates continuation and saving.

A selected resource can share a step with a material handoff: older queued inputs run first, material changes next, and one resource input last. Both receipts finish before listeners. Rejected or unreadable material receipts cannot authorize resource payment. Deferred handoffs cannot run an ordinary step past unreconciled material, and continuing construction cannot monopolize the existing four-way resource scheduler.

Owned presentation skips the legacy damage, tree, crop, inventory, burnout and rollback callbacks. Shared visual effects, infrastructure, ash, alerts and field behavior consume the completed owned result. Infrastructure reads the current damage service after membership changes. Retired natural owners retain their accounting history without receiving native rehydration callbacks.

Normal saving captures settled native membership without executing a fire step. Complete validation precedes publication of the registry, damage and consumer. GPU active cells and archives remain authoritative, including a save before the first material handoff. The next advancement replans any pending transition. An owned runtime cannot fall back to legacy or empty capture after releasing the loaded snapshot. Incomplete older owned formats remain unavailable with their saved bytes preserved.

Paused initial loading completes only already scheduled native parallel work. Owned dispatch waits for the settled native boundary. Ash restoration uses the owned simulator's saved tick and transport fields, retaining decay history while reconciling actual material.

## Live normal-runtime evidence

All artifacts below are under `qa-evidence/owned-native-staging-2026-09-11/`. They are local evidence, not release certification.

On `9e233337`, a disposable copy moved the exact owned checkpoint from `QA-Owned-PresentationFixture` into the normal runtime singleton. Loading `QA-Owned-NormalRuntime18` reached ready at tick 18 on a 100×50×33 grid with 958 owners. The first paused save retained the complete OWNED payload, all BURN records and every inventory. Normal ash restoration added one derived row for existing GPU ash; that original development envelope was therefore not byte-identical.

Automatic normal-speed simulation completed ticks 19–42. Native gameplay removed Canola `6c03a580-fb4e-4298-9007-41f1bfe95ef1` and planted replacement `515e4c66-b72d-4415-8bcb-2eaca9e6e595`. Reload exposed an incorrect presentation attempt against the retired crop; filtering rehydration to retained owners fixed it. The next comparison exposed the ash timestamp resetting to zero; using the owned saved tick fixed that separately.

On `eff551e9`, loading `QA-Owned-NormalStepped42` and saving paused as `QA-Owned-ExactReload42` preserved the **entire Wildfire snapshot and every native inventory exactly**. Both snapshot hashes are `b1e623eda98923386e7e4b63c22845a0af1becffa601576054f480d5dd336c0a`. The envelope contains one OWNED row, one ASH row and 958 BURN rows. `owned-exact-reload42-parity.json` records both archive hashes and the exact comparisons. `owned-capture-reuse-parity.json` confirms all 45 installed artifacts matched the build.

The [normal Warden response regression](material-resource-live-regression.md) separately verified two physical water applications, lower and upper target quenching, and exact save/reload inventories using the rebuilt shader on the existing runtime. It does not yet prove an active Warden incident on the normal owned route.

## Performance gate

The first normal owned run took 623.106–711.291 ms per advance, median 647.093 ms across 24 dispatches. Reusing already validated full-world body facts during retained observation reduced the median to 532.427 ms across 44 dispatches on `eff551e9`; this remains unsuitable for play. Structure closure added a median 12.983 ms. These are dispatch measurements on the small fixture, not populated-frame benchmarks.

`owned-capture-reuse-timing.json` and `owned-capture-reuse-Player.log` separate snapshot, full native capture, membership, planning, final reread, verification and closure costs. Repeated native body checks remain substantial. The subsequent ordinary-tree and direct-fact verification optimization (`8fa00677`) reduced median advance time to 400.878 ms across 47 dispatches, with median native capture 108.586 ms and final reread 95.983 ms (`owned-body-verification-timing.json`). All 45 installed artifacts matched. This remains unsuitable for play.

An unchanged material layout can now reuse its canonical registry, damage and consumer instead of reconstructing them. Full native reads and final exact reread remain mandatory. Current history and GPU authority still produce a fresh handoff plan on every step; no handoff receipt or batch is reused. Ambient soil changes, initial growth progress and fractional water movement within the same material voxels do not change a retained projection. Captured body/yield/inventory changes, membership, static terrain/soil geometry, liquid voxel coverage or water classification force rebuilding. Remnant detachment is recalculated from current consequence history.

All 2,139 native managed tests pass in `owned-layout-reuse-verified-all.log`, including reused progressive damage, paid coordinator input dispatch, pending handoff save/retry, late native movement rejection, stock-change rebuild and liquid voxel boundaries. Live layout reuse on `7110f079` occurred on 47 of 49 automatic steps: median planning 24.069 ms, advance 356.870 ms, capture 111.448 ms and final reread 100.918 ms (`owned-layout-reuse-timing.json`). The saved tick-91 result and paused reload preserve the entire Wildfire snapshot and every inventory exactly (`owned-layout-reload91-parity.json`); both snapshot hashes are `9f0b600f4bf886204f11643650eb61f2599e08a28916dc22af906a0ec00a3857`.

Normal dispatch now captures native facts once and holds a final validation callback only within the guarded staging operation. That callback rereads environment, exact entity references, membership, body facts, inventory declarations, death/growth/remnant states and historical presence after planning. Publication and resource dispatch follow successful validation. Portable observation sources retain their full repeated-read adapter; complete save and restore paths retain their existing capture boundary. No native reference callback is retained in the reusable material layout. All 2,145 native managed tests pass in `owned-scoped-read-verified-all.log`, including actual native environment/membership changes after capture and dispatch rejection before publication or payment. Live timing of the consolidated observation is next. Further optimization must retain settled-world validation, exact inventory declarations (including disabled empty harvest stacks), material history and pending-handoff behavior.

## Other validation

- All 2,127 release-policy native managed tests pass in `owned-capture-reuse-all.log`. Coverage includes owned dispatch/save guards, paired native coordinator resources, lifecycle birth/replacement/deletion, deferred handoff, retired presentation and owned ash restoration. Scripted backends do not prove physical travel or rendering.
- All 256 Core tests and 11 licensed material-handoff shader cases passed for the paired protocol (`material-resource-{core-all,native-all,shader-focused-fixed}.log`). The actual compiled native Metal probe independently exercised water, clean ash collection, tainted washout, accepted fertilizer and full-surface rejection, each in one tick with exact reconstructed snapshots (`material-resource-gpu-ordered/`).
- `owned-visual-publication-gpu-current/` verifies actual native buffer publication, unchanged complete state, saved tick, duplicate/foreign publication rejection, subsequent GPU dispatch and cleanup. The original failed shader-marker and visual-provenance runs remain preserved in their evidence directories.

Remaining normal-runtime gates include bounded populated-map cadence, an active owned Warden incident with physical payment and reload, default initialization/migration, and the broader release checks in [TEST_PLAN.md](../TEST_PLAN.md).
