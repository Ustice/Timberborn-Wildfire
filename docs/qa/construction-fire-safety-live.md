# Native construction waits for danger — September 10, 2026

Source and installed build `8b18d3f`, Timberborn `1.1.2.4-52e959e-xsm`, macOS / Apple M2 Pro. All 45 installed files match; all 1,899 native tests pass. Shader bundles are unchanged.

The failing control used a copied `QA-Batch-Converted80` save with exactly six additional logs in the Grill's construction inventory: all 25 required logs were available while its cell was burning. On `6e7a194`, native builders finished the 75% site and reassigned a worker by captured tick 101, although the source still had burning level 3 and heat 4. A burning status icon did not prevent construction.

`FireConstructionSite` now participates in native `ConstructionSite.IsOn` validation and owns a separate native blocker. Flames or heat of at least five anywhere in the occupied footprint prevent work. Unfinished sites wait while restored fields are unavailable. The flag is derived rather than saved; releasing fire's token cannot clear player pause or another native blocker.

The identical copied fixture on `8b18d3f` passed these live checks:

- At tick 80 the UI shows 75%, 25/25 logs, and **Construction waits for fire to cool**.
- At captured tick 102, flames remain and construction is still exactly 1.5 hours / 75%. Construction and production stocks remain unchanged.
- Reload at tick 102 preserves every entity and the full fire/transport payload exactly. The construction warning is restored.
- Applying native player pause during the incident, then advancing to tick 140, leaves the site paused at 75% even after every heated and burning cell clears. The fire warning disappears; native **Paused** remains.
- Releasing player pause allows normal builders to finish the same entity by captured tick 181, retaining all 25 construction logs.
- The explicit accelerated natural-ignition preset starts a later incident in another occupied cell. At captured tick 201, a new unfinished replacement has the fire blocker and preserves the paid production-batch flag. Default tuning is immediately restored.

`compare-danger.py` passes 15 comparisons. The native log contains no exceptions or runtime-dispatch/mobilization failures. Evidence, screenshots, receipts and save hashes are under ignored `qa-evidence/workshop-repair-preservation/`; saves are `QA-Danger-*` in the copied Folktails QA settlement. Filename target ticks can differ from captured ticks because the native pause request may take another frame; the serialized tick is authoritative.

This is live proof of construction blocking, reload recovery, player-pause independence, cooling release and newly created-site registration. It does not prove default ignition pacing, disable/re-enable behavior, representative-map performance, or complete material lineage across repeated reconstruction.
