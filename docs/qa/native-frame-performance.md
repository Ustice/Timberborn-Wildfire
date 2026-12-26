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

The subsequent cloud-image prototype has four actual GPU blending checks for empty, thin, dense and reduced-intensity images. The first check caught a missing `_MainTex` property; after correction all four passed. Its first native integration used `Camera.AddCommandBuffer`, which Timberborn's scriptable render pipeline explicitly ignores. The resulting absent clouds are a failed native check, not a performance result. `cloud-composite-first-failure.log` and `cloud-composite-wrong-pipeline-player.log` preserve both failures. An end-camera callback rendered clouds but also covered the HUD; that intermediate integration was replaced.

`f04ea761` enqueues one native URP render-graph pass after scene transparency and before postprocessing/UI. It renders clouds into a 960×540 image at the current 1920×1080 resolution, checks native scene depth, then composites premultiplied color with a 0.78 accumulated-opacity ceiling at default intensity. The graph owns temporary texture lifetime; unloading unsubscribes the enqueue callback. Flames remain directly rendered. This is a presentation approximation, not a reduction of smoke exposure or transport.

The same paused smoke fixture produced 503 frames over 10.014 seconds: mean **19.909 ms**, median **16.669 ms**, p95 **34.599 ms**, p99 **35.119 ms**, worst **36.027 ms**, and zero frames over 50 ms. Native screenshots show clouds, visible colony detail, and an unobscured HUD. Setting intensity to 25% visibly restores a clearer view, with the renderer logging the change; 100% was restored afterward. This is approximately 50 FPS on average, compared with 6 FPS in the original fixed-scene sample. It is not a claim of steady 60 FPS or active-fire/large-map performance.

Native saves `QA-CloudGraphPaused262` and `QA-CloudGraphUnchanged262` preserve the entire FIRE record, native WaterMapNew, and every native entity exactly while rendering continued. The latter SHA-256 is `87aee2e92d4285a288bafabea65ba13bd64b71ffeb1de97bd8e577d04150896a`. Comparing the first save directly with the original fixture exposed 12 initial material-reconciliation changes; heat, wetness, and the complete transport buffer were unchanged. Those initial differences are retained rather than represented as exact initial FIRE equality. Evidence: `cloud-graph-*`, including both the original failed comparison and the subsequent bounded rendering proof. The 22 focused native rendering tests pass; cloud GPU checks passed six compaction and four blending cases.

## Populated colony

`QA-Frame-Populated235` is a byte-identical disposable copy of `QA-Performance-OnDemandFinal61` in Federation of Beavers. It contains 7,088 entities and 235 beaver entities; native UI reports 233 living beavers. The saved fire grid is 192×192×23 (847,872 cells), with zero heat and burning at tick 61. SHA-256 `10f05a6c38e834a22db51a1564a81bd3f0d85c34824057e401c712d0e57ae422`. The original settlement camera, 1920×1080/100% resolution, VSync and 100% visual intensity were retained.

| Normal speed, 45 seconds | Samples | Mean ms | Median ms | p95 ms | p99 ms | Worst ms | Over 50 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Wildfire enabled | 2,249 | 20.010 | 16.663 | 20.445 | 190.514 | 440.608 | 46 |
| Wildfire disabled | 2,700 | 16.667 | 16.664 | 16.872 | 18.487 | 18.689 | 0 |

Enabled readbacks bracket ticks 116–191 with zero deltas. Disabled readbacks retain tick 208 while native gameplay continues. Wildfire was re-enabled before quitting. No screenshot, build or UI action occurred during either bounded capture. This is a sequential enabled/disabled control, not an identical-tick replay of native colony activity.

Across 132 enabled steps after loading the larger map, preparation median was 100.479 ms, dispatch 31.242 ms, ash synchronization 24.101 ms, beaver processing 4.424 ms and completed callbacks 3.540 ms. Several isolated phases exceeded 245 ms. These establish a remaining populated-map hitch; they do not justify assigning all preparation time to a particular callback yet. Evidence: `populated-frame-fixture.json`, `populated-phase-summary.json`, `populated-*-status.log`, `populated-*-qa-frame-profile.log`, and the retained complete Player logs.


## Scoped native membership refresh

