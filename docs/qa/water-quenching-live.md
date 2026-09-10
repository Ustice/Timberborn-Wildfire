# Water quenching — September 10, 2026

Source `4217366`, local Release on macOS / Apple M2 Pro, Timberborn `1.1.2.4-52e959e-xsm`. The corrected shader lets the prepared Warden extinguish both cells of the test pine and keep it alive through the measured incident. A separate native drying/reload inconsistency still prevents recovery acceptance.

Follow-up: [native drought ownership](native-drought-ownership-live.md) records the correction and a same-build matched incident plus healthy before/after reload verification on `88318c7`.

## Cause and correction

The previous [containment comparison](warden-reactable-incident-live.md) stopped the partially depleted lower cell but failed to stop the fuller upper cell. In `StepCell`, the heat floor for an already-burning cell used the wet ignition threshold. Adding water therefore raised the minimum heat, which could evaporate that water and sustain combustion. The same wet threshold was used again after cooling.

The correction separates dry sustaining heat from moisture resistance. Water raises the heat required to burn without supplying that heat itself. Fuel locking, evaporation, surrounding heat exchange, native inventory consumption, and the one-Water / three-wetness-band dose remain unchanged.

An actual Unity regression places equivalent full and partially depleted pine cells in cold surroundings, with a dry burning control beyond their heat-exchange radius. Before the fix, the fully wetted full-fuel cell still burned at level **7**. Afterward, both wetted cells extinguish and preserve their fuel through ten ticks, while the dry control sustains fire. A separate strong-surrounding-heat case still overcomes the dose.

The focused red run had one failure and one passing control. After the fix, all **48 shader tests passed with licensed Unity execution, zero skips**, and all **228 Core tests passed**. Deployment rebuilt the native Release assembly and all shader bundles with zero build warnings/errors. Installed bundle parity was verified; `wildfire_compute_mac` SHA256 is `5da865f173b0e693aef6229133be9898efc1853f6d22aa6212783e3e649b1ed2`.

## Matched native containment

The controller loaded `QA-Containment-Prepared66` and `QA-Containment-Unprepared66`, preserving their enabled versus normally paused station states. Both initial captures have the exact same full Wildfire snapshot SHA256 `6f03ec614e745bb4f4db2d9cbf72674ba9cfdf92f9b2ddf511887a69651238c6`: two burning cells, each fuel 8 / heat 13 / water 0 / burning level 4, and an undamaged living pine. Both initially contain 310 Water across native inventories. No new ignition commands or repeated heat inputs were applied.

The Warden physically fetches Water, applies to lower cell 21027 at tick 77, returns and refills, applies to upper cell 26027 at 88, and completes its return at 93. At 110, there is no active sortie and no carried Warden Water. The native inventory total is 308, consistent with the two committed applications.

| Tick-110 result | Prepared | Station paused |
| --- | --- | --- |
| Pine alive | Yes | No; died at tick 81 |
| Accumulated damage | 4, last changed at 75 | 16, last changed at 95 |
| Lower / upper fuel | 4 / 8 | 0 / 0 |
| Lower / upper wetness | 2 / 2 | 0 / 0 |
| Burning cells | 0 | 0 |
| Native cutting yield | 2 Log | 0 Log |

This proves an immediate survival benefit from normal finite-water response to a QA-seeded fire. It does not establish natural ignition pacing, dense-forest containment, final faction balance, or long-term recovery.

## Reload finding and remaining work

Before reload, the surviving tree is visibly drying and the normal panel says **Dies in: 11.8 days**. Its native save contains `WateredNaturalResource.DyingProgress`. Reloading the tick-110 save preserves the entire Wildfire snapshot exactly (SHA256 `aac90e460100f4810e6ccd0a3d649b312cd0849eedc88a5a0fa36acab3545584`), damage 4, fuel 4 / 8, wetness 2 / 2, and 308 native inventory Water. The tree remains alive through tick 120, with two Log and no repeated application.

However, its drying progress disappears on reload and the native panel now says **Healthy**. This is a failed recovery/persistence consistency check, not a clean acceptance. The existing adapter calls private native `WateredNaturalResource.StartDryingOut` for a fire drying consequence. Native `Awake` subscribes to soil `DryObject` enter/exit events; the native death timer normally follows those transitions. The next fix must make post-fire recovery consistent without cancelling genuine drought mortality or relying on reload to repair state.

Prepared and control native saves completed, as did both reload checkpoints. The focused logs contain no exception or dispatch failure. Local `qa-evidence/water-quenching-2026-09-10/` retains shader fixtures/captures, test and deployment logs, old/new bundle hashes, native receipts and extracts, the final Player log, and native watering IL. Prepared-110 save SHA256: `3e7e4ffefe099311ca4c8a328a1138fb3ab195d4693ab7b220f9a03e0976c7af`; control-110: `e84ed38657abcc0cedc37ddd5aa40fad4e93864dbc7949da4166363ba7ad49dc`.

Timberborn was closed after verification and the controller lock released. The overall goal remains active; publication and the older paused automation were untouched.
