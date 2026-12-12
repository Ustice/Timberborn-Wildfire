# A roof that changes the plume

Use **24 warm-started pressure iterations** for the first tree. Keep the simple solver as a control. Test active regions next (#50). Compare a plume crossing a region boundary with a larger continuous reference before trusting seams. A local pressure solve can introduce an artificial wall.

## What a player could notice

At ten seconds, opening a one-tile-wide slot in a shelf changed the smoke above roof height from 0.289 to 1.540 units with pressure, versus 4.108 to 4.985 without. Six units were emitted. This inventory includes smoke that went around the edges. It cannot measure flow through the slot. The projected plume fans out under the roof. With an impermeable partition both solvers kept the upper room clear, but without pressure smoke collected in a dense strip (peak 52.93 versus 0.337 on the fine grid). Conservation alone would miss that failure.

First-order upwind transport diffuses the plume. The velocity predictor includes drag, deterministic perturbation, buoyancy and speed limits. Pressure reduces divergence without eliminating it. Units are illustrative. The channel approximates the [probe](../native-water-and-fire.md) walls and divider with synthetic wind and a nearby source. All pairs share geometry and forcing. No native wind replay, water, combustion or exposure calculations yet.

## Cost and stability

Apple M2 Pro, Metal, Unity 6000.3.6f1. Median elapsed milliseconds per step over 30 windows per setting. Each window covers 80 steps after five warmups and a reset, synchronized by reading one gas cell every four steps. Includes waits and excludes rendering, full diagnostic downloads and allocation.

| Grid | Peak simulation buffer payload | No pressure | 8 | 24 | 64 |
|---|---:|---:|---:|---:|---:|
| 32 × 24 × 16 | 0.844 MiB | 0.060 | 0.105 | 0.174 | 0.345 |
| 64 × 48 × 32 | 6.750 MiB | 0.104 | 0.219 | 0.417 | 0.941 |

The solver preallocates 72 bytes per cell including diagnostics. Each preview adds 8 bytes per cell and a 576 × 432 RGBA target. Counts exclude driver overhead and CPU copies. The [previous grid](../grid-cost.md) needed 150 MiB and 45.60 ms per step at 256 × 256 × 24 with four steps per fence. Workloads and resolutions differ so a direct speedup claim would be misleading.

Fine vent inventory at 8, 24 and 64 iterations was 1.463, 1.540 and 1.548 [with pressure carried forward](warm.csv). [Starting from zero](cold.csv) gave 2.567, 2.066 and 1.785. At 24 warm iterations the coarse grid gave 1.601. Iteration agreement in this case is stronger than resolution agreement. Recheck both when combustion feeds back into the plume.

All 480 checkpoints passed mass and wall checks. Maximum absolute relative smoke balance error was below 0.00027%. A repeat warm run matched every reported field except timing. This covers one Mac only.

## Reproduce

Open the [Unity project](../../../src/Wildfire.Unity/UnityBatchmodeProject) and choose **Wildfire → Air laboratory**. Reset restores scene wind. Step advances 25 ms. A unit cube emits heat and smoke for six seconds. The domain spans 16 × 12 × 8 tiles, Y up.

Export AIR_OUTPUT to an existing absolute directory and set editor to the Unity executable. From the repository root run

```sh
"$editor" -batchmode -quit -projectPath "$PWD/src/Wildfire.Unity/UnityBatchmodeProject" \
  -executeMethod Wildfire.Playground.AirStudy.Run -logFile "$AIR_OUTPUT/study.log"
```

Set AIR_COLD=1 for the cold study in a separate directory. For video use Wildfire.Playground.PlumeCapture.Run instead. Allow 1.2 GB for raw frames. Run [encode.sh](encode.sh) with bash inside the capture directory on macOS with ImageMagick, Helvetica and FFmpeg. Use a directory named air and copy [status.html](status.html) to its parent. The earlier replay link expects channel.html alongside it. The board displays recorded warm study numbers.