Preparation instrumentation isolated native membership collection: 34 refreshes over 69 fire steps had a median 105.322 ms, while vacated-tree retirement and ignition callbacks were negligible. Retaining already validated cost/capacity accounting (`8c15a803`) left median collection costs of 60.802 ms for bodies and 15.071 ms for plants, plus 12.643 ms reconciliation. Its 45-second populated capture still had p99 162.691 ms and 46 frames over 50 ms.

`214bbda7` retains changed native entity identities until the next fire step and observes only those entities. Absent entities retire only their explicit target keys. Other owners retain their original accounting, damage and applied-event history. Every affected observation validates before publication; failed batches remain pending. Initial world loading still performs a full collection. All 2,099 native tests passed, including partial membership deletion, unrelated state retention and invalid-observation atomicity.

Across 75 native batches, the median changed-entity count was one (maximum four). Median body/plant collection fell to 0.060/0.028 ms, and reconciliation to 0.042 ms. The clean 45-second normal-speed capture produced 2,482 frames: mean 18.137 ms, median 16.669 ms, p95 19.563 ms, p99 81.053 ms, worst 287.720 ms, 46 frames over 50 ms and three over 100 ms. No screenshots, builds, game controls or status commands occurred during this clean capture. An earlier preliminary capture included a status read and is retained separately. The regular hitch remains; this is not performance acceptance.

Native save `QA-MembershipScoped` contains 6,020 recorded damage owners and no orphan entity identities. Reload preserved all 6,020 records and admitted one additional newly planted wheat entity, absent from the original fixture and saved after the last fire step. WaterMapNew was exact; native reload changed some presentation/navigation state and tiny plant-dying timer values, so whole-entity equality is explicitly false. `QA-MembershipScopedReloaded` SHA-256 is `779dbacf25592bfc8e4e85e1442326ba75cfa68ced97839d8324f02481fe3312`. Evidence: `membership-scoped-*`, `membership-retention-*`, and `input-phase-*` under the same ignored QA evidence directory.


## Ash read-model scan and active-fire followup

`4895c071` replaces the full transport-field LINQ projection with an indexed scan that skips empty packed words before decoding. The authoritative unpacker, ash quality/strength/source rules, retained creation/decay dates and removal behavior remain unchanged. Readback and CPU-model timings are reported separately. All 2,099 native tests passed; the installed release-policy build matched 45 staged artifacts.

The populated fixture produced 2,537 frames over 45.000 seconds: mean 17.738 ms, median 16.663 ms, p95 19.095 ms, p99 61.187 ms, worst 281.039 ms, 47 frames over 50 ms and two over 100 ms. Across 89 native steps, median ash readback was 0.850 ms and CPU-model processing 4.344 ms (total ash synchronization 5.246 ms). Preparation was 0.174 ms and dispatch 29.544 ms. Large isolated synchronous read waits remain, so neither this change nor the improved percentile establishes hitch-free playback.

The existing `QA-Native-AshSoilReleaseReloaded` save then loaded normally. Cell 20337 retained packed transport 30208: ash three, contamination seven, source false, with read-model strength three and Tainted quality both at saved tick 1175 and after ordinary simulation reached 1201. Evidence: `ash-scan-*`, including separate clean frame capture, phase summary, native logs and tainted-cell command readbacks.

The original active-fire fixture subsequently ran at normal speed with its original camera (much of the incident lies outside the view). Status brackets ticks 138–206: deltas 708 to 98 and actual smoke cells 4,339 to 177. Its clean 45-second capture produced 2,597 frames, mean 17.328 ms, median 16.647 ms, p95 17.799 ms, p99 43.943 ms, worst 351.012 ms, ten frames over 50 ms and one over 100 ms. Native wind makes this evolving incident different from earlier reruns; it is current execution evidence, not an identical-workload rendering comparison. Evidence: `current-active-*`.


The subsequent aftermath capture began at tick 333 with zero deltas and smoke. It produced 2,680 frames over 45 seconds: mean 16.791 ms, p99 35.624 ms, worst 287.663 ms and one frame over 50 ms. The later tick-418 status still had zero smoke but 19 cell deltas; this was continued native aftermath activity, not a frozen no-change replay.

Finally, `QA-Frame-SmokeHeavy262` loaded with its original dense smoke, visibly rendered through an unobscured HUD. With native simulation running, status brackets ticks 274–343, smoke cells 14,886 to zero and deltas 584 to zero. Its 45-second capture produced 2,584 frames: mean 17.415 ms, p99 42.524 ms, worst 272.083 ms, 16 frames over 50 ms and one over 100 ms. Smoke dispersed during this sample; it does not replace the fixed paused-scene rendering comparison. Native before/after images show the dense cloud and the later ash. Evidence: `current-aftermath-*` and `current-dense-*`. The repeated isolated stalls remain under investigation.


