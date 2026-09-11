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
