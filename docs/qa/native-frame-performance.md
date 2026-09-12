# Native game frame intervals

Source `d26dcc55` was freshly deployed with release-policy command access; all 45 installed artifacts matched. Timberborn launched normally. Native play, pause, load and settings controls drove the runs. Settings showed 1920×1080, 100% resolution scale, VSync on and Wildfire visual intensity 100%.

`qa-frame-profile start 45` captures complete main-thread Update-to-Update wall intervals after discarding the starting partial frame. Collection stops automatically at the requested duration. It retains hitches, reports nearest-rank percentiles, and sorts only after capture on requested readback. These intervals include native game work, rendering waits and Wildfire work; they are not isolated GPU timings. No screenshots, video recording, compilation or game-control actions occurred during the samples.

The three disposable saves share the 100×50×23 map and camera. Quiet clears only heat/burning from the earlier forest seed. Fire starts from the existing 165-burning-cell incident; aftermath has no remaining heat or flames. The saved camera faces the colony and forest edge, with much of the incident outside the view, so this is not a close-up fire-rendering stress test. This small colony has 13 beavers; it does not represent a populated large map.

| State, speed one | Samples | Median ms | p95 ms | p99 ms | Worst ms | Frames over 50 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Quiet, enabled | 2,484 | 16.667 | 17.261 | 98.761 | 171.687 | 47 |
| Active incident, enabled | 2,415 | 16.672 | 17.292 | 106.643 | 201.161 | 48 |
| Cooled aftermath, enabled | 2,465 | 16.671 | 17.392 | 92.996 | 217.206 | 47 |
| Same aftermath, master disabled | 2,687 | 16.668 | 16.838 | 17.512 | 135.726 | 3 |

Each sample spans approximately 45 seconds. Quiet and cooled readbacks had zero fire deltas; active-incident readbacks had 479 then 60 deltas. Master-disable retained fire tick 459 while the native game continued. Re-enabling restored the original setting after the control.

The regular enabled hitch is a confirmed performance problem, despite the near-60-FPS median. Native dispatch/readback log medians across the first two runs were only 8.375/7.862 ms, excluding preparation and followups. Further phase instrumentation is needed to locate the surrounding cost before attributing it to the shader.

Evidence: `qa-evidence/owned-native-staging-2026-09-11/frame-profile-baseline.json`, `frame-profile-fixtures.json`, `frame-profile-parity.json`, `frame-first-two-player.log` and the `frame-{quiet,fire,aftermath,disabled}-*` command records. The bounded capture has six regression tests for interval boundaries, hitches, quantiles, stopping, capacity exhaustion and invalid durations; all 2,094 native tests and 70 script tests passed.