## Collection correlation

`bc42be64` adds completed-GC correlation to the bounded recorder, using the runtime's highest reported generation (zero in native Mono). The first partial frame and earlier collections are excluded. Collections completing in an interval are counted with that interval; this is correlation, not a measurement of GC-only duration. Seven recorder tests and the full 2,100-test native suite passed.

The same populated fixture's clean 45-second run recorded 2,531 frames, p99 62.554 ms and worst 290.245 ms. Two collections completed in two frames. The worst frame with a collection was 290.245 ms; the worst without one was 69.048 ms. Both frames above 100 ms coincided with collections. The sampler's large temporary range arrays are the next allocation target. Evidence: `frame-gc-*`.


## Temporary readback storage

`1fb70d0b` rents the visual and transport scratch ranges from ArrayPool, passes the exact requested range length to Unity, and returns them in `finally`. Every read still overwrites the full requested range; only newly created immutable sample values escape. The large-range test exercises repeated 262,144-cell reads with less than 128 KiB allocated after warmup, where one fresh scratch pair would exceed five MiB. Existing ordering, duplicate, fresh-value and missing-transport tests pass; the full native suite passed 2,101 tests.

Its populated 45-second capture recorded one completed collection, compared with two in the preceding capture. The collection frame still took 284.970 ms; worst without a collection was 71.082 ms, p99 64.499 ms. This reduces temporary allocation but does not prove removal of the stall.

`56ded470` additionally pools only the uint conversion scratch for packed-cell reads, preserving independent ushort snapshots and exact low-16-bit values. All 2,102 native tests passed. Its initial 45-second native capture had p99 63.927 ms and one collection coinciding with a 453.266 ms stall. A subsequent warmed 90-second capture had p99 64.074 ms, two collections and worst 276.057 ms. Seven frames exceeded 100 ms; the worst without a completed collection was 211.258 ms. GC is therefore not the sole remaining cause. These allocation reductions are retained for their tested behavior and reduced transient storage, not reported as hitch elimination. Evidence: `pooled-exposure-*` and `pooled-cells-*`; each installation matched all 45 staged artifacts. Further native performance work remains before release acceptance.

## December 15 · Cost of synchronizing ash after a fire

The earlier read model copied the ash dictionary and visited every transport cell at every step. In 3a1e3511, consecutive completed rests with the same simulator identity revisit only existing deposits. A changed or unavailable identity requires a full scan. Both paths reuse a list that grows with the peak deposit count. A restore or clear discards the identity. The planner now also rejects a rest identity from a different backend.

Measured the extracted Mac player assemblies on .NET 10 arm64 with a 256 × 256 × 33 array. Each deposit held two units, alternating between fertile and tainted, spaced 503 indices apart. Each result is the median per call over seven batches of 100 synchronizations after 100 warmups. Allocation counts cover the calling thread. The rest case reuses a validated identity.

| Deposits | a07b3cd0 full scan | 3a1e3511 full scan | 3a1e3511 repeated rest | Bytes per call before → after |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 0.995 ms | 0.825 ms | <0.001 ms | 232 → 0 |
| 41 | 0.961 ms | 0.629 ms | 0.001 ms | 3,360 → 0 |
| 4,096 | 1.235 ms | 0.760 ms | 0.085 ms | 273,106 → 0 |

A separate 1,000-step comparison on changing fields produced identical summaries, ordered entries and decay requests across the two packages, including clears and restores. The coordinator test checks the sparse path against a full scan through rest, decay, restore, clearance and washout. All 524 Core and 2,698 native assembly tests passed.

For context, the older city166 recording had 496 completed rests with adjacent settled ash reads in 711 steps. The warden166 recording had 288 in 461. The old model took a median 0.367 ms and 0.350 ms on those rests respectively. This limits how much of the observed stutter this change could explain.

These numbers isolate the model update. Unity frame times and the frequency of consecutive rests in a working settlement still need live measurement. The new Mac ZIP extracted to 84 matching files. Its Gatherer Flag and save checks are pending.

### December 15 · Idle resource polling

