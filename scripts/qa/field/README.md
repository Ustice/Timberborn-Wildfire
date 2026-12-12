# First in-game plume

[Play the 23-second recording](https://ustice.github.io/Timberborn-Wildfire/#field). This disposable development probe placed a simulated fire at a known pine location above a Folktails district center. It did not read that tree's fuel or damage the world. There was no campfire in the copy, so the [comparison with native effects](../../../docs/research/tree/README.md) is based on emitter settings. The probe has no dynamic light. At close range the flame still looks round. Smoke overlaps the cliff and does not account for terrain occlusion in the fluid solve. The building remains visible at settlement distance. Suppression uses scripted contact. The original tree is unchanged after the plume clears.

## Live cost

Timberborn 1.1.2.9, Unity player 6000.5.11f1, Apple M2 Pro, Metal. The [trace](field.trace) contains step number, game speed, elapsed milliseconds and fuel. All 30 native ticks advanced 24 simulation steps each. Median 7.106 ms, maximum 7.787 ms during capture. A previous run without continuous frame capture or interpolation peaked at 11.525 ms. These are CPU wall times including dispatch and a blocking one-cell GPU readback. The readback also waits on other queued work. Timings exclude drawing and image encoding. Capturing PNGs changes rendering load and frame cadence. Avoid extrapolating to frame rates, large fires, Windows or other graphics APIs.

The 32 × 24 × 16 air volume uses 0.844 MiB simulation buffer payload plus 0.094 MiB to hold two smoke samples per cell. The mesh has 49,952 vertices and 74,928 indices (about 1.10 MiB for float3 positions, float2 UVs and 16-bit indices). This excludes driver allocation, textures, CPU mirrors and capture buffers. All 30 bursts ended at the same fuel readings to six decimals as the prior native run. Smoke and particles interpolate at render time with up to one tick of display lag. Pause snaps to the latest authoritative state.

## Reproduction

Build this project with dotnet build. In the [Unity project](../../../src/Wildfire.Unity/UnityBatchmodeProject) run Wildfire.Playground.FieldBundle.Build in batch mode with AIR_OUTPUT set to the desired absolute Mac bundle directory. The probe needs the generated field asset bundle, a matching disposable save named QA-Field90-Disposable and FIELD_DIR pointing to that directory. The test changes camera and game speed. Use only an isolated development installation. The original local capture used a unique copy name, explicit path, menu loader and automatic exit. Those local conveniences are excluded here.

The default run captures three stills. To record motion, create an empty record file in the same output directory. Use a fresh directory for each run and copy Player.log there as game.log. Run python3 encode.py with that directory. The published run had 252 capture timestamps. On three frames, named screenshots took precedence over sequential filenames. Those three same-frame images fill the corresponding sequence positions. The probe now separates still and motion modes. FFmpeg uses the recorded unscaled times, resampling to 25 fps. The original sample cadence is lower, especially during the camera hold.

## Paired grove trial

[Watch both runs](https://ustice.github.io/Timberborn-Wildfire/#pair). The fixture reads 47 Pine templates on level 4 at x 17–30, y 1–6. In the copied save 46 were dead. Each receives 14 fuel units. Both runs ignite (19,4) at one second with fixed wind. The second resets the solver and fuel, leaving the settlement clock running. Lighting changes with time. No native tree takes damage.

After 3.6 simulated seconds in the second trial, four enclosed trunk columns each receive 0.25 units of clean water once. The solver samples Timberborn depth at the trunks each game tick. Total contact fell from 1 to 0.89291. Dry fuel use was 658 units including 378 beyond the strip. Wet use was 236.414444 including zero beyond it. The water-only walls are synthetic. This trial tests a pulse in a prepared channel, without demonstrating that players can build or supply one in time.

Use the same bundle setup with a disposable copy named QA-Grove44-Disposable. Discard the entire copy after testing because the probe adds obstacles and water. With recording enabled, run python3 pair.py on the capture directory with game.log and 1920 × 1080 screenshots. The clip stacks the last available frame from each matching tick starting at 1.2 s. Rendering may lag by one tick.

[Trace](grove.trace) columns are wet trial, simulation step, summed contact, burning count, total spent, spent beyond the strip and wall milliseconds for stepping including blocking GPU waits. The median was 22.02 ms and maximum 29.89 ms across 200 ticks during capture. This excludes presentation. Run python3 check_grove.py grove.trace with the path to connected/wind-4.csv from the [grove study](../../../docs/research/grove/README.md) as the last argument. All 20 shared dry checkpoints matched within export precision.

## Opening the channel

Set GROVE_RELEASE to early or late for a single 60-second trial per fresh disposable copy. Each starts from the same game state. The two runs add one tile of water to each of four columns at 3.6 or 7.8 seconds and remove the obstacle at (23,0,4) exactly 12 seconds later. The game then moves the water. Commands align to the 0.6-second game tick. The walls and water are test fixtures. This does not demonstrate that the identical channel can be constructed in-game.

The [early](early.trace) and [late](late.trace) files use the same columns as grove.trace. Capture was disabled. Generate [matching controls](release.csv) with Wildfire.Playground.GrovePulse.ReleaseControls in Unity and run python3 check_release.py here. Controls hold depth constant and drain instantly at the same command times. Contact in the native run is sampled at the start of a tick and logged with the resulting end-of-tick fuel. Event times below use those checkpoint labels.

| Water added | Outlet opened | Zero contact | First loss beyond strip | Native loss by 60 s | Abrupt control loss |
| --- | --- | --- | --- | --- | --- |
| 3.6 s | 15.6 s | 24 s | 25.8 s | 378 | 378 |
| 7.8 s | 19.8 s | 28.2 s | None | 0 | 378 |

The late result is close to a threshold. Opening at 19.8 seconds in an abrupt control loses all downwind fuel. At 20 seconds the earlier 32-case study preserved it. Both water start and end move together. The two experiments cannot establish a universal delay or a best opening time.

Copy early.trace and late.trace into AIR_OUTPUT and run Wildfire.Playground.GrovePulse.MeanContact. The [mean-depth replay](mean.csv) distributes the measured sum evenly over four trunks each tick. It reproduces the first breach checkpoint and both final downwind losses. The late trial consumes 224 units in this approximation versus 224.012447 in-game. Keep per-trunk sampling for gameplay. The mean is a diagnostic and cannot reproduce the spatial water distribution.

## Dry spread pacing

For a separate pacing test create an empty paced file in FIELD_DIR, omit record and leave GROVE_RELEASE unset. The probe schedules four fixed steps per native tick instead of 24. This is one exchange instead of six. Particle motion uses game time. Air and heat use the slower solver clock. The [dashboard preview](https://ustice.github.io/Timberborn-Wildfire/#pace) retimes the Unity replay sampled every 0.5 solver seconds. Its maps do not show the field particles.

The first positive rate at game tick 11 and first downstream loss at tick 95 are 50.4 game seconds apart (nominally 16.8 real seconds at 3×). These are observation points. They do not measure the time left to divert water. Native channel filling and drainage continue at full game speed. A slower dry clock cannot establish wet behavior by scaling the earlier test times.

The 64 × 48 × 32 air buffers use 72 bytes per voxel, 6.75 MiB. Display and history at two cells per tile add 0.1875 MiB combined. The mesh adds about 3.76 MiB of vertex and index data at 104 bytes per quad for 37,888 quads. These are payload estimates. They exclude driver allocation, Unity copies, tree buffers and managed data. This baseline reserved particles for every tile including empty ones.

Run python3 check_pace.py to compare [600 ticks](paced.trace) against the original dry trace. All 100 shared checkpoints match in burning count, aggregate fuel and downwind fuel at six decimals. Stepping took 5.098 ms median, 6.828 ms p95, 8.053 ms maximum and 3.184 seconds summed across 600 ticks. Fast dry stepping took 22.634 ms median and 2.335 seconds summed across 100 ticks. The fast dry run recorded screenshots. The original paced dry run did not. Unrecorded fast channel runs had medians of 20.95 and 21.45 ms. These measure scheduling cost on this host and do not establish whole-frame performance or efficiency gains.

## Paced channel and mesh

Use the paced marker and GROVE_RELEASE=late on a fresh copy. Both channel trials add water after 312 solver steps and open the outlet after 792. The paced trial holds for 72 game seconds in place of 12. The probe captures one still near step 600 for a rendering check. Use python3 check_paced_water.py to compare contact, downwind loss and timings.

A static list of occupied tiles now maps each block of 200 flame quads to its original tile in the shader. Smoke keeps its original indices. The game reported 86,752 vertices for 47 trees. That is 21,688 quads including smoke, down from 37,888. At 104 bytes per quad the mesh payload falls from 3.76 to 2.15 MiB. This assumes a fixed set of trees for the duration of the experiment. A live changing stand will need to update the list.

All 78 [paced water checkpoints](paced-water.trace) before injection matched the dry control at recorded precision. The first zero-contact sample after opening came 14 game ticks later at either pace. The faster clock therefore gained 8.4 solver seconds of drainage, the slower one 1.4. The slower trial consumed 225.335002 total fuel versus 224.012447 in the fast late trial. Neither lost fuel downstream. This comparison changes both the length of drainage in solver time and the amount of evaporation before opening.

## Mid-fire checkpoint experiment

Run Wildfire.Playground.GroveResumeChecks.Run in the Unity editor with graphics enabled. The connected grove burns dry until step 312, round trips through a Base64 payload, then receives water until step 792. On Metal the uninterrupted and restored states matched byte for byte at 88 checkpoints through step 2400. Each 2,361,824-byte binary checkpoint includes fuel, pending doses, gas, velocity and warm-start pressure. Rendering history and diagnostic counters restart. Only completed exchange boundaries on the fixed research grid are supported.

In the native probe, place empty paced and checkpoint files in FIELD_DIR on the dry disposable fixture. At step 312 the probe pauses and prepares one payload on the tick thread. Save while paused, then reload a disposable copy under the same fixture name and configuration. The save hook only retains this specific checkpoint until the next tick. Look for GROVE resumed at 312 and compare subsequent STAND rows to paced.trace excluding wall time. Do not use on a real settlement. The fixture assumes an unchanged stand and does not track tree identity. The adapter builds against the installed game assemblies.

On Timberborn 1.1.2.9 the disposable save held 913 entities both before and after checkpoint export. The 2,361,824-byte payload saved nine burning pines and 26.520423 spent fuel at step 312. A fresh game process loaded the resulting 2,248,979-byte archive and resumed at step 316. All 522 subsequent samples matched the uninterrupted run in burning count, water contact, total spent and downwind spent at logged precision. The full-field byte comparison above is a separate Unity test. Neither test establishes compatibility across hardware, mod versions or edited forests.

## Native pine input option

With the native-pines marker in FIELD_DIR, a new trial samples Growable and LivingNaturalResource once at startup. Resuming preserves saved fuel and moisture. Check the dead, immature and fuel totals against [the extracted fixture](../../../docs/research/grove/pines.csv). A fresh uniform run remains the baseline. The second trial starts later in game time and samples growth again. Use independent copies when an exact comparison matters. The v2 snapshot records initial fuel so partially grown trees start with zero fire damage. The reader accepts v1 checkpoints as uniform mature trees.

For a repeatable native export add the export-checkpoint marker alongside paced and checkpoint on a fresh uniform dry run. The probe freezes its simulation, waits for pause and calls the game serializer after finishing the tick. It publishes checkpoint.timber within FIELD_DIR without overwriting an existing file. Use a fresh fixture directory with only paced and the bundle for the replay. Run python3 check_resume.py with the exported archive and resumed Player.log to validate the header and compare 522 aggregate samples against paced.trace. The checker parses saved fuel and validates it against the same step in the control. A test setting one saved tree to zero remaining fuel correctly failed this check.

## Living patch and mortality

Use only a fresh QA-Grove44-Disposable copy. The living-patch marker selects the 59 pines at x 35–48, y 3–8, elevation 3. It automatically reads growth and life state, samples actual trunk contact and runs once for 120 solver seconds. It rejects the earlier 47-pine channel and checkpoint fixtures. It logs a final damage distribution and requests an aftermath.png capture unless recording.

The default is observation only. Adding apply-mortality to that fixture **changes the disposable settlement**. A pine with positive initial fuel and no remaining fuel triggers native death once. A zero-growth pine has no initial fuel and is never classified as exhausted. Before a death call the adapter rechecks the original entity ID, position, template and life state. An already dead tree is counted separately. There is no native yield adjustment, texture replacement or ash grant. Do not infer that native dead trees have zero log yield.

The dry Unity comparison classified 11 intact, one scorched and 47 exhausted. Changing the start of a twelve-second flood to second 24 classified 26 intact, three scorched and 30 exhausted. Results were byte-identical to the earlier per-tree fuel traces. In the live dry trial Timberborn reported 25 immature trees, no dead trees and 591.985302 units of initial fuel. Total loss reached 439.414956 units. The native mortality calls left 47 dead pines in the exported archive. All 59 original entity IDs matched their coordinates, including the 12 survivors. Only the probe distinguishes intact from scorched. Native log yields were not adjusted.

To verify this, add the export-aftermath marker. After the run, pass the original disposable archive and the capture directory containing game.log and aftermath.timber to python3 check_aftermath.py. This check requires a previously living stand and the apply-mortality marker.

## Living grove channel comparison

[Watch the native comparison](https://ustice.github.io/Timberborn-Wildfire/#living). Two fresh disposable runs used living-patch, apply-mortality, record and export-aftermath. Add patch-channel only to the second. Six tiles at x 41, y 3–8, elevation 3 received one unit of clean water each after step 960. Five trunks were in the channel. After 480 more steps the outlet at y 9 opened. Walls are invisible test obstacles and water is injected once. There are no player-operated structures in this test.

Use python3 check_living_pair.py with the original disposable archive, dry directory and wet directory. Both archives preserved all original tree IDs. The first 40 aggregate samples matched before injection. Dry loss was 439.414956 fuel units with 122.865589 beyond the channel. Wet loss was 283.719840 with zero beyond. Of the 47 dry deaths, 17 survived the flood and no additional tree died. In the wet run 27 retained all their fuel, two lost some and 30 exhausted it. Abrupt drainage in the editor gave the same death count but one additional scorched tree.

Run python3 pair.py with the dry and wet directories. The 22.2-second comparison pairs frames at identical native tick labels for the first 66 game seconds. The trial continued to 120 seconds. The clock is quantized to 0.6 seconds and the display can lag one tick. The two full archives remain local.

### Open ground control

Repeat the second run with patch-spill in place of patch-channel and pass its directory as the fourth argument to check_living_pair.py. This writes living.csv and mortality.js in docs/research/grove for the [survival map](https://ustice.github.io/Timberborn-Wildfire/#containment). The public data contain relative tile numbers, tick numbers and aggregate samples only. Each tick number is a solver step of 0.025 seconds. Mortality is evaluated every 24 steps.

All five watered trunks initially saw one tile of water. Across the next 20 samples including that first one, mean depth was 0.096776 on open terrain and 0.997629 in the channel. The open run lost 44 pines and spent 406.128876 fuel, including 94.865589 beyond the strip. Both treatments saved every dry survivor. Relative to open ground, the channel saved 15 different trees and lost one (tile 49). These are observed outcomes under fixed wind in a single grove.

### In-game response controls

For the same fresh disposable living patch use interactive, living-patch, apply-mortality and export-aftermath. Omit all scripted water markers, pacing and checkpoint files. Start paused and choose the channel or open ground. Cyan crosses mark the six receiving tiles. The reserve is supplied by the trial and is independent of settlement inventory. The automatic option checks for an actively burning trunk in the strip each tick. A manual request can override it. Either path consumes the only release. The closed channel opens after 12 simulation seconds. This temporary panel and the water obstacles are for playtesting only.

Use python3 check_response.py with the original archive, dry control directory and one or more response directories. The checker compares pre-release readings to the dry run, verifies the first depth sample, then matches final native mortality by tree identity. In a channel, automatic release occurred at 20.4 game seconds and left 31 alive. A manual release at 15 seconds left only nine alive. The strip first read dry at 38.4 seconds and fuel use on the far side began by 40.2 seconds in that run. The timing is experimental and specific to this stand.

### Matched outlet test

For scripted patch-channel runs, an optional gate.csv contains the release step and the delay before draining, in multiples of 24 solver steps. For the early hold trial use 600,0 to release after 15 seconds and keep the outlet shut. Use python3 check_gate.py followed by the input archive, the 15-second manual trial directory and the early hold directory.

All 45 depth, fire count and fuel samples through 27 seconds matched. Leaving the outlet closed saved 22 original pines with no additional losses. At 120 seconds mean depth remained 0.9531474, 28 trees had died and all 31 surviving trees retained their initial fuel. The game also added one new pine on relative tile 93. Verification excludes new trees while requiring every original identity at its original position. The fixed simulation roster still ignores newly sprouted fuel.

### Fuel loss after a completed fire

For a disposable living-patch run with apply-mortality and export-aftermath, add export-scars. This stores LivingScarsV1 in the research singleton. Use patch-channel and gate.csv containing 816,480 to reproduce the first-flame schedule. A completed incident records only affected pine IDs and their initial and remaining fuel. The probe refuses to summarize a still-burning tree. This settlement-level damage record omits air, heat, water and live combustion state. The paced dry checkpoint is a separate experiment for ongoing fires.

Load a fresh disposable copy of the resulting aftermath.timber with verify-scars. This audit reads current native pines, reapplies damage by identity and stops before starting another fire. Surviving living trees can contribute additional fuel only from subsequent growth. Exhausted pines always remain empty. Trees that have no record get native starting inputs. The immediate reload check requires every recorded pine to exist. It is not a migration policy for old player saves.

Run python3 check_scars.py with the original disposable archive, the export directory and the reload game.log. The verifier checks the saved IDs against the original cohort and compares the lost amount per tile after reloading.

A fresh native process recovered all 31 records (992 raw bytes). The 28 exhausted pines stayed empty. Two of the three scorched pines had grown during the original incident. Their available fuel rose by 0.246095 and 0.252170 while the loss on each tree remained unchanged. Total spent stayed at 279.592076. The reload issued no mortality calls. This audit covers one completed incident and does not test a second ignition.

For a second incident load another fresh copy of that first aftermath with second-fire, living-patch, apply-mortality, export-scars and export-aftermath. Omit verify-scars and all water markers. The second spark hits the scorched adult pine at tile 23. Use python3 check_second.py with the original pre-fire archive and the two incident directories. In the native run, 21 more pines died. The previous 28 exhausted records remained unchanged, no death was applied twice and cumulative fuel loss reached 507.847621. Of the original pines nine remained intact and one was scorched.

### Paid water and protected stock

For a scripted first-flame replay, add tank-reserve containing 100 or 148 to the patch-channel setup with gate.csv set to 816,480. The designated medium tank contains 177 free goods at release. The native workshop conversion is checked before withdrawal. The trial spends 30 unreserved Water goods through TakeConsumed for six tiles of volume, only if at least the specified minimum would remain. There is no pipe or hauler simulation yet. A protected release skips the pulse entirely.

Run python3 check_tank.py with the original archive and these directories in order — the free 20.4-second channel, the paid run, the dry control and the protected run. All 200 observations agreed within each pair. The 100 minimum allowed the withdrawal, leaving 147 in the tank at release and 31 surviving pines. A 148 minimum blocked it, leaving 177 and 12 survivors. Haulers later transferred 21 water goods to the tank in both cases. The three stored inventories contained 280 and 310 water goods respectively at export.

### Player reserve preview

Combine interactive and tank-reserve with the living-patch and mortality markers. Leave out patch-channel, patch-spill and gate.csv. The planning panel previews free stock at pause, supports changing the minimum one good at a time, and offers automatic or manual release and an outlet policy. The trial checks unreserved stock again at the actual release tick. The protected minimum applies to the designated tank, not the entire district.

For the boundary test start with 148, click minus once and leave the first-flame rule and 12-second outlet unchanged. The preview should switch from blocked to 147 remaining. Use check_tank.py with the interactive directory in place of the scripted paid run and check_response.py with the dry control. The two reports cover actual cost, trigger source, timing and native survival.

### Live wind and paced spread

Use native-wind with living-patch, paced, apply-mortality and export-aftermath on a fresh disposable copy. The world advances for 720 game seconds. Each 0.6-second game tick supplies a constant vector for four solver steps. The field and flame material both receive (direction.x, -direction.y) times strength, matching the game's particle force convention. This first pass uses the numerical values directly. The particle force is not a calibrated air velocity. This mode uses different horizontal pressure boundaries from the earlier speed-only tests.

Run python3 check_wind.py with the original archive, trial folder and an output wind.csv. The check expects zero standing water on the trees, verifies the original deaths in the archive and exports only aggregate measurements and local tile numbers. Put wind.csv and pines.csv in AIR_OUTPUT for GroveWindReplay.Run. It rebuilds the vectors from raw inputs and checks active counts, total and right-half fuel loss, and every death at each game tick. GroveWindWindows.Run separately tests 15 five-minute weather segments with a fresh stand, calm air and two fixed-wind controls.

### Matching one weather window

Add weather-start containing a multiple of 30 from 0 through 420 to the paced living native-wind configuration with mortality. The number is seconds since the original load. Without a recording the host advances through that interval while the original trees and fuel stay fixed and the air stays calm. Wind changes after loading can differ between runs. With a copy of docs/research/grove/wind.csv in the trial folder, the fire instead reads the recorded direction and strength starting at the offset. This skips the wait, stops at the end of the recording, and leaves the host wind service untouched.

For the 300-second offset, add sensor-outlet containing 12 or 72 and tank-reserve containing 1000 for the dry control or 100 for payment. Include export-aftermath and export-scars. Leave off the other gate markers. First flame in the strip requests one withdrawal. A protected release never opens the outlet. Supply still arrives in one tick. Timed outlet delays use game seconds. The 72-second delay and the accelerated 12-second delay happen to be the same number of solver steps.

Run python3 -B check_window.py with the original archive and either one live no-trigger trial or the three replay folders in order of blocked, 72 seconds and 12 seconds. The checker audits the original identities, scar records, wind samples, receipt, trigger, outlet and first wet tick. With three replays it requires equal pre-release fire traces and writes only measurements and local tile numbers.

In the live wait case, none of the 700 overlapping vectors matched the first recording, just one pine died and no water was requested. In the three recorded runs all 700 vectors matched. The first 243 ticks matched through the sensor request at 145.8 seconds. The tank held 198 free goods and spent either zero or 30. Final stored totals were 300 for the blocked run and 270 for both paid runs.

At five minutes 37, 31 and 28 original pines were dead in the blocked, 12-second and 72-second cases. The same tiles were exhausted in the Unity sweep. The early outlet's fuel loss differed slightly at 306.885164 in Timberborn and 307.005018 with the mean-depth model. The other two fuel totals matched to six decimals. At seven minutes the fires were out and deaths had reached 47, 40 and 28 respectively. The short release saved seven original trees and the long release saved 19. The short run had a new pine at tile 66. The old pine had died at step 692. Its spent record retained the original identity, absent from the final registry. The new tree was alive at 5.22% growth. The checker counts the recorded death and excludes the newcomer.

The three runs used the combustion code at 97c331e7. The subsequent fractional fuel fix was kept out of the matched set. Use python3 docs/research/grove/timeline.py with the sweep.csv file to regenerate the mobile comparison after check_window.py.

Reload a copy of the short recorded trial with verify-scars. The fixture ignores a stale exhausted scar only if the old owner is absent from the entity registry. A moved owner or unmatched partial loss fails the check. Run python3 -B check_replacement.py with the original archive, the short trial aftermath.timber and the reload game.log. In the verified reload the 40 remaining damaged owners kept their individual losses. The replacement at tile 66 was alive and had its full native fuel of 0.730685. The reload issued no new death calls.

### Active recorded-wind export

Use the 300-second replay markers, export-aftermath, export-scars and save-incident. Omit sensor-outlet and tank-reserve. The dry trial pauses at step 2000 and calls the native serializer. This path captures the volume during the Save callback only for a scheduled research export and rejects any other thread before calling the GPU. The recorded wind must match the saved offset and digest. A directional volume uses version three and the earlier fixed-wind formats retain their boundary mode.

Load a separate copy of incident.timber with the same markers. Run python3 -B check_incident.py with the original archive, the blocked control directory, the save directory and the reload directory. The verified archive contained 2,364,388 bytes of incident data before encoding, with 37 original deaths and nine burning pines. Capture including encoding took 8.557 ms on one Mac. All 500 ticks before the export and 200 after the reload matched the control. Ten later deaths, their timing and the 47 final records matched. The separately verified shader resume trial matched full snapshots at 88 points for each boundary mode.

This test excludes active water and changed pine owners. Both the source and consuming save are disposable. It does not enable general manual or automatic incident saves.

### Active flood export

For the 72-second paid hold, add save-incident. At step 1012 (151.8 game seconds) the tank has paid and the outlet is still closed. Timberborn owns the stored water, channel depth and flows. PaidOutletV1 records the paid tank identity and pending schedule. The probe reconstructs its water-only obstacles at load, verifies existing channel water and restores the original opening step without issuing another supply request.

Run check_incident.py with the original, the uninterrupted 72-second control, the wet export and the reload folders followed by --wet. This native save had nine dead and 14 burning trees, with 168 goods left in the designated tank. The outlet opened once at step 1452 and both final district inventories held 270 water goods. Fire counts and logged fuel sums matched for all 253 earlier and 447 resumed ticks. Deaths and the final 29 scar records matched exactly. Summed water depth differed on 76 ticks starting at 1044, by at most 0.000002 over five trunks. The verifier reports this separately and treats a larger difference as a regression. Dry reloads still require exact water sums. The observed wet drift has no established cause yet.

## Short hold reversal

Use the paid wind replay with weather-start 240, spark-tile 101 and sensor-outlet 72, 12 and 72 in separate fresh copies. Set tank-reserve to 1000, 100 and 100 respectively. Run check_edge.py with the original save, the Unity follow.csv, then the blocked, short and long folders. To regenerate the second viewer use timeline.py with the original sweep.csv and --edge.

All three runs reached the strip at 108.6 seconds. At five minutes the original pines lost numbered 26, 23 and 18. At 480 seconds the counts were 34, 36 and 28. Only the short run lost tiles 73 and 74. At both comparisons the tile sets and burning counts matched Unity. Spent fuel in the paid runs differed by up to 0.282291 units at five minutes and 0.000509 units at eight minutes. The sweep uses a mean water curve while the game samples each trunk.

## Play the recorded channel

Use the same living patch, paced, native-wind, wind.csv, weather-start, tank-reserve, apply-mortality and interactive markers. Omit sensor-outlet, all scripted water markers and save-incident. For the reversal use weather-start 240 and spark-tile 101. Include export-aftermath and export-scars for verification.

The panel holds the game paused for planning. Keep the automatic trigger or request water manually, choose 12 or 72 game seconds before drainage, and set the protected stock. The menu shows the stock free at planning time. During play it samples again every six game seconds and checks actual availability on the withdrawal tick. A refusal ends the one-shot request. The original accelerated challenge retains its open-ground and permanently closed options.

Add trace-pines to a fresh recorded run to write trees.csv. Each row follows four solver steps and includes the water input, tree state and per-step heat transfer pending for the next four steps. This extra I/O is for verification only. Run python3 -B check_trace.py with the trial directory. To compare against a scripted reversal run, also pass the original disposable save, scripted folder and hold time (0 for the blocked 72-second run).

## Native salvage during an active fire

For the tile 101 short hold at offset 240 use the paid sensor, a reserve of 148, trace-pines, export-scars, export-aftermath and fell-pines. This option only acts on newly exhausted dead pines, leaving disabled or reserved yields alone. It uses a native cut to turn a two-log offer into one loose log. The normal trial leaves the dead tree standing. See the separate salvage probe for a paused single-pine trial.

Pass the original, standing short-hold folder and fallen short-hold folder to check_felled.py. Fire, water and projected heat matched the standing trial at all 47,200 tree observations. Of the 36 deaths, 18 mature trees produced one log each. No cutting area was set. At eight minutes the flag held 14 logs and four remained in on-site inventories. The original and control started and ended with no logs in inventories. These loose goods do not feed the fire yet. Potential exposure of workers needs separate measurement.

## Move a single wind change

For the tile 101 short hold above, leave the pines standing. Instead of copying wind.csv use `python3 -B check_shift.py DIRECTORY 339` before launching. Repeat with 340 in a new directory. These replace the end of one wind interval with the next reading. Keep weather-start 240. Only the input to the fire solver is scripted.

Run `python3 -B compare_shift.py ORIGINAL.timber EARLY LATE` after collecting both trials with trace-pines. It checks the input files, paid releases, channel depths, first ignition of tiles 73 and 74, final spent fuel and dead sets against the Unity timing sweep. It regenerates paired-data.js for the board. The inputs differ at tick 340 only. The next heat transfer first differs at 340, trunk heat at 341 and fuel spent at 342. Tiles 73, 74, 88, 89 and 105 die only in the later run.

## Track a crew

Add trace-traffic alongside trace-pines in the paid short-hold trial. Compare a standing run with the fell-pines treatment. Pass the folders to check_traffic.py. The probe records local actor indices, transforms, logs held by GoodCarrier, its movement flag, pine piles and the lumberjack flag. An actor's Inventory components alone miss carried goods. At each exchange, the number dropped must equal the logs on site, in transit and at the flag combined. This assumes the copied settlement has no other log traffic.

The observer counts positions within the original rectangle and less than half a tile above or below the trunks. Each beaver counts once per tick even near multiple fires. The distance estimate compares nonzero horizontal displacements on consecutive samples at the grove's elevation with unchanged load and movement flags. It omits other goods, pickup transitions, ramps and pauses. It measures chord lengths between samples, so turns can shorten them. Only the instantaneous tile of the beaver is sampled for fire proximity.

Add cool-salvage to fell-pines to queue the same dead owners until every trunk has been below ignition with no burning or new fuel spent for twenty four-step exchanges (12 game seconds). Local harvest eligibility is checked again on release. This is a policy for the isolated fixture. It does not suppress existing cutting jobs or guarantee safety against a fresh ignition.

In the short hold fired at tile 101, immediate felling gave 11 observations of a beaver next to a burning pine and none on a burning tile. All 18 delayed logs became available at 428.4 seconds. At eight minutes the flag held 13 logs in the immediate run and two in the delayed run, with another delayed log in transit. check_felled.py verifies that the carried log appears in the actual save. Both crews saw the same fire across all 47,200 tree readings. Timings of native jobs vary.

Pass the original save, standing control, immediate and delayed folders to compare_traffic.py to produce the board. Run check_carriers.py against the standing control to inspect ordinary water trips. For the three water carriers, 488 nonzero level movements without a load had a median of 1.62 tiles per game tick. The 408 movements carrying five or seven water goods had a median of 0.8505. They varied by carrier and time. These are fixture samples, not speed constants.

## Compare bucket arrivals

Use the paid 72-second outlet at weather-start 240 and spark-tile 101 with tank-reserve 148. Include trace-pines, export-scars and export-aftermath. Put runners or relay in bucket-route. No native workers are mobilized. A single successful withdrawal funds six scripted pours into the upstream end of the native channel. The drain time stays fixed relative to the alarm. Each pour contains five water goods, one tile by the installed game's conversion. The marker is incompatible with incident saves and felling.

The model starts three workers at the tap. It uses median speeds from ordinary water jobs, 1.62 tiles per tick empty and 0.8505 loaded. The path of 23 tiles, one-tick fill and pour, one-tile reach and one-tick exchange are assumptions. Each exchange holds both workers. Runners can overlap on the path but share a single tap and receiving point. Time is continuous until the pour is rounded up to the next host tick. Travel to the tap before the alarm, reservations in transit, congestion, interruptions and the return to normal work are outside the model.

Run check_buckets.py with the starting save and each result directory. Unlike a distributed flood, adding several loads in quick succession to one end can wet pines beyond the channel walls. These checks count only the original five strip pines for comparison to the log, while retaining the other trees' contact for the simulation.

Set channel-height to change the temporary walls. The default is one tile. For the in-game choice, replace sensor-outlet with interactive while keeping bucket-route. Select runners or relay and one or two tiles of wall height, then start. The 72-second drain clock starts at the alarm. The plan shows the first and last expected pours relative to that alarm. The live panel shows delivered loads, next delivery, outlet and actual tank payment. During the trial only the route timing is synthetic. Timberborn still owns the water and ordinary work.

The forecast can be blocked at current stock while paused. In the captured fixture there were initially 177 free and a reserve of 148. Ordinary production raised the free stock to 198 by the alarm. Payment was allowed then and left 168.

### Record the two runner trials

Add bucket-film to both copies and select runners with different wall heights. Capture at 1920 × 1080. Check each run with check_buckets.py and compare trees.csv against a matching unfilmed trial. A dropped screenshot should fail assembly. Avoid using these runs for performance measurements.

Run `bun scripts/qa/field/film.ts low-directory high-directory new-output-directory` with rsvg-convert and ffmpeg installed. The 262 samples per run cover 102–192 s every tick and 300–432 s every other tick. The crop omits UI. Labels count current burning pines, water contact outside the strip in the first window and cumulative native deaths in the second. Counts come from that run's log and tree trace. The film plays at 12 fps with a cut between windows.

### Follow smoke into ash

Use ash-source with a complete trace-pines run, a new output directory and the rebuilt field bundle. The value soil queries Timberborn's SoilIsContaminated at each original trunk before each heat exchange. The value spark tags only the original ignition source for a controlled comparison. The native sample is binary. A change only affects new emissions. This experiment never writes contamination to the host.

The interactive trial panel adds a map with one cell per horizontal tile. Gold marks untagged deposits and purple marks tagged material. Brightness increases with the square root of deposited amount. Every 50 ticks (30 game seconds) the probe reads the columns and records deposits.csv. The solver uses a tag field at the same resolution as smoke on every step. The display cadence does not set the simulation rate.

Run `python3 check_ash.py native-directory control-directory replay-directory` with the matched untagged control and GroveAshStudy output. The checker uses every tree row and every tile at every map time, including empty ground. The soil comparison currently requires an uncontaminated stand. Timings cover stepping and the existing thermal readback. The periodic map read, CSV writes and drawing are outside the timer.

With low walls and the runner schedule, Timberborn on Metal matched all 47,200 earlier tree readings and all 2,048 ash and tracer pairs at export precision. All 59 trunk sites started on clean soil. The spark test marked 4.585352 of 64.769298 settled units. The native median time for four simulation steps and a heat readback was 4.15 ms, versus 4.20 ms for one earlier control. Treat these timings as a sanity check. They were recorded in separate sessions under different load. The tag uses 819,712 extra GPU buffer bytes for this patch.

With export-scars and export-aftermath the final settled amounts are stored in GroundAshV1 on the fixed patch, independently of tree identities. It contains the source mode and two doubles for each ground tile. Airborne material is outside this post-fire sample. Active plumes require the separate solver checkpoint.

Run `python3 check_ground.py original-directory reload-directory` after loading a disposable copy of aftermath.timber using verify-scars. With high walls and the runner schedule, all 128 mass pairs in the save matched the last native map. A fresh Timberborn process read 78.216971 settled and 4.588310 tagged along with 30 tree scars. The aggregate check uses the same row-major double additions as the game. Python 3.14's compensated sum changed the last bit of the tagged total. The original high-wall run also matched all 47,200 tree rows and 2,048 map pairs, with a median step group of 4.25 ms versus 3.83 ms in its earlier untagged control.

### Compare native soil conditions

Use a fresh living-patch trial with paced, apply-mortality, native-wind, the 240 second recorded weather window, spark-tile 101, trace-pines, ash-source set to soil, export-scars and export-aftermath. Set soil-pool to clean or badwater in separate test directories. Do not add a tank or an outlet. The fixture encloses the tile at 103 and asks Timberborn to put 0.8 units there once. Temporary obstacles are a hydraulic fixture. The host computes evaporation, soil flags and natural mortality.

GROVE sources lists the current step and a 128-digit root mask before the following four solver steps. Only changes are written after the initial mask. GROVE host-death logs a standing pine already found dead before applying the next fire update. A later burnout of that pine counts toward fuel spent and never requests another native death.

To run the editor comparison, stage the same six files as GroveAshStudy.Run plus sources.csv containing the two fields of each GROVE sources row separated by a comma, without a header. Run Wildfire.Playground.GroveAshStudy.Soil with the inputs in AIR_OUTPUT and log as run.log. Use `python3 check_pool.py native-directory replay-directory` for each pair and `python3 check_pool.py starting.timber clean-directory badwater-directory` to check saved deaths. The replay integrates fuel loss only over exchanges with each source flagged. It also checks a counterfactual with every tag disabled, leaving the recorded water depths and resulting fire intact.

### Sample the ground below the plume

Add terrain to a dry living-patch run with paced, apply-mortality, native-wind, weather-start 240, wind.csv, spark-tile 101, ash-source set to spark, trace-pines, export-scars and export-aftermath. Use the field bundle with RELIEF_GROVE. The probe samples the highest native terrain once in each of 128 columns. It only includes the original interior pines at height three. Columns with no land contribute to GROVE below and never receive ground ash.

Run Wildfire.Playground.GroveReliefStudy.Run as in docs/research/grove and then `python3 check_relief.py starting.timber game-directory editor-directory`. The measured terrain matched all 128 heights. The two paths agreed on all 47,200 tree readings and 2,048 ash pairs. The saved patch had 34 new deaths, one scorched survivor and 24 intact originals. The normal mod was restored after the trial. The four-step group took a median of 7.39 ms and a p95 of 9.23 ms on this Mac, with tracing. This is a single patch.

With the pressure stencil cached, another native trial reproduced trees.csv and deposits.csv byte for byte and the same saved losses. Its four-step group took a median of 4.91 ms and a p95 of 5.75 ms. These are separate native runs, with the paired editor timings in docs/research/grove.

### Include the seven shelf pines

Use the dry terrain fixture above with ridge-pines and a spark on tile 101, 21 or 22. Rebuild the field bundle. The site samples the same 128 heights once, binds the topmost 66 interior pines and uses each root elevation for water contact and identity checks. The particle mesh stores the difference from the stand elevation in its second vertex coordinate so flames start at the actual tree. Smoke already samples the volume in world space.

Export starting conditions with `python3 ridge.py starting.timber ridge.csv`, stage it with relief.csv and wind.csv in AIR_OUTPUT and run Wildfire.Playground.GroveRidgeStudy.Run. Use `python3 check_ridge.py starting.timber game-directory editor-directory` to match IDs, elevations, native growth for damaged trees, remaining fuel, deaths, ash and the complete trace. In the tile 101 run, three original pines on the higher shelf died in addition to 34 on the main level.

The ridge-film option samples the same clock in both starting positions with one screenshot every two host ticks from step 48 through 1640. These runs use a camera centered closer to the ledge.

Run `bun scripts/qa/field/ridge-film.ts upper-directory lower-directory new-output-directory` after validating both runs. The 200 frames at 12 fps pair the two native cameras with exchange counts from the same tick. Both 480-second traces matched their Unity counterparts exactly, including all 105,600 combined pine observations and 4,096 ash pairs. In the saved outcomes the upper spark cost one pine. The adjacent lower spark cost 36 pines and left one survivor scorched. Both normal-mod restorations matched the original files.

### Harvest a firebreak through Timberborn

Use ridge-pines with spark-tile 22, trace-traffic, export-scars, export-aftermath and a clearing file containing east, north, corner or line. Start with an empty native cutting area. The fixture marks only the requested trees and waits for Timberborn to do the cutting and collection. No worker is assigned by the mod. During this interval traffic.csv uses negative indices counting ticks from the order. Once the last log leaves the ground, the probe clears the marks, removes those trees from the starting fuel and runs the same weather replay as the uncut control. Tree sizes stay fixed at their values when the trial began.

Run GroveRidgeStudy.Clearings, then `python3 check_clearing.py starting.timber game-directory editor-directory`. In the eastern trial, one native lumberjack collected two logs after 207 game seconds. Both reached the flag 14.4 seconds into the replay. The cut owner persisted as a dead, zero-yield stump. The fire exhausted only the starting pine. All 52,000 tree observations and 2,048 ash pairs matched the editor. A new sapling outside the original cohort was excluded.

For the in-game planner, replace the clearing file with the plan-break marker. The paused panel offers no cut, east or north. Choose one, start the trial and finish review after 480 game seconds of fire. The test runner can end review automatically after capturing the same final screen. Use copies only. The early clock follows native work, then a fixed wind replay begins at pickup. The fire starts six game seconds into that replay.

Two northern plans reached pickup in 205.8 and 206.4 game seconds. Traffic varied. The fire and ash traces were identical. The verified northern replay left 54 living originals, 11 burned out and one harvested. The eastern cut left 64 living originals, one burned out and one harvested. This experiment holds the other trees at their starting growth and gives the worker as long as needed within a 720-second timeout. It does not measure whether a crew can beat an advancing fire.

On a new copy of the aftermath save, set verify-scars and ridge-pines, then run `python3 check_stumps.py game-directory reload-directory`. Before the fix a harvested pine survived in the registry as dead with full growth and zero log yield. It incorrectly regained 14 fuel on reload. Both cuts now load with no standing fuel at the stump. Native reloads matched all 128 ash pairs each, one and eleven original scars respectively, and the growth of one and two new saplings.

### Let the fire cross the old margin

Rebuild the field bundle and the probe together. Add forest to the dry ridge replay at weather-start 240, with trace-pines, ash-source spark, spark-tile 22, export-scars and export-aftermath. It maps the original 16 × 8 input coordinates to the same trees in a connected 32 × 16 patch starting at (26,0). Use the same forest marker on a verify-scars reload. The ash record still uses a byte and one double pair per tile, now 8,193 bytes for this fixture. Its length must match the fixture.

Run GroveForestStudy.Replay in a clean directory with forest.csv and wind.csv. Then run `python3 check_forest.py starting.timber game-directory replay-directory [reload-directory]`. The uncut native trace matched the full editor replay byte for byte for 112,000 tree observations and 8,192 ash pairs. Of 140 original pines, 20 were dead before ignition, 48 died and two were scorched. A new sapling joined on reload. The reload matched all 50 scars, the remaining 91 fresh trees and the ash totals. Each four-step group took a median 8.69 ms and p95 10.91 ms in this traced and filmed run on Metal. This measures the solver including blocking transfer, excluding presentation and log writing.

For the uncut film, add forest-film. After verification, use `bun scripts/qa/field/forest-film.ts game-directory new-output-directory` to pair the 200 native frames with counts at 2.4 game-second intervals. Scripted cuts can use the existing clearing file and trace-traffic. The [local forest drill](../forest/README.md) also supports the 140-pine planner.

On a second disposable copy with the wider stand, a native eastern cut took 203.4 game seconds to reach log pickup. Both logs reached the flag. One pine burned out, with 20 already dead and one harvested. All 111,200 tree samples and 8,192 ash pairs matched the editor. The harvest clock varied between trials.

### Measure waiting for heat

Use profile-exchange on the unfilmed, uncut forest trial. Run check_forest.py as above before `python3 check_exchange.py game-directory`. Pairs alternate immediate then queued, queued then immediate. With a queued read, the completed packet stays on the GPU over presentation. The next tick collects it before writing the trace, updating water or advancing fuel. Capture and direct transfer reads also force collection. The final group collects before completion.

STAND data times the initial call. For queued samples add the wait in exchange.csv. Skip eight warmup pairs and sixteen pairs with a separate forced ash readback. On this Mac, immediate groups measured 8.167 ms median and 10.730 ms p95. Queued plus collection measured 2.128 ms median and 2.362 ms p95. All 376 retained pairs improved, with 74.49% median paired reduction in time inside those CPU calls. Work can overlap the host or move into other calls. This does not measure GPU cost, frame time or throughput. The paired trial reproduced the uncut tree and ash files byte for byte. A different new sapling appeared outside the fixed cohort.

### Give the crew limited time

On the eastern forest cut, add a preparation file with an integer from 0 through 180 game seconds in multiples of three. The crew starts on the order immediately. The original stand and wind replay wait for that duration, then advance even if the logs are still there. The wood counts as fuel until pickup. The first loss of fuel cancels the order on the next host update.

With a 135-second head start the lumberjack collected two logs after 207.6 game seconds. That was 72.6 seconds on the fire clock. The logs reached the flag at 87 seconds. One pine burned out. With zero lead the order was cancelled at 85.2 seconds and 48 burned out. These are measured native schedules. Work times vary. Neither trial models worker injuries or ignition of carried logs.

Run `python3 harvest_clock.py original.timber early-folder late-folder pickup-study forest-replay clock-data.js` with the exact trial timings. It verifies the two archives and their full traces against the editor, then exports the anonymized trip and fire counts. For other timings use check_forest.py with the matching pickup tick.

### Resume the forest with a live plume

Add save-incident to the uncut lower forest at weather-start 240, with no film, profiling, cutting order or traffic. Run once, then load a disposable copy of incident.timber in a new game process with the same settings. Use `python3 check_forest_resume.py original.timber uninterrupted-folder stop-folder resume-folder editor-replay-folder`.

The first process captured step 1408 (211.2 game seconds). It took 91.28 ms inside the capture callback in this run, excluding the host archive write. The 13,913,109-byte packet included 512 owner slots, the 20 prior death flags, terrain, heat, smoke, pressure, wind identity, tagged ash and 140 fuel states. A further 20 pines had already burned out and 20 were burning. Restarting reproduced all 112,000 tree observations, 8,192 ash pairs and all 48 new deaths at their original steps. The two final fire records matched exactly. Other settlement changes, including new saplings, remain outside the frozen roster. This is a controlled export at a tick boundary and does not cover arbitrary autosaves.

### Checkpoint copy cost

Capture now sizes a single output array and writes the solver after its owner header. Loading reads an array segment of the decoded packet. Neither operation requires a second whole solver packet. This keeps the exact format. GPU staging arrays, the base64 string and the archive itself still cost memory.

To measure the solver, decode LivingWindV1 from the forest incident locally, omit its 8,744-byte owner header and put the remaining 13,904,365 bytes in AIR_OUTPUT/checkpoint.bin. Run GroveSaveStudy.Run. The study checks all 24 captures against the input, plus a prefixed capture and reload. Discard the first three samples. The original editor median was 7.96 ms and the direct writer measured 4.55 and 4.54 ms in separate runs. This measures capture on an idle GPU. The editor thread allocation counter returned zero even for large allocations, so no measured heap reduction is claimed.

A second native save produced an identical 13,913,109-byte packet. The single native callback measurements were 91.28 ms before and 23.90 ms after the change. They include encoding. They are not a distribution of end-to-end save times.

On one restart a native pine died at step 1396 and was dead in the live checkpoint at 1408. Timberborn replaced it with a new sapling before the end of the resumed run. Matching by tile alone incorrectly reported a changed death. The verifier checks the retired identity against the original death, zero remaining fuel and absence from the entire final registry. The original fire record still matched the uninterrupted run exactly. With a fresh copy of the aftermath, verify-scars retired that one exhausted record and loaded 49 other scars. The sapling had growth 0.000325501 and only 0.00455701 fuel, with no inherited damage. Supply the reload folder as the last argument to check_forest_resume.py to verify those values.

### Send the measured crews to the pond

This is a staged replay. No game launch or installation is necessary. The two controls reuse the logs and traces from the [isolated forest](../forest/README.md) with the river sources off. Use a fresh output directory each time.

1. Run `bun scripts/qa/native/check.ts` on the idle Mac. The printed native directory contains the movement histories.
2. Run `python3 -B scripts/qa/field/crew_pond.py prepare NATIVE OUTPUT`. The 36 plans use the first 1, 2, 3, 5, 10 or 30 arrivals on the 23-tile course. Dispatch is at tick 11, 61 or 111. The first flame appears at tick 11. This assumes a shorter order preserves the first arrivals. It does not move workers across a settlement or simulate returning surplus goods.
3. Run `WILDFIRE_POND_TRACE=/absolute/path/to/OUTPUT dotnet test tests/Wildfire.Timberborn.Tests --filter FullyQualifiedName~NativePondTests`. NativeWaterPatch supplies single columns, raising the ten wall floors to 5. The original terrain feeds soil. A delivered unit adds 0.2 depth to tile 299 through the native change service on the following tick. The installed task queue runs both water substeps and the soil tasks synchronously. The two graphs read the previous snapshots. Evaporation modifiers go back to water, then updated depth goes back to soil. The test requires no escape outside the six pond cells.
4. With the editor and game idle and the QA lock free, use the UnityBatchmodeProject in batch mode with graphics. Set AIR_OUTPUT to the absolute OUTPUT directory. Call `Wildfire.Playground.GroveForestStudy.ReservoirPlans` with the log at OUTPUT/run.log. Every case uses the same 800 wind samples and ignition. This includes two reference runs, six crew controls, the single and steady deliveries and 36 response plans.
5. Create a new FOLLOW folder with the same forest.csv and wind.csv. Copy roots.csv and pond.csv into matching subfolders for single, plan0 and plan12. Set AIR_OUTPUT to FOLLOW. Use `Wildfire.Playground.GroveForestStudy.FollowDryPond` with the log at FOLLOW/run.log. Only the dried-out one-unit cases still burned. Hold the final wind for 800 further ticks. No weather forecast is implied.
6. Run `python3 -B scripts/qa/field/crew_pond.py audit NATIVE OUTPUT FILLED HELD FOLLOW docs/research/grove/delivery-data.js` using the original two isolated game trial folders. The checker matches both complete tree and ash traces byte for byte, checks live root arrivals, verifies water volumes, checks identical schedules and matches the prefixes of the longer burns. At the filled pond, 59 of 81 volume samples matched exactly, including the initial zero. The largest difference was 0.00000275 tile volumes rounded up. All 81 dry control samples matched exactly.

The measured inputs stop at 800 ticks. The longer run is an explicit constant-wind sensitivity check. Standing roots were observed as moist or dry. The simulation does not scale root uptake by the continuous soil level.
