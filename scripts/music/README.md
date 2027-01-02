# Wildfire music

[Adaptive music findings, timing measurements and integration plan](ADAPTIVE-MUSIC.md)

## Reuse the playback engine

[Counterpoint](https://github.com/Ustice/Counterpoint) is the standalone MIT-licensed .NET library behind the layered player. Its preview package includes the mixer and stereo WAV reader. The [Wildfire adapter](../../src/Wildfire.Timberborn/Audio/IncidentMixer.cs) shows how to map gameplay to sections, layer levels and endings. [Conduct Embers on the Wind in a browser](https://ustice.github.io/Counterpoint/). The authoring kit below is separate.

[Counterpoint.targets](../../build/Counterpoint.targets) downloads the [pinned NuGet package](https://github.com/Ustice/Counterpoint/releases/tag/v0.1.0-preview.1) once per intermediate build directory, checks its SHA-256 and embeds its four C# files privately. The game never downloads the engine. No extra mod or DLL is required. Engine development and unit tests live in Counterpoint.

Run `dotnet test tests/Wildfire.Music.Tests -c Release` to exercise the adapter and the shipped music without Timberborn. For an offline engine import, pass `-p:CounterpointPackage=/absolute/path/to/Ustice.Counterpoint.0.1.0-preview.1.nupkg` to the build or test command. The same checksum applies. To upgrade, review the release, update its version and digest together in the targets file, and run the portable and native music tests.

## Sharing and remixing

The original score, musical arrangements and recordings are available under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). See [license scope and attribution](../../NOTICE.md#music-license). Copy this credit and add what you changed when sharing a remix.

> “[Embers on the Wind](https://github.com/Ustice/Timberborn-Wildfire/tree/main/scripts/music)” by Jason Kleinberg (Ustice), licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

The [MIT License](../../LICENSE) covers the build scripts. Timberborn’s music remains with the game.

## Build the music locally

Download the [Embers on the Wind source kit](https://github.com/Ustice/Timberborn-Wildfire/releases/tag/music-embers-1.0) and unpack the named music ZIP. The automatic GitHub source archives contain the mod repository. Only the music ZIP includes all 193 individual recordings. Use Python 3 with NumPy. In the extracted `Embers` directory run

```sh
python3 build.py Original --check
```

This rebuilds the 11 WAVs and cue table from playtest 0.1.0.337 and verifies every file against its SHA-256 digest. It also creates an optional REAPER preview. No Timberborn audio or game installation is needed to build the score.

To try a remix, edit the `Wood` row in the `Embers` section of `Second-Wind/Score.json`. Swap the first `slow` and `walk`, then run `python3 build.py Remix`. Only `Music/spark.wav` should change. Use a fresh output folder each time. REAPER project edits are independent of the scripted game mix.

## Embers on the Wind in Timberborn

The [player pack](../../src/Wildfire.Timberborn/Data/Music) ships in the mod’s Music folder. Adjust Timberborn’s Music slider to balance both soundtracks against the settlement. No authoring tools are required for playback or packaging.

To regenerate the pack from the original local Crown-Fire sessions, use Python and NumPy in a fresh output directory.

```sh
python3 scripts/music/pack.py /path/to/Crown-Fire artifacts/score/Music
```

For a local swap, replace the installed `Music` directory beside `manifest.json` while Timberborn is closed. Remove it to revert to ordinary music. The pack contains original recordings and a table of timing marks. The game plays its own soundtrack.

- The four fire passages last 60 seconds each. After a short entrance they share one continuous clock. The mixer checks requests at 1.25-second bar boundaries and crossfades for half a bar. Time acceleration does not change the tempo.
- `wardens.wav` fades in for Warden operations or bucket deliveries and includes the wordless calls. A crew that joined the music earns `exhale.wav` at containment. A new flare can interrupt the ending.
- `bank.wav` sits underneath ordinary weather. `dry.wav` colors drought. A badtide brings in a little of `taint.wav`. A settlement with tainted ash soil candidates gets the full layer and a 15-second ending instead of 7.5 seconds. This is a settlement-wide proxy for contamination.
- `entry.wav` starts the layered pack. The native player keeps running while its level falls. `cues.tsv` provides optional track name, frame count, frame position and direction (relative to the native piece). Close matches guide fade duration. Unknown tracks and gaps use timed fades. Building and crisis requests use a faster handoff. Nothing seeks or replaces a native clip.
- The pack occupies about 74 MiB on disk and 148 MiB decoded. `FireMusic` loads it on a worker. `IncidentMixer` publishes section and layer requests. Counterpoint reads them at musical boundaries and renders stereo on Unity’s audio thread. The game update reads existing counts, response flags and weather. There is no extra grid scan or GPU readback for music.

## Earlier five-file arrangement

The long arrangement uses a five-file pack. The four active loops are 50 seconds each, with a 40-second one-shot ending. Each loop is 40 bars in 6/8 at 96 dotted-quarter beats per minute. Keep the complete PCM files intact, including the overlap at each wrap. The full four-minute listening mix is separate from the pack.

The audio thread reads the requested intensity on the second bar of each pair. It blends in the bar before the next passage’s saved position, completing the change on the following downbeat. A later request waits for the next pickup. The ending uses a short release before its opening chord and can be interrupted. After the ending, the next incident starts fresh.

## Audition the original sketches

Run `bun scripts/music/preview.ts /path/to/listening-copies` with these five MP3 files in that folder.

- `Embers-on-the-Wind.mp3`
- `Millrace.mp3`
- `Smoke-Over-Willow-Bend.mp3`
- `Loose-Peg.mp3`
- `Reed-Call.mp3`

Open the generated `Wildfire.html` in a browser. It contains the recordings and runs offline. Choose a stage and enable **Loop stage** to hold that intensity. Switch themes to hear the same moment. The final section starts at 40 seconds and has a longer tail in *Embers*. The workshop buttons work with or without music.

These are original Sound sketches. We matched playback levels and faded the tail of *Smoke Over Willow Bend*. The player auditions cuts of full performances. Each track has its own pulse. The cuts have short edge fades and may interrupt a musical phrase. The five-file pack above uses its own aligned loop points.

## Alternate local packs

Omit `entry.wav` to use the earlier player.

| File | Format |
| --- | --- |
| `Music/spark.wav`, `spread.wav`, `building.wav`, `crisis.wav` | Stereo PCM16, 48 kHz. Whole multiples of 2.5 seconds up to 60 seconds each. |
| `Music/relief.wav` | Stereo PCM16, 48 kHz. Once per containment, up to 60 seconds. |
| `Music/theme.wav` | Original sketch fallback when `spark.wav` is absent. 48 kHz stereo PCM16, 41–60 seconds. Spark, spread, building and crisis start at 0, 10, 20 and 30 seconds. Relief runs from 40 seconds through the end. |
| `Music/accident.wav` | Optional 48 kHz stereo PCM16, 0.1–8 seconds. Omit for no workshop cue. |

Swap the files before loading the settlement. No recompilation is needed for a new performance in this format. Missing theme files leave the normal score alone. Malformed packs disable the score for that session.

The score follows the existing settlement-wide burning fuel count, independent of camera range. At four cells the music shifts to spread, at twenty to crisis. Building ignition raises intensity for ten seconds. The shipped pack omits the optional workshop cue. After two seconds without fire the score requests relief at a musical boundary. These are listening defaults and use unpaused real time. All rules are in the Timberborn adapter. Nothing is written to a save.

## Verification

Run `dotnet test tests/Wildfire.Timberborn.Tests` against the installed managed assemblies. The tests cover file format, sample-accurate repeats, callback boundaries, changing requests, escalation, cooldown, containment, re-ignition and native level restoration. Reserve a QA session for live playback. Check music volume and mute, a weather change during a fire, pause and resume, a saved active fire, containment and unloading. Confirm native music returns and no extra voices remain. Use a copied save and the shared QA lock.