Every adult has an ash gatherer, fertilizer carrier, Fire Bell volunteer and Warden executor. Checking for work allocated an array per pass and closures for each idle adult. The coordinator now keeps a stable list for the duration of a pass, refreshes it after membership changes and creates receipt callbacks only after a worker has a job ready. A registration change inside a collection callback becomes visible on the next pass.

For each extracted Mac build, one measurement paired a natural water collection pass with a resource tick. The harness used all four real executor types for each of 1,000 idle adults, the local game assemblies and a simulator stub. Each row gives the median of three 500-pair runs after warmup, with thread allocation per pair. The .NET 10 run used Apple silicon with tiered compilation disabled. Standalone Mono 6.12 ran as x64 on the same Mac.

| Runtime | 0a9fe39c time | 70ecd985 time | Bytes before | Bytes after | New, zero adults |
| --- | ---: | ---: | ---: | ---: | ---: |
| .NET 10 | 93.85 µs | 22.37 µs | 320,400 | 216 | 216 |
| Mono 6.12 | 171.60 µs | 42.59 µs | 329,240 | 344 | 344 |

The [allocation regression](../../tests/Wildfire.Timberborn.Tests/NativeWaterResponderDispatchTests.cs) failed on the previous player build with 1,319,424 bytes for 32 passes at 128 adults. The empty case used 4,352 bytes. The new player build and development build each passed all 2,715 tests. This removes allocation growth during idle checks. It does not measure Unity frame times, active water or ash trips, or the cost of updating dense farms.

### December 15 · Dry ash after a fire

A water check used to copy and sort the ash deposits and allocate a callback context for every dry tile. The ash service now keeps a compact list in cell order. The worker checks the current native water and creates a receipt callback only on contact. The list retains capacity for the largest deposit count seen in this world.

These are extracted Mac player assemblies b6c341b8 and a784b05a on Apple silicon under .NET 10 with tiered compilation off. The [fixture](../../tests/Wildfire.Timberborn.Tests/NativeAshFieldWashoutTests.cs) uses an installed 1.1.2.9 thread-safe water map with 64 × 64 dry cells. Each row reports the median of five batches of 256 scans following 64 warmups. Allocation includes the test harness.

| Deposits | Earlier µs | New µs | Earlier bytes | New bytes |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 2.45 | 2.19 | 1,184 | 872 |
| 36 | 4.22 | 2.68 | 3,928 | 872 |
| 512 | 25.12 | 7.97 | 34,392 | 872 |
| 4,096 | 197.20 | 46.46 | 263,774 | 872 |

Both runs checked 6,241,536 candidate positions and removed zero ash. The timing excludes ash synchronization and Unity frame rendering. An independent wet test supplies native mutable columns and simulated ash receipts. Removing two of three contaminated units raised contamination to 8% at 0.5 m depth. The native singleton save resumed at the next deposit. Clean ash, a zero removal and receding water produced no second dose. This exercises the actual column update and map publication. The [colony test](native-ash-water-pairing.md) covers fluid movement and gameplay reload on an earlier build.

The current allocation test uses a bound delegate, a real tick service and cached settings responses. The earlier reflection fixture could allocate extra memory during a garbage collection even on an empty map. In a separate .NET 10 check, 32 polls now allocated 1,024 bytes with either zero or 4,096 deposits, including when forcing a full collection before every poll. This change affects test overhead only. The older timings above used the original fixture.

### December 15 · Finding burning fuel for both factions

The Fire Bell and Warden station share the same target list. On a changed cell plane, the old search called through the read-only collection for each voxel. The new search rules out four cells per word and checks each possible target for both flame and fuel. The immutable plane stays private. A verified stationary copy can skip the search entirely.

In the Unity 6000.3.6f1 batch editor on the Mac, we timed only the target list refresh from extracted player DLLs at a784b05a and 268478ee. The two runs replayed the same packed cell changes from the day 80 pine crossing and the day 216 oak incidents through age 100. Each changed frame used a fresh read-only view. Both versions matched an independent scalar scan of every target index and world position in order. Eight observations of spent flames across the two oak traces were correctly excluded.

| Changed fields | Samples | Old median | New median | New p90 |
| --- | ---: | ---: | ---: | ---: |
| Pine crossing, 50×50×33 | 98 | 851 µs | 15 µs | 15 µs |
| Primed Warden, 128×128×33 | 56 | 5,616 µs | 92 µs | 96 µs |
| Plain Warden, 128×128×33 | 65 | 5,595 µs | 92 µs | 103 µs |

