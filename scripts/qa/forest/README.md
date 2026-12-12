# Forest drill

This local Mac playtest runs in Timberborn with a disposable Folktails settlement. From the wildfire-next checkout, with Steam running and Timberborn and the Unity editor closed, run

```sh
bun scripts/qa/forest/play.ts
```

Accept Timberborn’s usual mod prompt. The drill loads a private copy automatically. Leave the terminal open. Choose no cut, east or north on the paused panel, then start the trial. The exclamation mark shows the spark. If you mark a tree, Timberborn selects a lumberjack and the fire clock waits for the two logs to leave the ground. The spark comes six game seconds into an eight-minute weather replay. The normal speed controls still work. Finish review closes the game, saves the trial results locally and returns the original mod. Quitting the game earlier also restores the installation and leaves an incomplete trial.

The default weather starts 240 seconds into the recording. Pass a different offset from 0 to 240 in 30-second increments to try another forecast. For example, `bun scripts/qa/forest/play.ts 210` moves the start 30 seconds earlier. Each invocation uses a separate copy. There is no general save picker or Workshop build.

## Fixture and scope

The Mac mini has two private inputs under the ignored directory `artifacts/grove/drills/input`. Keep forest.timber local. The launcher accepts only the identified test archive. Build field with the Unity editor’s Wildfire.Playground.FieldBundle.Build and AIR_OUTPUT set to that input directory if the shaders change. The launcher compiles FieldProbe for one new save name. It needs Bun, .NET 10, the Mac Steam installation with the experimental saves folder and the existing Wildfire development mod enabled.

This is a fixed 32 × 16 stand with an initial roster of 120 living and 20 dead pines. It uses the original growth, terrain and measured weather. New saplings, other species, worker injury and carried log fires are outside this test. The ash tag identifies the starting pine. It does not poison the soil. Preparation time is unlimited up to the fixture timeout. The [timed order study](https://ustice.github.io/Timberborn-Wildfire/clock.html) covers what happens when the fire does not wait.

## Recovery and evidence

Each run lives in its own QA-Wildfire folder under `artifacts/grove/drills`. The terminal prints the path before starting. It includes the copied settlement, build, game log, screenshots, per-tick traces and the final aftermath.timber when completed. The shared build-deploy lock records the launcher PID, name and hashes of both installations. The original mod is moved intact to the trial folder while Timberborn runs. It must match the recorded hash on return. Avoid editing the installation or launching other saves during the drill.

If the launcher was forcibly stopped, quit Timberborn, confirm the launcher is gone and run `bun scripts/qa/forest/play.ts restore QA-Wildfire-…` from the same worktree, using the full trial folder name. Recovery refuses a foreign lock or changed installation.

Generate the matching editor replay with GroveForestStudy.Windows and the forest.csv and wind.csv inputs. To verify a completed run use `python3 -B scripts/qa/field/check_forest.py artifacts/grove/drills/input/forest.timber TRIAL_DIRECTORY EDITOR_OUTPUT/start-240`, substituting the chosen offset. Run the launcher tests with `bun test tests/forest-session.test.ts`.
