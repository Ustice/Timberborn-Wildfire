# Iron Teeth Warden

Run one command at a time on the development Mac with Steam running and
Timberborn and the Unity editor closed. Accept the normal mod prompt.

- `bun scripts/qa/warden/play.ts observe` resumes a Warden carrying one charge.
- `bun scripts/qa/warden/play.ts pause` pauses the station before unpausing time.

The launcher checks the private applying save by SHA-256, copies it under
a disposable name, and uses the same lock and verified restoration as the
[Fire Bell](../bell/README.md). It loads the release assembly with development
QA disabled and a separate observer. Screenshots, logs and saves stay local.
Recheck an existing run with `python3 -B scripts/qa/warden/check.py TRIAL_FOLDER`.

The December 12 Mac trials started on step 84 with a loaded Warden and 20
units at the station. The observer checked all four worn pieces and the tank
bounds before resuming. It then checked the gear on return. At step 91 the
ordinary run showed a wet, extinguished pine and a Warden headed out again
with one unit, leaving 19 in the station. Pausing the workplace left the
pine burning and 20 in the station. The Warden retained the charge even
though all gear disappeared at idle.

The native backpack socket pitches with each stride. The three pack parts
share a corrected mount and the hose and wand are stowed alongside the tank.
Deployment, spray aim, hand contact and clearance on every gait remain open.
The worker can face across the line of fire on reload, so aim must use the
committed target position.