A synthetic 256×256×33 field with 285 eligible flames took 22.60 ms before and 0.41 ms after, median of 29 forced refreshes after three warmups. The same cell plane reused across queries already avoids a refresh. Neither measurement includes observation publication, pathfinding, other game work or the cost of drawing a frame. Check an active settlement before attributing a visible frame improvement to the change.

### December 18 · Searching a changed field

Most of a burning map can still be cold. The search now checks groups of eight 64-bit words for the requested bits before decoding individual cells. The ordinary shortcut for a stationary field still avoids this work altogether.

On the Mac in Unity 6000.3.6f1 batch mode, we compared the 0.1.0.79 player DLLs with a Release build of the new search. We replayed three packed 128×128×33 fields from private colony saves. Each job used the same arrays, an unobstructed full-depth view and a forced ash refresh without a stationary sequence. We rotated the order of the four jobs for eight warmups and 48 measured iterations. Separate scalar scans agreed on deposit and visible column counts.

| Median per operation, µs | Factory fire, 19 deposits | Burn, 36 deposits | Cold field, 36 deposits |
| --- | ---: | ---: | ---: |
| Index ash | 324 → 65 | 345 → 70 | 322 → 69 |
| Smoke view | 181 → 62 | 197 → 66 | 181 → 62 |
| Heat view | 107 → 37 | 113 → 40 | 99 → 32 |
| Fire view | 95 → 32 | 104 → 35 | 94 → 32 |

A synthetic 256×256×33 field with a deposit every 523 cells took 3.43 → 0.82 ms for ash. With deposits in every cell of a 36×36×33 field, ash took 3.79 → 3.85 ms. Dense fields leave little to skip.

These operations run independently. Adding the rows would overstate the savings per frame. This test excludes GPU transfers, actual terrain queries, rendering and the rest of the game. It cannot establish whether a fresh colony stutters before ignition.

### December 18 · Reusing unchanged damage records

Wildfire owns all writes to the damage ledger. A hit, a restore write or replacement of the registered states invalidates a shared revision. Each lifecycle reader keeps its own last observed revision. An unchanged ledger can return the same immutable rows without a walk. Reading the ledger for a save still visits every state.

We compared the 0.1.0.80 Mac package with three Release builds of the same revision change in Unity 6000.3.6f1 batch mode. We registered three cells per tree in a 128×128×3 grid. Each iteration hit a different tree for one damage unit and timed the first capture. Two independent readers had to match a full save capture, and the original snapshot had to remain intact. We then timed 16 unchanged reads as a group. The table shows the range of median times per call in microseconds across two baseline and three candidate runs. Each run used 16 warmups and 64 samples.

| Targets | Unchanged before | Unchanged after | After a hit before | After a hit now |
| ---: | ---: | ---: | ---: | ---: |
| 911 | 10–11 | <0.1 | 14–15 | 14–16 |
| 5,200 | 57–58 | <0.1 | 72–74 | 73–82 |
| 12,450 | 135–139 | <0.1 | 174–178 | 176–197 |

The repeated read uses a warm cache. The first read after a hit still has to compare the whole map and may take slightly longer. These timings exclude the hit, save comparison, native world checks and frame rendering. They say little about the recurring hitch on Plains.

### December 18 · Finding a dry bank at the edge of the response range

The 0.1.0.81 search checked water tiles in a square extending 16 tiles from the origin. A volunteer could stand exactly 16 tiles away and miss the only pond if the adjacent water was 17 tiles away. The [native bank check](../../scripts/qa/native/WaterBench.cs) reproduced the failure at a smaller radius. The [full range check](../../scripts/qa/native/ShoreInputBench.cs) covers all four directions and a shared bank after a flood.

In a separate Unity batch comparison we timed complete candidate enumeration on a 37×35 flat test map with supplied Timberborn terrain, water columns and block service, and a flat navigation stub. Water depth was 0.45 m. We compared the downloaded 0.1.0.81 assemblies with the new Release build. After seven warmups we took the median of 61 enumerations. A separate full scan checked every adjacent dry bank against the actual walking limit. The new search matched the full list in order in all six cases.

