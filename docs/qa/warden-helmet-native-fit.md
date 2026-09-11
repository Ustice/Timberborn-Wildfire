# Warden helmet native fit

The shipping helmet now uses uniform scale `0.5`, zero rotation, and position `(-0.25, -0.09222274273633957, -0.25)` beneath native `#Head`. This scales the [proved export-origin correction](warden-helmet-authored-origin.md) together with the mesh. Native macOS standing and walking comparisons demonstrated that the original unit-scale brim obscured the face. No additional height, forward/backward, or rotation correction was needed.

## Measurement and controlled comparison

On 2026-09-11, the normal native game loaded copied Iron Teeth saves with the existing mods enabled. `Khemruy` (`e11a2866-29f3-40f5-96e5-e0df32ff3097`) was returning empty at ticks 477–479. `Veakuajay` (`2507fdb2-6c48-46f4-9491-a5b59edbba3a`) was stationary in Applying at tick 84. Both BehaviorManagers owned WardenExecutor. Camera-only copies changed `Singletons.CameraService.CameraState`; their other parsed world data was verified equal to the source.

A temporary development probe measured actual native attachment meshes in `#Head` coordinates. The parent had unit world scale. Native FarmerHat width was 0.260229; PilotHelmet width was 0.223888; the Wildfire brim was 0.600001. Halving Wildfire's geometry produces a 0.300-unit brim, still wider than the native caps. The same paused standing pose reproduced the oversized fit when switched back to unit scale, and recovered when halved. Walking side/front and standing side/rear/front views confirmed face clearance, head-following tilt, and native materials. These observations do not derive animated head bounds from the undeformed native body mesh.

The probe and temporary candidate-file control were removed before final deployment. The installed clean assembly was decompiled to verify both probe classes were absent; the candidate file was deleted. Forty-five installed artifacts matched the build/source hashes. The clean blueprint then reproduced the corrected standing and walking fit through normal game loading, without prototype controls. Native actor selection highlighted the helmet together with the character. No helmet import failure or unavailable warning appeared.

## Native behavior and persistence

- Active Applying reload: one fitted helmet visible while paused, with private Water 1 unchanged.
- Empty Returning reload: one fitted helmet visible with private Water 0. Advancing the clean save completed that return and started a new response; a zero-duration Idle presentation frame was not captured between those jobs.
- Ordinary station pause interrupted Applying. The actor entered Returning with its private Water 1 retained, then ordinary WanderRootBehavior/WaitExecutor at tick 91. The idle camera copy reloaded without a visible helmet, still retaining exactly that Water 1.
- Twenty-eight save comparisons passed. Active application, idle retained-water, and empty-return reloads preserved actor ownership/phase, character position, employment, private equipment, every native inventory row, and the complete Wildfire snapshot. No helmet component was serialized.

This verifies macOS material import, measured fit in the observed standing/walking poses, native selection highlighting, active/idle reload visibility, empty-return visibility, and the observed workplace-interruption outcome. Dedicated stair animation, inside/level hiding, death/delete orphan checks, and ordinary carried-goods presentation remain separate acceptance cases. The helmet does not establish acceptance of additional sprayer, tank, hose, or coat assets.

## Reproduction and checks

Evidence is under `qa-evidence/warden-presentation-2026-09-11/`: `native-reference-measurements.log`, `fit-candidate-native.log`, camera fixture manifests, original/half-scale comparisons, `clean-applying-front.png`, `clean-applying-highlight.png`, `clean-empty-return.png`, `clean-idle-retained-water.png`, `fit-clean-parity.json`, and `fit-reload-checks.json`. Exact native saves are in the disposable `QA Generated Warden 2026-09-09` settlement.

The actual timbermesh/GLB regression failed against the unit-scale blueprint and passed after the fix. It verifies the measured scale and that all 4,958 shipping vertices retain the authored origin after native scale-then-position composition; leaving the old unscaled origin correction fails that invariant. All 70 script tests and 1,930 native tests passed, with no skips. The generated blueprint check passed. Temporary diagnostic source is retained only in ignored QA evidence.
