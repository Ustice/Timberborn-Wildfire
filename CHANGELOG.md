# Changelog

All notable player-facing and release-facing Wildfire changes should be recorded here.

Wildfire uses Timberborn-style four-part versions in `manifest.json`. Manual playtests use the bare version as the GitHub tag. Automated release tags add a leading `v`.

## [Unreleased]

- The burn review warns when a target is within range but nobody is on watch. Warden stations also show when their assigned worker is off duty.
- In Heat view, choose **Dead plants** or **Workshops** to find the next visible source of sparks. The selection panel explains how to prevent ignition.
- Select **Fire** in Heat view to find the strongest visible flame. If the cutaway hides every flame, the legend shows the lowest burning level. Use **Heat** to check for lingering hot spots.
- Lowering the cutaway hides flames, smoke and steam from the hidden levels. Raising it reveals the current fire, even while paused.
- Saplings gain fuel at higher levels as they grow. A young pine can carry a ground fire before it can spread fire through the canopy.
- Placing or selecting a Heat Sensor or Air Quality Sensor highlights the surfaces in its range.
- The Folktails Fire Bell now explains when the keeper is off duty, still on the way, or unassigned. It also flags a blocked entrance.

## [0.1.0.1] - 2026-12-15

### Mac playtest

- Watch fire spread across vegetation and buildings. Inspect heat, smoke and contamination, then plan an isolated burn.
- Staff a Folktails Fire Bell and choose which workplaces may send volunteers. Clean shores take priority. The optional tank backup leaves at least half a tank of unreserved water after each pickup.
- Supply Iron Teeth Warden stations with water and optional firefighting foam.
- Gather fertile ash, fertilize crops and repair damage after a fire.

This prerelease targets Timberborn Experimental on macOS. Start a new settlement or use a separate copy. Keep original saves untouched.

## [0.1.0.0] - Unreleased

### Added

- Initial release package discipline for the Timberborn Wildfire mod.
- Release packaging validates the manifest version, package ZIP version, and changelog entry before reporting a package ready for handoff.