| Water layout | Eligible pairs before → after | Median µs before → after |
| --- | ---: | ---: |
| Four intakes facing the outermost banks | 0 → 4 | 28 → 29 |
| Dry | 0 → 0 | 29 → 27 |
| Three-tile creek | 62 → 62 | 158 → 94 |
| Half the map under water | 33 → 33 | 567 → 242 |
| Scattered islands | 1,360 → 1,362 | 678 → 317 |
| Fully flooded | 0 → 0 | 1,055 → 436 |

These timings cover a single shoreline survey. A volunteer still needs a valid intake, two safe walks and a water receipt. The benchmark excludes those costs and frame rendering. This change does not address skips on a new map before a fire.

### December 18 · Damage and moving heat at workplaces

The native closure pass decides which structures must stop work. Heat can move without changing any damage record. On the reviewed path, Wildfire now keeps the damage flag and permanent target ID for each retained structure or stockpile. A new damage revision forces a complete refresh of those flags. Every pass still verifies native presence, tests the latest hot targets and checks each building before changing its status.

In Unity 6000.3.6f1 on the Mac, we compared the previous request loop from 0.1.0.82 with the Release candidate in the same process. The synthetic registry used initialized native components on separate Unity objects, a supplied accounting association and target IDs in reverse order. Each of 80 rounds measured an unchanged read, a newly built index, a new hit and a change of hot target without further damage. The previous loop ran first in two of each four rounds. After 16 warmups we compared 64 pairs per case. Requests matched in order, including both flags. Timing includes the presence check. Native blocking and marker updates ran outside these timings.

| Buildings | Unchanged, µs | New index, µs | After a hit, µs | Heat moved, µs |
| ---: | ---: | ---: | ---: | ---: |
| 900 | 171 → 24 | 200 → 200 | 175 → 153 | 175 → 24 |
| 2,200 | 414 → 56 | 486 → 487 | 425 → 371 | 426 → 57 |
| 8,619 | 1,715 → 252 | 1,953 → 2,012 | 1,750 → 1,622 | 1,773 → 266 |

These are median times per request batch. Building the index costs an extra scan of the owner list and can take longer. A new settlement with few buildings has little to gain. This test gives no estimate for frame intervals on Plains.

A separate comparison replayed 12 private saved fields, including six stages of the same factory fire. Across 10,961 retained building and stockpile records, 11 were hot, 15 damaged and five both. We compared the requests with the serialized damage and hot target identities, then moved heat, changed damage and restored the original amounts. All 87,688 comparisons agreed. This used reconstructed ledgers from saved values and excluded a legacy field without owner bindings. It did not run a new settlement.

### December 22 · Resident exposure dispatch

A managed comparison used the Mac .212 player assembly and the revised
[exposure batch](../reference/beaver-exposure-dispatch.md) under .NET 10
on Apple silicon. The fixture reused a completed sample for 500 warmup
steps and 3,000 measured steps with tiered compilation off. It advanced
one tick per call, used the default cooldown and budget, and returned
success for smoke actions. These are average managed bytes allocated
per dispatch on the calling thread.

| Residents | In smoke | Earlier bytes | Revised bytes |
| ---: | ---: | ---: | ---: |
| 21 | 0 | 2,536 | 0 |
| 21 | 3 | 3,240 | 56 |
| 200 | 0 | 17,032 | 0 |
| 200 | 200 | 44,216 | 3,584 |
| 1,000 | 0 | 74,136 | 0 |
| 1,000 | 3 | 74,840 | 56 |
| 1,000 | 1,000 | 187,224 | 3,584 |

The dispatcher reuses buffers sized by prior workloads. The measurements
exclude first allocation, sample creation, native speed updates and
rendering. They measure temporary allocations, with no estimate of total
game memory or frame time. A separate seeded comparison ran 768 batches
at budgets of 1, 7 and 64. Application and recovery calls, counters and
saved resident histories matched across both versions.

### December 22 · Resident sampling

A separate .NET 10 comparison started with Mac .214 and measured the
[sampler](../reference/beaver-exposure-dispatch.md) before dispatch. It
reused a list of synthetic positions on six levels of a 32 × 32 map.
A stand-in for the visual surface returned one fresh array per read.
After 125 warmup calls, 500 calls gave these mean managed bytes per sample.

| Residents | Mac .214 | Reused workspace |
| ---: | ---: | ---: |
| 21 | 19,616 | 18,488 |
| 200 | 104,888 | 96,600 |
| 1,000 | 444,392 | 404,104 |

