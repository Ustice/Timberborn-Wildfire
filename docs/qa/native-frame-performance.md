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

## Exposure readback batching

Phase instrumentation at `2bcef05d` measured quiet medians of 7.679 ms dispatch, 8.544 ms ash synchronization and 61.472 ms beaver exposure/behavior. The visual-field reader issued separate synchronous visual and transport reads for every requested cell. `1efe33ae` reads their enclosing range once per buffer and returns the original requested cells in their original order, including duplicates. It keeps no cross-call cache. This trades additional contiguous bytes for a maximum of two readback calls; widely dispersed samples can cover much of a large map, which remains a scale boundary.

Two behavioral regression tests cover every returned channel, ordering, duplicates, fresh next-call values, empty requests and missing transport. The 16-byte visual payload matches the shader float4. The full native run passed 2,095 tests with one source-location assertion failing after the file split; that assertion was updated to the moved reader and passed separately, totaling 2,096 distinct passing tests.

The same release-policy quiet fixture at `1efe33ae`, with 45 matching artifacts, produced 2,673 frames over 45.001 seconds: median 16.661 ms, p95 17.680 ms, p99 37.146 ms, worst 110.582 ms, and one frame over 50 ms. Beaver processing median fell to 1.968 ms. No exposure or runtime exceptions were logged. Evidence: `batch-exposure-*`, `batch-quiet-*`, `frame-phase-summary.json`.

The active-fire rerun is deliberately retained as a failed broader comparison: p99 214.923 ms and 120 frames over 50 ms. Its incident matched early dispatch counts but later developed much more smoke; native wind changes during playback, so the two evolving incidents are not identical fixed inputs. Exposure processing remained around 1–2 ms, while GPU readback waits reached hundreds of milliseconds. No new ignition or exposure-delivery failure explained the divergence. This does not support claiming the batching fix solved active-fire rendering.

Native UI save `QA-Frame-SmokeHeavy262` preserves that case: tick 262, 24 burning cells and 18,504 smoke cells. SHA-256 `0bf6b686e90b91e766ffe2b8d5415488c4b56b42fc5585738f93071d0e65679b`. With simulation paused and menus closed, a 10-second capture measured median 166.672 ms and p99 183.678 ms. This reproduces the render cost without any simulation step. The native intensity slider changed its stored value to 25%, but source inspection found that active indirect materials only received intensity at construction; its equally slow capture is not evidence that a working 25% renderer has the same cost. The setting was restored to 100% before quitting. `smoke-heavy-fixture.json`, `smoke-paused-*` and `batch-fire-player.log` retain this evidence.

## Fixed dense-smoke rendering comparison

The same paused tick-262 save, original camera and 100% visual intensity isolate rendering from changing wind and simulation inputs. Each build was freshly deployed with release-policy access and 45-file parity.

| Rendering change | Source | Samples | Mean ms | Median ms | p99 ms | Worst ms |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Original procedural noise | `1efe33ae` | 60 | 167.500 | 166.672 | 183.678 | 183.678 |
| Hardware-sampled noise | `b1e0bd44` | 119 | 84.172 | 83.339 | 100.088 | 100.105 |
| Dense 2×2×2 grouping | `31874354` | 187 | 53.565 | 50.032 | 66.734 | 66.913 |

Hardware sampling retains smooth three-octave value noise using one immutable R8 texture. Dense grouping combines only full eight-cell smoke blocks; sparse edges, fading cells and incomplete map-edge blocks retain individual entries. The licensed Unity GPU check passed six cases, including exact preservation of the input fields. This modifies presentation only. The scene remained almost completely obscured and below a useful frame rate after both improvements, so these measurements do not close the rendering problem.

`b1e0bd44` also applies visual intensity to already-created cloud, flame and ash materials. Native settings changes produced renderer readbacks at `scale=0.25` and `scale=1.00`; the setting was restored to 100%. The dense scene remained obscured even at the minimum. Evidence: `cloud-noise-*`, `dense-smoke-*` and `cloud-noise-slider-player.log`.

The subsequent cloud-image prototype has four actual GPU blending checks for empty, thin, dense and reduced-intensity images. The first check caught a missing `_MainTex` property; after correction all four passed. Its first native integration used `Camera.AddCommandBuffer`, which Timberborn's scriptable render pipeline explicitly ignores. The resulting absent clouds are a failed native check, not a performance result. `cloud-composite-first-failure.log` and `cloud-composite-wrong-pipeline-player.log` preserve both failures. The pipeline callback correction requires further native verification.
