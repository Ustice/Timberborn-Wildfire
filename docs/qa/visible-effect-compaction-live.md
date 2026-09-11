# Visible-effect compaction and populated-map timing

Gameplay source **`965f1cc`** replaces procedural draws for every map cell with GPU-generated lists of visible flame, smoke and steam cells. The existing smoothing pass appends cell indices using the same visibility thresholds as the vertex shaders, including smoke's 1.35 presentation gain. Fading effects remain visible until their original cutoff. GPU count copies set indirect instance counts; each instance contains the original tongue or puff vertices. No CPU visibility readback or simulation rule change was added. New smoothing buffers are explicitly initialized to zero.

The previous renderer submitted 276 vertices per cell per frame, including invisible cells: **234,012,672 vertices** on the measured map. A temporary counterfactual suppressed only the three draw calls while retaining smoothing. It isolated a substantial rendering contribution to synchronous GPU readback stalls. That counterfactual was removed before the final candidate and was never committed.

## Controlled native measurement

Timberborn `1.1.2.4-52e959e-xsm`, macOS / Apple M2 Pro, 192×192×23 cells, 7,088 native entities and **233 living beavers**. The original save contains 237 beaver entities, including four already dead. A disposable copy of the existing Federation of Beavers colony loaded with the current test mod set; its absent legacy statistics dependencies were disclosed by the native load dialog. Original saves were preserved.

All three runs started from identical complete Wildfire snapshots and native inventories at tick zero. The default preset, enabled master control, 100% visual intensity and normal game speed were retained. Each sample contains 30 quiet dispatches with zero deltas. Timing excludes subsequent native delta consumption and runtime followups, so it is not whole-frame time.

| Installed variant | Step median | Step p95 | Step maximum | Readback median |
| --- | ---: | ---: | ---: | ---: |
| Original all-cell draws | 244.905 ms | 295.190 ms | 609.374 ms | 214.448 ms |
| Temporary no-draw control | 91.695 ms | 97.305 ms | 305.079 ms | 66.898 ms |
| Visible-cell compaction | 91.737 ms | 97.512 ms | 304.405 ms | 66.514 ms |

Compaction reduces the measured median step by **62.5%**, matching the no-draw control. Native paused screenshots showed approximately 32 FPS before and 60 FPS after; these are displayed samples, not a frame-time distribution. The remaining simulation/readback delay is still material and is not declared release performance acceptance.

## GPU and live visual checks

The licensed Unity `VisualCompactionProbe` executes the real smoothing shader, append buffers and indirect-count copies. It checks distinct flame/smoke/steam thresholds, fading, empty-frame counter reset, all 1,025 cells active without overflow, exact visible identities including the final partial thread group, and preservation of the argument buffer's vertex-count word. All checks passed. The complete native suite passed **1,905 tests**. All 45 deployed artifact hashes matched their rebuilt sources, including the effects bundle.

A copied active forest save loaded at tick 96 with visible flames and smoke, then continued to tick 116. A 15-second native recording shows the animated effects. There were no renderer initialization, shader, dispatch or runtime exceptions. The original 114 burning cells reconciled to 99 on load: 15 cells had lost their native fuel owner. Heat was retained in every changed cell; the exact metadata/fuel differences are recorded. This pre-existing world reconciliation prevents a claim of complete field equality against the historical forest source. Native inventories were exact on load.

Local evidence is under `qa-evidence/performance-2026-09-11/`: source provenance, baseline and counterfactual logs, installed hashes, `timing-comparison.json`, `compaction-probe.log`, native save receipts, `compact-forest96.png`, and `compact-forest-motion.mov`. The simulation compute shader is unchanged by this rendering fix.

Run the GPU probe with a licensed Unity editor, after closing other operations on the same Unity project:

```sh
/Applications/Unity/Hub/Editor/6000.3.6f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -projectPath src/Wildfire.Unity/UnityBatchmodeProject \
  -executeMethod Wildfire.UnityBatchmode.VisualCompactionProbe.Run \
  -logFile /tmp/wildfire-visual-compaction.log
```

