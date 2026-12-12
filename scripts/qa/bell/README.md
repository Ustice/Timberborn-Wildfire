# Staffed Fire Bell

On the development Mac, quit Timberborn and Unity and leave Steam running. Run each command separately. Accept the usual mod prompt. The test loads only its named disposable save and quits automatically.

- `bun scripts/qa/bell/play.ts observe` leaves the bell and workplace alone.
- `bun scripts/qa/bell/play.ts pause` pauses the flag as soon as the volunteer carries a full bucket toward the pine.

Both trials use the private, checksum-pinned [staffed settlement with one burning pine](../../../docs/qa/firebell-mobilization-live.md). They load the ordinary release assemblies with development QA disabled, the current source data, the development installation's Mac shader bundles and a separate observer assembly. Forest Watch and its experimental solver are absent. The observer selects the bell, records local screenshots, controls the clock and takes a native end save after 25 field revisions. It never selects a volunteer, route or target.

The launcher shares Forest Watch's exclusive lock, verified restoration and interrupted-run recovery command. The terminal prints the private trial folder under ignored artifacts. After restoring the mod, the launcher runs `python3 -B scripts/qa/bell/check.py TRIAL_FOLDER` to compare the recorded phases, resumed job, flag, pine and both tanks with the saves. This check is intentionally specific to the fixture and checkpoint. Missing a transient phase during sampling also fails the check. Inspect the trial locally before drawing conclusions. Keep all saves and logs private.
