# Wildfire adaptive music findings

The [current in-game arrangement](README.md) uses IncidentMixer. These measurements describe its predecessor.

1 January 2027 · Score prototype at `12730e337cd7b4024a02570047638fe580ca36ff`

**Keep musical timing independent of game frames.** The existing C# passage selector and renderer were inexpensive in an isolated benchmark. The main unknown is the cost of the complete Unity integration during a busy settlement. Profile that before adding threads or optimizing the mixer.

## Original baseline

- The score branch uses one active passage and a second during a transition. `FireMusic` checks for music files at startup and loads the PCM data on a worker. Each update reads an existing active-cell count and pending event flags. `FireScore` requests a passage. The streaming callback in `ScoreTransport` owns the playheads and blends passages without waiting on the game thread.
- The older runtime format has four fire loops and a one-shot relief ending. A switch uses the second bar of a two-bar pair as a pickup. The selector holds reductions for three seconds and requests relief after two seconds without fire. These are prototype defaults.
- The newer *Second Wind* arrangement has 19 editable REAPER tracks. Its 60-second loops are three alternative fire intensities (Embers, Spread, Canopy) and an independent Wardens overlay. They are a different arrangement from the runtime pack. Each loop repeated exactly in a three-pass offline check. In REAPER, Spread plus Wardens matched the summed sources sample for sample over three passes. Live switching of these layers remains untested.

## Offline measurements

Mac arm64, .NET SDK 10.0.101, Release, tiered compilation disabled. Source files were checked against the commit above. Original run and a repeat from the archived harness on the same machine are shown below. Each row summarizes three measured rounds after two warm-ups.

| Run | Mean per decision and publication, range across rounds | 99th percentile per render, range across rounds | Slowest buffer |
| --- | ---: | ---: | ---: |
| Original | 5.59–5.72 ns | 4.58–4.71 µs | 21.25 µs |
| Repeat | 5.67–5.68 ns | 4.54–4.62 µs | 18.62 µs |

Both measured loops allocated **zero managed bytes on the measured thread** in every round. Startup, file loading, Unity calls, other threads, garbage collection pauses under load, and the proposed multistem mixer fall outside this measurement.

- Each control round ran 2,097,152 calls to `FireScore.Advance` with precomputed cell counts and events, published the requested passage and read it back. Control and rendering ran sequentially on one thread. This isolates the algorithms and does not exercise thread contention.
- Each render round timed 16,384 calls to `ScoreTransport.Render` with a reused 512-frame stereo buffer at 48 kHz. Requests alternated between Spark and Crisis every 120,000 frames, using the Embers and Canopy recordings. Spread was loaded but never requested in the timed render. This test exercises ordinary playback and two-passage crossfades.
- 512 frames span 10.67 ms at 48 kHz. This is the duration of the whole buffer, shared with the rest of the audio system. The live buffer size and available headroom still need measurement.

The local archive under `wildfire/artifacts/wildfire-music/Score-timing-2027-01-01/` contains the original harness, source snapshot, checksums and run logs. Its input paths point to the local Second Wind recordings. From that directory on the original Mac, run

```sh
shasum -a 256 -c Inputs.sha256
DOTNET_TieredCompilation=0 dotnet run -c Release --project Timing.csproj -p:NuGetAudit=false
```

## Recommended first integration

1. Keep simulation rules in the simulator. The Timberborn adapter can publish existing aggregate values for fire, wind, smoke, warden effort and, eventually, contamination. Start with 4–10 updates per real second for continuous values. Preserve brief events such as ignition until consumed. Avoid scanning the map or iterating beavers for music.
2. Keep the director small. Smooth noisy inputs, require different thresholds for entering and leaving a state, and let danger rise faster than it falls. Publish one coherent snapshot without blocking. Keep Unity object access, pause handling and native music volume control on the main thread. Use workers for loading and decoding.
3. Let one audio clock control all playheads. Keep the callback free of locks, allocation, logging, file access and game object calls. If a fresh decision arrives late, continue the current phrase and take the next suitable boundary. A dedicated director thread is unnecessary until profiling suggests otherwise.
4. Keep all 19 tracks for editing. Start with one fire loop plus the independent response. If finer control earns its cost, try six synchronized stems for woodblocks, smoke, wind, fire, inferno and wardens. Six resident 60-second stereo stems at 48 kHz require about 132 MiB as float32 or 66 MiB as PCM16, before overhead and extra variations.
5. Keep 6/8 at 96 dotted-quarter beats per minute, independent of game speed. One beat lasts 625 ms, one bar 1.25 s and a four-bar phrase 5 s. Try wind accents on beats, percussion on bars and longer melodic changes on phrase boundaries. Protect the final decay when the fire subsides. Test a flare-up during apparent containment.

## What to measure next

Target under 0.05 ms of main-thread music work per update and zero recurring managed allocations. Treat both as goals. Measure the complete update in Timberborn, including startup, mixer lookup, and `ScorePlayer.DuckNative`, which currently refreshes the native audio source list each active frame to handle weather changes. Compare music on and off in the same busy settlement. Check frame-time spikes, audio underruns, callback deadlines, memory, pause and speed changes, weather, save loading, containment, reignition, unload and restoration of native music.

## Design references

- [Unity audio clock](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AudioSettings-dspTime.html), [streaming clip callbacks](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AudioClip.Create.html) and [main-thread API restrictions](https://docs.unity3d.com/6000.0/Documentation/Manual/async-awaitable-continuations.html).
- [Winifred Phillips on combining layers with musical sections in Sackboy](https://www.gamedeveloper.com/game-platforms/hybrid-horizontal-vertical-structure-for-game-music-composers-from-spyder-to-sackboy-gdc-2021-) and [Audiokinetic on transition timing](https://www.audiokinetic.com/download/documents/WwiseProjectAdventure_en.pdf#page=170).
