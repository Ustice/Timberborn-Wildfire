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
