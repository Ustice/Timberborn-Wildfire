# Native callbacks and save safety

This table records the findings at `460a0cf` and after save exclusion at `6953d3e`. Read the [later results](#later-results) for the current paths. Each original test covered a different boundary between the simulator and the game.

| Path under review | Verified native/source behavior | Finding at the time |
| --- | --- | --- |
| `Ash/TimberbornAshWorldEffects.cs`: TimberbornSoilContaminationPoisoningApi reflects `SoilContaminationService.UpdateContamination(Vector3Int,float)` | That method calls `TerrainMaterialMap.SetSoilContamination`. The queue consumer chain `ProcessContaminationTextureChanges → UpdateContaminationTexture` edits PixelData, changed-layer sets and a settling queue; `ApplyContaminationTextureChanges` uploads/copies textures. None of that chain calls contamination authority. `Contamination(int)` reads `_threadSafeContaminationLevels`. Native `SetContaminationLevel` separately enters/exits ContaminatedObject, calls the rendering update, then writes the authoritative array. | Historical false-success hook removed in `e63faad`; The replacement at that checkpoint reported Unavailable with zero applied cells. Native capability RED and render-chain IL are verified; full original render execution requires Unity. The native soil source was still pending; see [soil authority QA](tainted-ash-soil-authority.md). |
| `Ash/TimberbornGrowableAshGrowthAdapter.cs`: `Growable.IncreaseGrowthProgress` | Native method calls `TimeTrigger.FastForwardProgress`: Pause, subtract from `_delayLeftInDays`, possibly Finish, then possibly Resume. Mutation can precede callbacks. Ash field growth is called through field application/synchronization and day-decay followup. | A throwing completion callback may leave progressed native growth while the outer legacy followup catches and continues. Prove at the native growth boundary, classify preflight/unsupported separately, and use the existing failure authority for an uncertain mutation. Do not classify every later summary-log failure as incomplete growth. |
| `Beavers/TimberbornBeaverFieldBehavior.cs`: smoke apply/recovery | Status changes precede speed application. Native Worker speed setter writes `_workingSpeedMultiplier` before `CharacterAnimator.SetFloat`. Dispatcher records behavior history only after actuator return; recovery deactivates status before restoring speed. | A later callback can fail after native mutation but before matching history or remaining actors complete. Regression and classification belong at apply/recover, not a blanket runtime catch. Missing Worker is an intentional no-op; fire-heat actuation explicitly returns Unsupported. |
| `Ash/TimberbornAshWorldEffects.cs`: water washout | Removal callbacks queue GPU inputs before tainted washouts call the water adapter. Runtime binds `UnavailableTimberbornAshWaterTaintAdapter`, which throws. | The original implementation could not apply contamination to native water. Distinguish unavailable capability from partial queued-input work; poisoning every caught exception would reject routine tainted washout. Review capability admission/order before claiming a conserved ash-to-water effect. |
| [Gatherer Flag survey](../../src/Wildfire.Timberborn/Ash/TimberbornGathererPostFertileAshCollectionAdapter.cs) | The player package checks proximity on diagnostic requests. Per-step traces retain the sample taken during dispatch. The survey returns zero goods and no collected cells. | Only the resource scheduler and worker executor handle real cargo. A survey failure does not indicate an uncertain goods transfer. |

The initial review found that the runtime could catch an exception after a partial native mutation. Save exclusion alone cannot detect a failure swallowed inside a callback. The follow-up work tested the native mutation and its history together.

Native SHA-256 evidence:

```
Timberborn.Growing.dll 85e1eff96b241e4996b2bb63ac10cb1bdbe209711e75dcffc87bcbfeaf5253f0
Timberborn.TimeSystem.dll e4d1f60b5a4bca37927659b28412f6fcd9b1ef02f85a6329c2a84bd8d2a4d20e
Timberborn.SoilContaminationSystem.dll dca062222ef4b6334faddd79aa5cc94528e98cf9df1ed86c5781f08837bda97c
Timberborn.TerrainSystemRendering.dll 14f756b26038146b3b410f1985ef01222fc73eeb633da1f5ba7339fc609b6922
Timberborn.WorkSystem.dll e1b32c9b6c2c97223c9e3ca1d95c60e72f2afe7aa276175f5819b810fc69ca7e
```

Focused/full IL artifacts remain in `/tmp/wildfire-dispatch-save-exclusion-review/`: `soil-il.txt`, `soil-authority-il.txt`, `soil-map-il.txt`, `soil-service-all-il.txt`, `terrain-material-map-all-il.txt`, `growable-il.txt`, `time-trigger-il.txt`, `worker-il.txt`. The durable behavioral call chains above preserve the finding if scratch artifacts disappear; no live readback or callback-failure execution is claimed by that inspection.

## Later results

The [smoke delivery tests](smoke-native-delivery.md) cover partial status changes and recovery. The runtime blocks saves if delivery fails before the affected actor's history is complete.

The [growth correction](ash-native-elapsed-growth.md) removed plant mutation from restore, synchronization and decay. The [bound late tick](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/ash-growth-water-live.md) applies a bonus based on elapsed native growth. The [original soil hook](original-soil-hook-native-counterexample.md) changed only rendering. The [replacement source](native-ash-soil-source.md) enters the game's soil contamination tasks.

[Native washout](native-ash-water-pairing.md) uses the simulator's receipt to determine the water change. In the [two-pool settlement replay](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-20--ash-runoff-above-an-underground-river), loading between doses preserved the order of removal and prevented a second warning.
