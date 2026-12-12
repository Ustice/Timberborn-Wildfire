# What the existing grid costs

The next experiment should use small active volumes. The existing shader visits the whole grid even when no cell is burning. Compare identical local geometry and wind in a bounded domain before spending time on a world-scale pressure solver. Measure the seam between adjacent volumes separately.

## Measurement

Apple M2 Pro, 32 GiB unified memory, Metal, Unity Editor 6000.3.6f1, 2026-12-11. [GridCost](../../src/Wildfire.Unity/UnityBatchmodeProject/Assets/Editor/GridCost.cs) uses the existing shader and batch runner bindings. It repeatedly dispatches the same first step in empty air or with one dry solid burning cell. The 100 × 50 × 34 dimensions correspond to the captured site's horizontal size and observed open column ceiling. These runs isolate the grid from terrain, buildings, native tick scheduling and rendering. An empty dispatch measures the cost **if dispatched**. It does not establish what an idle game spends.

Each case has five warmups and 30 measured samples. Timings exclude compilation, uploads and allocation. We time host binding and submission, then copy the append counter and wait for its four bytes. The latter includes outstanding GPU work, queueing and synchronization. Neither number isolates GPU execution. The four-dispatch variant reads the counter once after four identical steps and divides elapsed times by four. There is no state evolution or readback of the full visual field. We checked the center state after each case. Empty input produced no events and burning input produced seven.

Times in milliseconds per dispatch. Submit and wait columns are medians for one source with one dispatch per readback. The last column amortizes the readback over four dispatches with one source. [Raw results](grid-cost.csv) include every sample.

| Grid | Buffer MiB | Empty total | Burning total | Submit | Wait + count | Burning batched |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 32 × 32 × 16 | 1.56 | 1.20 | 1.11 | 0.025 | 1.071 | 0.66 |
| 100 × 50 × 34 | 16.21 | 5.47 | 5.45 | 0.022 | 5.426 | 5.33 |
| 256 × 256 × 24 | 150.00 | 45.62 | 45.67 | 0.051 | 45.626 | 45.60 |
| 256 × 256 × 32 | 200.00 | 60.82 | 61.05 | 0.109 | 60.951 | 60.73 |

The adapter's [two-million-cell limit](../../src/Wildfire.Timberborn/Runtime/TimberbornAutoDispatchPolicy.cs) excludes the 32-layer stress case at 256 × 256. Do not interpret its time as a game frame time. Test hardware, render load, scheduling and concurrent simulations all matter.

## Memory

The harness reserves 100 bytes per cell in GPU buffers plus 124 fixed bytes for these cases. Two cell buffers use 8 bytes per cell, two transport buffers use 8, visual output uses 16, companion and target/slot identities use 12, incoming changes use 16 and append capacity uses 40. The last two account for 56% of this budget. A compact change queue is worth investigating independently of sparse air. Preserve overflow reporting and the guarantee that no confirmed consequence is lost. These are requested payload sizes, excluding graphics driver overhead, CPU mirrors, readback, native storage and rendering. They are not peak resident memory measurements.

## Presentation and tooling

Use the Folktails Campfire's Fire attachment as the close-range reference. The installed Buildings assembly's Fire component obtains a runner from ParticlesCache and registers a speed multiplier. ParticlesRunnerCreator also registers the nonlinear animation multiplier. ParticlesObject applies a multiplier to the initial simulation speed. Avoid multiplying speed by the game clock a second time. Confirm visible timing at pause and fast-forward in a future visual pass. The [wind check](native-water-and-fire.md) tests force settings only.

Native ObjectViewer and ObjectSelector provide inspection. The installed Good Statistics sampling assembly includes global and district good histories. Neither inspection established a tick-aligned water replay. The standalone editor and narrowly scoped capture component were enough here. There is no new Lab or Workshop dependency.

## Repeat from the repository root

Use a licensed graphics-capable editor. The generated sample CSV contains elapsed milliseconds per dispatch. Compare medians of the paired sum, since medians of the components need not add up.

```sh
mkdir -p artifacts
export WILDFIRE_FIXTURE="$PWD/artifacts/ignition.json"
export WILDFIRE_BENCH="$PWD/artifacts/grid-cost.csv"
dotnet run --project src/Wildfire.Cli -- --scenario=single-ignition --export-fixture="$WILDFIRE_FIXTURE"
"/Applications/Unity/Hub/Editor/6000.3.6f1/Unity.app/Contents/MacOS/Unity" \
  -batchmode -quit -projectPath "$PWD/src/Wildfire.Unity/UnityBatchmodeProject" \
  -executeMethod Wildfire.UnityBatchmode.GridCost.Measure -logFile "$PWD/artifacts/grid-cost.log"
```
