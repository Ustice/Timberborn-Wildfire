# Counterpoint

Counterpoint mixes adaptive music in a stereo audio callback. A game chooses a section and sets the level of each layer. The mixer applies the latest request on a bar boundary, keeps loops in phase and lets a new request interrupt the ending.

The library targets .NET Standard 2.1. It takes decoded stereo samples and writes to your buffer. You supply the recordings and the audio device. There are no Unity or Timberborn references, audio assets or other package dependencies.

## Import the preview

From the Wildfire repository root, build with the .NET 10 SDK.

```sh
dotnet test tests/Ustice.Counterpoint.Tests -c Release
dotnet pack src/Ustice.Counterpoint -c Release -o artifacts/counterpoint
```

From a separate project, point the .NET CLI at the folder containing the local package. You can also reference the library project directly in a checkout.

```sh
dotnet add package Ustice.Counterpoint --version 0.1.0-preview.1 --source /absolute/path/to/artifacts/counterpoint
```

## Try an offline transition

Use a .NET 10 console project. Put four stereo PCM16 WAV files in the working directory, all at 48 kHz. At 120 BPM in 4/4 a bar is 96,000 stereo frames. Each loop must contain a whole number of bars. Align their downbeats and use compatible keys and harmonies. The ending plays once and can have any positive length.

```csharp
using Ustice.Counterpoint;

const int rate = 48_000;
const int bar = 96_000;
float[] Read(string name) => StereoWave.Load(name + ".wav", rate);

var score = new ScoreMixer(bar,
    sections: [Read("Quiet"), Read("Full")],
    ending: Read("Ending"),
    layers: [new Layer(Read("Rhythm"), fadeFrames: bar)]);

var buffer = new float[bar * 2];
score.Play(0, [0f]);
score.Render(buffer);              // First bar, no rhythm
score.Play(1, [1f]);
score.Render(buffer);              // Crossfade and bring in the rhythm
score.Resolve([0f]);
do score.Render(buffer); while (!score.Finished);
Console.WriteLine("Ending complete");
```

This renders silently and reuses the same buffer. For live playback call `Render` from your host's audio callback with its output buffer. Call `Play`, `Resolve` and `Stop` from one control thread as game state changes.

## Timing and ownership

- Use one fixed sample rate and tempo per mixer. Frames per bar equal sample rate × 60 × beats per bar ÷ BPM. Use an integral result. The engine does no resampling or tempo matching.
- Load off the audio thread. `StereoWave.Load` and `Read` validate stereo PCM16 and the expected sample rate. For external content, set a suitable `maxFrames` before decoding. You can also provide interleaved left/right float arrays directly. Keep them unchanged during playback.
- Sections are zero-based. Provide one gain from 0 to 1 per layer, in constructor order. A request snapshots all gains. Set an optional `introFrames` when starting to play that many frames from the supplied intro. A layer with `playDuringIntro` and a positive gain accompanies it once at full level. The shared bar clock starts after the intro.
- Sections crossfade over half a bar by default. Layer gain moves by one unit over `fadeFrames`. Layers follow the shared clock unless `restartOnEntry` is enabled, in which case they restart after fading to zero. Use `Fades` to adjust transition, attack, intro and ending times in frames.
- `Resolve` starts the ending at the next bar. A layer heard during a main section can add an `endingAccent`. Supply `extraFrames` to sustain layers after the ending recording. The release defaults to one bar. A new `Play` can interrupt an ending. `Finished` stays true after completion until playback starts again. `Stop` requests silence at the next bar without an ending.
- One audio thread calls `Render` with an even number of floats. It overwrites the entire buffer, including silence, without locking or allocating. A changed request allocates a snapshot on the control thread. The output is clamped to ±1. Leave headroom in your recordings.

## Use in Wildfire

Wildfire compiles the same sources privately into its game adapter. This keeps the two-assembly mod layout and avoids conflicts with other mods that might import Counterpoint. Its layered score runs at 60,000 frames per bar. Wildfire supplies the gameplay rules, intro timing, weather and response layers, and transitions to the game's own music. Earlier five-file packs retain their separate phrase-based player.

Counterpoint code is MIT licensed. The license is included with the package. Music is licensed independently.
