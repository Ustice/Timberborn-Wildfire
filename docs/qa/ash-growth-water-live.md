# Native ash growth and liquid washout

Verified on macOS in Timberborn experimental v1.1.2.4 on 2026-09-11. The installed development build was `3935508` plus the ash growth binding and settled native water-contact changes committed with this report. No launch arguments were passed to Timberborn. The release package remains a separate check.

## Changes

The native late singleton tick now runs the existing soil-ash growth adapter. Three clean ash units supply a 10% bonus to elapsed native growth; contaminated ash supplies no bonus. Loading grants no catch-up growth, and the Wildfire master setting gates the bonus.

Washout now observes actual liquid contact through `IThreadSafeWaterMap.CellIsUnderwater` after native parallel ticking has settled. Simulator wetness also represents irrigation and suppression, so it cannot establish flooding. This removes the former full persistence GPU readback from each washout observation. Contaminated ash removal is queued only after the water-taint adapter confirms every required handoff.

Two regression tests failed before the washout correction: irrigated non-water cells were classified as liquid, and unavailable native water taint left ash removal queued. Nine additional native-contract cases cover actual water contact, contamination validation, fresh recession reads, coordinate mapping, and unsafe thread/tick windows. The complete native suite passed: **1,919 tests** (`settled-washout-native.log`). No shader changed in this slice.

## Fixture and native result

Evidence is retained locally in `qa-evidence/ash-growth-2026-09-11/`. `QA-Growth-Soil457` copies the normally completed Warden settlement and changes only transport at three existing growing pines: clean ash 3 at `(42,0,3)`, contaminated ash 3 at `(43,0,3)`, and no ash at `(44,0,3)`. Native trees, growth, inventories, clock, and packed fire cells are unchanged. `QA-Growth-Liquid457` adds only clean ash 3 at `(32,13,2)`, an existing river cell with native water depth 0.2745502 and contamination 0. Fixture provenance records preserve these boundaries; this is not naturally deposited ash proof.

Normal native loading and ordinary speed-1 gameplay produced:

| Checkpoint | Fire tick | Native elapsed days | Clean pine growth gain | Tainted pine gain | No-ash pine gain |
| --- | ---: | ---: | ---: | ---: | ---: |
| Settled loaded → settled run | 457 → 470 | 0.0286458 | 0.002626062 | 0.002387165 | 0.002387172 |
| Master off, world running | 470 → 470 | 0.01692705 | 0.001410615 | 0.001410604 | 0.001410537 |
| Master restored | 470 → 477 | 0.0182292 | 0.001671124 | 0.001519084 | 0.001519144 |

These pines have a native 12-day growth duration. Each gain matches elapsed days / 12, multiplied by 1.1 only for the enabled clean-ash pine, within 0.000002. Both irrigated soil ash records remain intact. River ash alone washes away, with a native `clean_ash_washed=1` receipt and no settled-window failure.

`QA-Growth-Reload470` preserves every native Growable record, every inventory, and the entire Wildfire runtime snapshot from the preceding save exactly. During master-off gameplay the complete FIRE record remains frozen. Both settings changes used the native Wildfire checkbox; final settings are enabled with visual intensity 100%.

`compare-growth.py` reports **14 passing checks** and `compare-lifecycle.py` reports **16 passing checks**. The first disabled interval left the settings dialog open and advanced no time; it is retained as `QA-Growth-OffEnd470` and excluded from the positive proof. Earlier unbound and first-binding attempts are also retained: the former erased irrigated ash, while the latter retained ash but rejected water reads outside the settled native window. The final installation corrected both defects and matched all 45 deployed artifacts.

## Remaining boundaries

This proves native soil growth, clean-water washout, reload, and master-off behavior for the stated fixture. It does not prove a harvested-good-to-physical-fertilizer trip, naturally produced ash deposition, crop growth, or native contaminated-water/soil mutation. The contamination adapters were unavailable in this source slice. Subsequent [receipted native washout](native-ash-water-pairing.md) and [native soil source](native-ash-soil-source.md) have their own live proof; their results should not be attributed to this earlier fixture. Representative performance and clean release-package checks remain separate.
