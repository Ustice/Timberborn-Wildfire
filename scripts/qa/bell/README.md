# Staffed Fire Bell

On the development Mac, quit Timberborn and Unity and leave Steam running. Run each command separately. Accept the usual mod prompt. The test loads only its named disposable save and quits automatically.

- `bun scripts/qa/bell/play.ts observe` leaves the bell and workplace alone.
- `bun scripts/qa/bell/play.ts pause` pauses the flag as soon as the volunteer carries a full bucket toward the pine.
- `bun scripts/qa/bell/play.ts steady` runs the pause case with the next weather roll postponed to day four. The launcher verifies every uncompressed save entry against the original with that one edit.
- `bun scripts/qa/bell/play.ts resume QA-Wildfire-…` takes the completed pause or steady trial ID printed by the launcher. It restarts from a copy of the loaded return and compares with the uninterrupted finish.

The trials use the private, checksum-pinned [staffed settlement with one burning pine](../../../docs/qa/firebell-mobilization-live.md). They load the ordinary release assemblies with development QA disabled, the current source data, the development installation's Mac shader bundles and a separate observer assembly. Forest Watch and its experimental solver are absent. The observer selects the bell, records local screenshots, controls the clock and takes a native end save after 25 field revisions. It never selects a volunteer, route or target.

The launcher shares Forest Watch's exclusive lock, verified restoration and interrupted-run recovery command. The terminal prints the private trial folder under ignored artifacts. After restoring the mod, the launcher runs `python3 -B scripts/qa/bell/check.py TRIAL_FOLDER` to compare the recorded phases, resumed job, flag, pine and both tanks with the saves. This check is intentionally specific to the fixture and checkpoint. Missing a transient phase during sampling also fails the check. Inspect the trial locally before drawing conclusions. Keep all saves and logs private.

## Reload comparison on Timberborn 1.1.2.9

The controller paused the flag on the way to the fire. At fire tick 846 the native save held one Water in the original volunteer’s equipment, a return order for the medium tank and no delivery order. The control continued to tick 866. A fresh game process loaded the exact checkpoint and ran the remaining 20 fire steps. On reload the worker released the saved route, kept the bucket through a needs break and took a new route to the same tank. In each case the small tank stayed at 18 and the medium tank went from 279 to 280. The intake kept its identity and credit. The worker had no bucket or return order left at the end.

With normal weather the two final wind vectors differed. Four packed fire cells and ten transport cells differed. With the next wind change postponed past the trial, all 115,000 cells in each field matched. The check requires exact field equality in steady mode. Under normal weather it reports differences and checks the worker, inventory, fire outcome and intake independently. This comparison aligns fire steps. The host clock and other beaver jobs can advance differently across runs.

To audit a completed restart locally use `python3 -B scripts/qa/bell/check.py RESTART_FOLDER CONTROL_FOLDER`. Use the paired folders from the launcher. A restart may complete recovery without an observable needs break.

## Inspect volunteer equipment

Prefix each command above with `WILDFIRE_GEAR_REVIEW=1` to follow the volunteer
with a close camera. The observer leaves the beaver unselected, samples the
native pail and water renderers in sustained phases, checks their bounds and
saves local frames. The checker requires an empty outbound bucket, a full
approach and an empty return in the ordinary case. Pausing the flag requires
a full return, including after restart. All runs require the hidden idle state.
Brief phases can pass between samples. Inspect the frames separately for hand
contact and clipping. This mode checks the existing single carrier, with no
bucket passing or animated pour.