These arguments are for the Unity editor. Timberborn was launched normally without arguments.

## Empty-source transport optimization

A subsequent shader change returns zero immediately from outgoing smoke and steam calculations when the decayed source is empty. The original result was already capped by that source; the change avoids searching candidate routes that cannot move anything. The full licensed shader suite passed all **50 tests**. All 45 rebuilt/deployed artifact hashes matched.

On the same populated-colony baseline, 30 quiet steps measured **50.772 ms median**, 56.420 ms p95 and 30.001 ms median readback. The first dispatch took 1,607.912 ms (1,580.913 ms readback), so startup compilation remains a separate cost. A warmed 30–60 interval measured 52.180 ms median but 260.868 ms p95: ticks 37, 47 and 57 had CPU-side spikes while GPU readback remained about 29 ms. Those spikes remain under investigation; this is not whole-frame performance acceptance.

The active forest loaded from the previous build's canonical tick-96 checkpoint. Its complete Wildfire snapshot matched exactly both on load and after 20 native ticks at tick 116, including fire, smoke, transport and consequence records. The cooled forest loaded at tick 348 with an exact complete snapshot; another 30 native ticks retained all fire and transport cells exactly, with zero heated or burning cells. Those smaller-map aftermath steps measured 16.420 ms median, 19.941 ms p95 and 21.122 ms maximum.

Evidence: `empty-source-shader-final.log`, `empty-source-parity.json`, `empty-source-timing.json`, `empty-source-forest-comparison.json`, and `empty-source-aftermath-comparison.json` in the same local evidence directory.

## Smoke diagnostics on demand

Native timing instrumentation identified another avoidable cost: `MarkUpdated` read both full-map atmospheric and material buffers and calculated smoke statistics every fire tick. Across 41 populated-colony ticks, this diagnostic path alone measured 42.505 ms median and 50.011 ms maximum. No garbage collection completed inside those instrumented reads, and the earlier 260 ms spikes did not reproduce; their exact cause remains unproven. The timing probe was removed before the candidate below.

`MarkUpdated` now invalidates cached diagnostics. An explicit diagnostic state request reads them once for the current binding/tick; repeated requests reuse the result. The fertilizer background service now reads only the initialized grid dimensions instead of requesting the entire QA state. Live verification caught that background caller in the first draft, which had merely moved the scan outside the measured fire step. That draft is not the accepted result.

The corrected candidate passed **1,906 native tests**, including a regression that failed on the original eager scan. All 45 deployed artifacts matched. In native 0–30 and 30–61 intervals there were **zero smoke diagnostic samples during ordinary gameplay**; samples occurred at the explicit endpoint QA requests. The measured step time outside GPU readback fell from 44.054/42.823 ms median in the instrumented intervals to **0.876/0.855 ms**. Total step medians were 64.548/63.891 ms; warmed p95 was 78.076 ms and maximum 88.712 ms. GPU timings varied between sessions, so these later runs must not be treated as directly interchangeable with the earlier 30 ms readback sample or as whole-frame measurements.

The complete populated-colony snapshot matched the preceding shader build on load and at tick 30. Active forest snapshots also matched completely on load at tick 96 and after 20 ticks at 116. Eight independent diagnostic checks against the native saved transport agreed, including 7,038 smoke cells, 4,989 source cells, 2,049 non-source cells, height layers 2–17 and peak smoke 7. No runtime/shader/dispatch errors appeared in the final session log.

Additional evidence: `telemetry-probe-results.json`, `telemetry-on-demand-red.log`, `telemetry-on-demand-final-native.log`, `on-demand-final-parity.json`, `on-demand-timing-comparison.json`, `on-demand-state-comparison.json`, `on-demand-forest-state-comparison.json`, `on-demand-forest96-diagnostics.json`, and `Player-on-demand-final.log`.