The workspace retains capacity between calls and clears its resident
references after each sample. The comparison includes the stand-in’s
arrays and excludes native position discovery, the settled field path
and Unity memory. It cannot predict game frame time. A separate pass
included map edges, out-of-bounds positions, nested reads and retained
snapshots. The classifications and their ordered cell indices matched.

### December 22 · Workplace job construction

A .NET 10 probe constructed 100,000 instances of the Fire Bell job after
warming up the constructor. It shared the settlement services and used
a compiled constructor call for each version. Managed allocation averaged
120 bytes per job in Mac .215 and 56 bytes with the shared offer source
and deferred priority helper. Each version allocated zero bytes during
100,000 updates at one workplace without an offer. A workplace that gets
an offer still allocates its priority helper once.

This measures construction in isolation. It excludes the shared services
and the native building. We have no measurement of retained game memory.

### December 22 · Importing legacy saves

The old importer sorted contributions separately at each cell and built
the initial grid twice during restore. The mapper now keeps one selection
per touched cell. Restore reuses the initial grid. New settlements use a
different path.

A .NET 10 comparison against Mac playtest .217 used 60,000 synthetic
observations overlapping in the first 40,000 cells of a 100 × 50 × 23
grid. Median managed allocations on the calling thread over five warm
runs were as follows.

| Operation | .217 | Revised |
| --- | ---: | ---: |
| Build material fields | 46.7 MiB | 3.7 MiB |
| Build initial cells | 53.6 MiB | 2.9 MiB |
| Restore with fields already supplied, including initial cells | 122.7 MiB | 7.9 MiB |

The comparison checked identical packed grids, sparse updates, material
fields, targets, contamination counts and restored cells. A recording
simulator excluded GPU work. These are temporary allocations during
import. They do not measure resident memory or frame time in Timberborn.

On the Mac, two copies of the same legacy Folktails save restored at
tick 841. Both cleared 31 stale cells and reported 17 affected fuel cells
and 108 badwater cells. The first candidate run gained an oak sapling
during play. Its only extra Wildfire state was one undamaged tree record.
A repeat with the same adapter passed the unchanged strict comparison
against .217, including the Fire Bell trip and full saved Wildfire state
at tick 866.

### December 22 · Diagnostic replies and frame captures

An isolated .NET 10 comparison with .218 used an already populated
snapshot and an in-memory log sink. Preparing the readiness result for
both the log and the file took 104,032 bytes of managed allocations in
.218. Sharing the formatted line took 52,184 bytes. Reading just the
typed result took 272 bytes. These figures exclude world inspection and
file I/O. Idle frames do none of this work.

With 120,000 recorded intervals, preparing the first completed frame
summary allocated 2,496 bytes and reading it again allocated 168 bytes.
Previously each read allocated 962,336 bytes. The recorder now releases
its sample buffer after the first completed read. A recording that has
yet to be read still owns its buffer.

A native Fire Bell trial compared .218 against the replacement adapter.
Both wrote identical readiness lines at tick 841. Each returned identical
results on two consecutive reads of its own completed capture. The first
.218 run observed the volunteer start fetching one update later. Repeating
.218 matched every volunteer transition and the complete saved Wildfire
state at tick 866. The short captures tested the recorder, not gameplay
frame rates.

### December 22 · Plant counts in QA status

The native command path used to build a complete report to check whether
Wildfire was enabled, then build a second report for the reply. It now
checks the switch and synchronizes the current tick before the handler.
Repeated reports reuse crop and tree counts for one damage revision.

A .NET 10 comparison against Mac .219 counted 4,000 crops and 16,000
trees on disjoint three-cell footprints. Per count, managed allocation
fell from about 3.5 MiB to 80 bytes on a fresh survey and zero on a
repeat. These figures cover the plant count alone. Overlapping footprints
can still require distinct cell sets. A separate comparison matched the
old classifiers across 20,672 registration, suspension and removal states.

In the [full Gatherer Flag replay](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-22--full-gatherer-flag-and-diagnostic-ash-counts),
the first preflight at step 58 left the diagnostic ash survey untouched.
Two consecutive reports agreed with an independent plant count at each
checkpoint. Crops increased from 151 to 152 as eligible deposits dropped
from 35 to 34. Trees stayed at 165 on 490 cells. The gatherer's 125
movement samples, flag state, ash accounts, simulation fields and soil
contamination at six saves matched the archived .194 run.
