# Wildfire music prototype

## Audition

Run `bun scripts/music/preview.ts /path/to/listening-copies` with these five MP3 files in that folder.

- `Embers-on-the-Wind.mp3`
- `Millrace.mp3`
- `Smoke-Over-Willow-Bend.mp3`
- `Loose-Peg.mp3`
- `Reed-Call.mp3`

Open the generated `Wildfire.html` in a browser. It contains the recordings and runs offline. Choose a stage and enable **Loop stage** to hold that intensity. Switch themes to hear the same moment. The final section starts at 40 seconds and has a longer tail in *Embers*. The workshop buttons work with or without music.

These are original Sound sketches. We matched playback levels and faded the tail of *Smoke Over Willow Bend*. The player auditions cuts of full performances. Each track has its own pulse. The cuts have short edge fades and may interrupt a musical phrase. For a final mix, record bar-aligned loops and transitions once a theme is chosen.

## Local game prototype

The score is opt-in. This branch expects a `Music` folder inside a disposable Wildfire mod package. No audio ships with the code. Keep the active playtest install unchanged.

| File | Format |
| --- | --- |
| `Music/theme.wav` | 48 kHz stereo PCM16, 41–60 seconds. Spark, spread, building and crisis start at 0, 10, 20 and 30 seconds. Relief runs from 40 seconds through the end. |
| `Music/accident.wav` | Optional 48 kHz stereo PCM16, 0.1–8 seconds. Omit for no workshop cue. |

Swap the files before loading the settlement. No recompilation is needed for a new performance in this format. Missing theme files leave the normal score alone. Malformed packs disable the score for that session.

The prototype follows the existing settlement-wide burning fuel count, independent of camera range. At four cells the music shifts to spread, at twenty to crisis. Building ignition raises intensity for ten seconds. A confirmed workshop ignition can sound once per twenty seconds. Relief begins after two seconds without fire. These are listening defaults and use unpaused real time. All rules are in the Timberborn adapter. Nothing is written to a save.

## Verification

Run `dotnet test tests/Wildfire.Timberborn.Tests` against the installed managed assemblies. The tests cover file format, section boundaries, escalation, cooldown, containment, re-ignition and native level restoration. Live playback still needs a reserved QA session. Check music volume and mute, a weather change during a fire, pause and resume, a saved active fire, containment and unloading. Confirm native music returns and no extra voices remain. Use a copied save and the shared QA lock.
