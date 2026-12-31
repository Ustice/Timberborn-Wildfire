# Wildfire Validation Runbook

Choose validation that reaches the changed behavior. Portable contract tests, actual shader execution, and live game integration answer different questions. For a regression, keep the smallest reproducer and the check that detects it. Record build-specific results with the change.

## Portable checks

Use Bun, .NET 10 and Python 3. Run these commands from the repository root.

```bash
bun install --frozen-lockfile
bun run typecheck
bun run blueprints:check
bun run test:portable
bun run test:scripts
python3 -B -m unittest discover -s scripts/qa/baseline
python3 -B -m unittest discover -s scripts/qa/bell
python3 -B -m unittest discover -s scripts/qa/burn
python3 -B -m unittest discover -s scripts/qa/season
dotnet run --project src/Wildfire.Cli -- --scenario=single-ignition --layer=0
```

[Hosted CI](../.github/workflows/ci.yml) runs the portable checks on Linux, including the Python analysis tests and a deploy plan. These tests use synthetic data and require no colony saves. The game and Unity still need separate validation on each supported platform. `typecheck` generates the Prisma client before TypeScript checking. [Wildfire.Portable.slnx](../Wildfire.Portable.slnx) includes Core/CLI/compute-contract tests and shader test discovery, with no native Timberborn dependency. The portable command explicitly disables Unity execution so unavailable shader checks are visible as skipped.

Run relevant `bun test` files in [tests/](../tests/) for focused script behavior checks, or `bun run test:scripts` for all of them. Typechecking and executing tests are separate checks. For a deployment-plan change, the hosted-safe command is:

```bash
bun scripts/deploy-timberborn-mod.ts --plan-only --configuration Release --mods-dir /tmp/wildfire-mods-plan
```

## Full .NET suite and native adapter build

```bash
dotnet test tests/Wildfire.Timberborn.Tests/Wildfire.Timberborn.Tests.csproj
dotnet test Wildfire.slnx
```

The [native test project](../tests/Wildfire.Timberborn.Tests/Wildfire.Timberborn.Tests.csproj) references Timberborn and is separate from the portable tests. The full solution builds both, so incompatible game assemblies can block native tests without preventing portable validation. The adapter and native tests share [Timberborn.Managed.props](../build/Timberborn.Managed.props), defaulting to the local macOS Steam install. Override the managed assembly directory explicitly when needed:

```bash
dotnet test tests/Wildfire.Timberborn.Tests/Wildfire.Timberborn.Tests.csproj \
  -p:TimberbornManagedPath=/path/to/Timberborn/Managed
```

A working SDK alone is insufficient. Selecting another assembly directory does not establish platform support.

Classify build/API incompatibility separately from failed assertions. Capture compiler errors and assembly/game versions when available. A portable pass does not compensate for an adapter compilation failure. See the [2026-09-04 review baseline](history/2026-09-04/review-baseline.md) for the earlier test arrangement and one dated failure, not a permanent environment rule.

## Shader execution

Portable fake-dispatcher tests verify upload, dispatch, and readback contracts without executing HLSL. Use a licensed Unity Editor with compute-capable graphics for shader behavior. The opt-in test entry point is:

```bash
WILDFIRE_RUN_UNITY_SHADER_HARNESS=1 \
WILDFIRE_UNITY_EXECUTABLE=/path/to/Unity \
dotnet test tests/Wildfire.Shader.Tests/Wildfire.Shader.Tests.csproj
```

For smoke and ash changes, run the [Unity transport tests](../tests/Wildfire.Shader.Tests/UnityShaderExecutionHarnessTests.cs) and [fallout tests](../tests/Wildfire.Shader.Tests/SmokeAshProvenanceTests.cs). The soil test compares smoke from three hot trees with different exposure and susceptibility. The landing test checks the entire ash and material buffers for six kinds of stacks, both at the map floor and on raised terrain. These checks require Unity even when the adapter suite passes.

When changing which GPU work runs, compare [partial groups and isolated sources](../tests/Wildfire.Shader.Tests/ColdGroupShaderTests.cs) with the full solver. Check the first steam and smoke emissions, transport across group edges, unsupported ash, late sparks and the final visual checksum.

Set `WILDFIRE_AUDIT_CHANGED_FIELDS=1` on the same command to exercise the filtered input and simulation kernels. For each fixture the [replay checker](../src/Wildfire.Unity/UnityBatchmodeProject/Assets/Editor/ChangedFieldReplay.cs) starts from the uploaded buffers, consumes the ordered changes and material receipts, then checks every word of all five planes against fresh GPU reads after every tick. Existing fixture assertions still run on the fire deltas and final state. Omit this variable for the original kernels.

The shader project has no Timberborn assembly dependency. Disabled cases report skipped with an opt-in reason; enabled cases must execute Unity and assert the capture. Check compile, buffer, dispatch, and readback results, and retain fixture/capture output. The runner checks `ComputeShader.IsSupported` for both required kernels before reporting compilation success. Unity can otherwise exit successfully with an invalid kernel and unchanged output. A deliberately invalid shader must fail before writing a capture; a valid shader must still dispatch and produce the expected deltas. Snapshot changes need a behavioral explanation, not automatic acceptance of newly generated values.

Fixture execution serializes the current Core simulation parameters instead of maintaining separate runner tuning. A fixture may supply a complete `parameters` override. Older files without that object receive Core defaults when loaded and serialized; CLI fixture exports include the parameters required by the direct Unity runner.

For direct fixture execution independent of the test project:

```bash
mkdir -p /tmp/wildfire-shader-review
dotnet run --project src/Wildfire.Cli -- \
  --scenario=single-ignition --seed=21 --width=5 --height=5 --depth=1 --layer=0 \
  --export-fixture=/tmp/wildfire-shader-review/input.fixture.json
/path/to/Unity -batchmode -quit \
  -projectPath "$PWD/src/Wildfire.Unity/UnityBatchmodeProject" \
  -executeMethod Wildfire.UnityBatchmode.FireSimBatchmodeRunner.Capture \
  -logFile /tmp/wildfire-shader-review/unity.log -- \
  --fixture /tmp/wildfire-shader-review/input.fixture.json \
  --shader "$PWD/src/Wildfire.Unity/FireSim.compute" \
  --output /tmp/wildfire-shader-review/output.capture.json --ticks 2
```

Core's checked-in tests exercise the shared GPU encoder, queue, and tick coordinator used by both simulator backends. The batchmode runner is another binding of the shader protocol. Shader success must be paired with native-path checks when the change affects the game upload layout, buffer capacity, or bindings.

## Live Timberborn validation

For ordinary gameplay, the [settlement watch](../scripts/qa/season/README.md) follows a copied colony through a native drought. It checks the default ignition schedule and replays the dry day from its opening save. Use the [settlement guide](qa/settlement-season.md) to choose a replay for the change.

Use live validation for native consequences, saved-state behavior, rendered output, and integration timing. Coordinate one controller for the shared game, deploy folder, and save state. Use a disposable QA save for stimuli that damage entities, change inventories, or alter terrain. A menu load is not a loaded-world runtime pass.

The [deploy runbook](reference/timberborn-deploy-pipeline.md) describes build, staging, locking, and asset bundles. The command bridge supports a focused readiness check after a save loads:

```bash
bun scripts/invoke-timberborn-command.ts qa-readiness --wait=6 --require-advanced-tick
```

Player packages omit routine per-step diagnostics. The [release validation test](../tests/release-package-validation.test.ts) uses the .NET SDK to verify that playtest flags and the delivery probe stay out of player builds even when QA variables are set in the shell. For timing traces, use a local development build. The package still reports failures, lifecycle events and ignition results.

Local development builds enable QA mutations by default in Debug and Release. Packaged releases default to diagnostics and require the exact process argument `--wildfire-enable-qa-mutations` for forced stimuli, inventory changes, and preset changes. Use a copied/disposable save and confirm `command_access=development` in the fresh bridge startup log. For rejection checks, use `--wildfire-disable-qa-mutations`, or launch a packaged build without arguments: a mutation request must return `message=qa_mutations_disabled`. See [command access and the complete inventory](release/qa-command-access.md) for build defaults, overrides and the file transport boundary.

Choose stimuli from the bridge's supported commands and the relevant issue's acceptance criteria. One suppression example is:

```bash
bun scripts/invoke-timberborn-command.ts qa-water-suppression-stimulus --wait=6 --require-advanced-tick
bun scripts/invoke-timberborn-command.ts qa-readiness --wait=6 --require-advanced-tick --require-water-changed
```

To check startup on a disposable settlement, run `bun scripts/check-timberborn-startup.ts --attach --require-command-status` before loading it. The check reads only fresh log lines. Both settlement and legacy paths must load the assets, initialize the GPU simulator and world, and report `status=ready`. The bridge starts earlier. The fresh status reply must report an integrated simulator. Check tick advancement separately after unpausing.

Correlate command response, advancing tick, fresh `Player.log`, and the specific world effect. Runtime initialization distinguishes waiting, ready, unsupported, and failed states; unsupported/failed worlds do not repeatedly import on every update. Reset/load deliberately when retesting changed initialization prerequisites. Capture and inspect the whole scene for visual work. Counters establish execution; they do not establish rendering quality. For persistence changes, exercise save, reload, and the affected state rather than relying on serializer round trips alone.

Last-dispatch counters can return to zero after an effect has occurred. The `last_positive_*` telemetry and the original dispatch log retain evidence that a later status sample may miss.

If startup or transport fails, inspect process and log state before retrying. Distinguish game failure, tool failure, and a missing prerequisite. [QA tooling](qa-tooling.md) documents automation commands and optional reliability analysis; [UI references](reference/timberborn-ui.md) and [debug panels](timberborn-debug-panels.md) support targeted inspection. Old screenshots provide landmarks, not current coordinates.

### Snapshot cost on a working farm

Run `bun scripts/qa/season/crop.ts <archived-day-219-trial> control` once per build with the same private compute bundle. Use the normal clock and wait for restoration between runs. Compare the completed trial directories with `python3 -B scripts/qa/season/farm_cost.py <baseline> <candidate> [repeat ...]`. The comparison checks the source, shader, save clock and 461 consecutive updates. It checks all five final grid planes and resolves target numbers back to saved owners. For new plants it checks the species and position, verifies that each oak has a single owner across its height, and reports growth differences separately.

The dispatch timer includes the simulation and its surrounding work. The collection count covers only lifecycle preparation. Neither metric measures frame rate. Use `python3 -B -m unittest discover -s scripts/qa/season` for the portable timing and food checks.

To measure game update gaps, set `WildfireFrameTrace=true` on a normal control run. Compare
`python3 -B scripts/qa/season/frames.py <trial> 1904 2365` for each build. This pairs every
dispatch with the enclosing interval between two observer updates. See the
[measurement limits](../scripts/qa/season/README.md#measure-the-pauses-between-game-updates).
Use a separate `WildfireVerifyProjection=true` replay for independent footprint and terrain
checks. The verifier requires a full native audit on each read and a matching profile and
dispatch for every fire tick from initialization through shutdown. Deferred reads do not
advance the clock. Exclude that run from timing comparisons. For a district pond trial the first save
after excavation should report `wildfire_terrain_refresh_verified columns=1 area=2500`
even if the following step reads zero changed columns.

### Drought exposure

Run `dotnet run -c Release --file scripts/qa/spark-exposure.cs -- "<game data>/StreamingAssets/Modding/Blueprints/NewGameModes"`. The tool reads the full drought duration ranges after early relief expires. It uses the normal fire clock and the Core decision for 65,536 synthetic seeds at each of 25 dawns. Those dawns cover every day-aligned offset between 768 native ticks per day and 800 per opportunity.

Each entry below is the percentage of trials that **selected at least one spark**. The endpoints use the shortest and longest droughts in Mac Experimental build 26732583. These are conditional results before combustion. The model assumes no conflicting inputs and no other hazards.

| Mode | Days | Dry at every check | Irrigated for four days, then dry | One isolated dry plant |
| --- | --- | --- | --- | --- |
| Easy | 2–4 | 11.66–21.95% | 0% | 0.33–0.67% |
| Normal | 5–9 | 26.64–42.81% | 6.01–26.67% | 0.84–1.51% |
| Hard | 15–30 | 60.62–84.39% | 49.48–80.04% | 2.51–5.01% |

The first two cases assume the sampled group always contains a potential source. Irrigating it throughout gave zero selections in all six cases. The last case holds the day 452 registry size fixed at eight idle workshops and 2,011 plants. Only one plant can ignite. Average over every position in the rotation of 56 plants per check. The tool verifies the windows never overlap over these durations. In a real settlement, harvest, growth, worker schedules and water levels change the eligible group. Measure actual dry days and skipped checks before using this to set difficulty.

### Managed woodland ([#52](https://github.com/Ustice/Timberborn-Wildfire/issues/52))

Run the [dry pine comparison](../scripts/qa/season/README.md#compare-clearing-and-raised-terrain). Its first step checks marginal ignition across mask word boundaries, greater heat, sustained flame, direct sparks, water and loss of protection. Compare the untreated clearings on the same seeds.

In the day 216 Iron Teeth grove, pause the Forester while cutters and gatherers overlap. Retain time on covered plants. Remove and repaint six cutting marks, save before an hour, reload and check that only those six are still earning care among the covered plants. Pause both trades, then restore them. Check the GPU mask on the following step. In the day 452 Folktails settlement, watch the selected pine through the change from **Tended** to **Managed**, the night shift and a planting. Check bush eligibility, cut trees and deadwood separately. Replaying fixed water at steps 17 and 21 on the pine at (71, 50, 16) isolates timing from responder travel.

### Heat view

Point `WILDFIRE_QA_PACKAGE` at the extracted Mac player folder. Set `WILDFIRE_GROVE_SHADER_SHA256` to the independently verified compute bundle digest for that package. Run `bun scripts/qa/season/heat-view.ts <archived-trial>` against the pinned private drought fire at tick 16420. Compare ordinary, all-level, cutaway, rotated and disabled screenshots. The observer switches the mounted buttons while paused, checks smoke above and below the cutaway, checks a clear contamination map, then returns to heat. It probes the same ground point from two angles in Heat and checks a second point against the densest smoke in its column. The audit decodes the fire and terrain independently, checks that the paused field and clock stayed unchanged, then checks an updated field after the fire advances. A manual pass should also check pointer input, HUD scaling and resource cost in a large settlement. The view excludes underground cells and respects the current level. Automation samples its own full neighborhood regardless of the cutaway.

For the Iron Teeth save at tick 607, run `bun scripts/qa/season/heat-view.ts <archived-trial> plume` with the same package variables. The live check verifies the smoke and contamination readings at different heights, the cutaway, both toggle transitions and the unchanged paused simulation.

To check what the toggle actually drew, run `python3 -B scripts/qa/season/plume_pixels.py TRIAL_DIRECTORY` with FFmpeg on the 1920×1080 Mac captures. The fixed camera looks through the plume at a street. In the reference captures, fading the smoke roughly triples the contrast between adjacent pixels on the street. Require at least a 50% gain over both normal views. Allow 25% variation between the normal views for moving puffs and 15% in the trees outside the plume. Inspect the frames if the camera, lighting or settlement changes. The comparison measures visibility through this plume. Review color and motion separately.

For prevention, set `WILDFIRE_QA_BRANCH=experimental` and use the same package settings. Run `bun scripts/qa/season/spark-finder.ts <archived-midgame-trial>` with the pinned day 452 opening on a disposable copy. The observer searches while paused, lowers and restores the cutaway, then makes space for one batch in a full Bakery by temporarily removing five Bread. It returns the Bread before saving. Check the selected plants and workshop, localized advice, cancellation when leaving the search and equality of all saved entities, Wildfire state and clock.

When rebuilding the effects bundle, Unity now runs the smoothing and indirect draw checks alongside the dense smoke tests. The GPU must keep animating hidden cells and split smoke blocks at the cutaway. On the paused drought save, select Fire and lower the view to 5. Look for the level 6 hint, no floating canopy flames, and smoke still visible by the low road. Raise the level and check that the canopy returns.

On Mac Experimental build 26732583, the private `ac174f9b` package (ZIP prefix `cc5ab50bf947`) showed 60 burning columns at full height. At level 5 there were zero burning columns, 102 hot columns and 42 smoky columns. Packed cells and transport matched the preceding renderer at steps 16420 and 16432. The package contains the same 82 player files used in the trial. The observer is excluded.

### Selected volunteer and keeper

Use the [brigade replay](../scripts/qa/season/README.md#selected-brigade-workers) to compare a paused reload and a live return. Inspect the bucket stripe and water surface on an unselected worker too. After release, the ordinary cargo line must be back in its original position. Check a real hauler carrying goods and a former Warden returning a tank separately. Neither should show a brigade bucket for that job.

Check the bell while paused. With no assigned worker it should report a vacancy or a missing path. An assigned worker still outside during working hours should show the arrival message. A heat or damage closure should take precedence over staffing until it clears.

### Fire Bell drinking water

Use a copied Folktails settlement with a staffed bell, two participating workplaces, one public tank and an isolated fire. Leave unrelated consumers running and distinguish their stock changes from brigade trips.

1. With room for returns and a usable shore, enable **Allow tank water as backup**. A nearer tank should still lose to the shore. Check the panel before enabling and after reselecting the bell.
2. Close the shore path. With backup off, verify no volunteer takes a drink for the fire. Enable it, then save and reload before the volunteer arrives. Only one runner should head for the tank. A full tank should work too.
3. For capacity 30, compare 16 unreserved water with 16 in stock and one promised to another worker. Only the first allows a pickup. Repeat with two bells sharing the last spare unit. Check that no worker reserves water on the walk.
4. Revoke permission before arrival and again in a copy saved after pickup. Check the empty retreat, the loaded throw or return, and no duplicate debit. Reopen the shore path and check that ordinary offers resume.

## Blocked approaches

Follow a Folktails volunteer carrying water when smoke reaches the throwing spot. If the volunteer cannot redirect and turns back, check the Fire Bell and the selected beaver. **Returning** should still count the volunteer while they belong to the crew. Look for the reason alongside the full bucket. When the air clears, confirm the camera button disappears while the selected beaver keeps the explanation until deposit. A volunteer recalled by a workplace or returning after the fire went out should have no such explanation. The [native check](../scripts/qa/native/BucketWalkBench.Turnback.cs) supplies the smoke and a tankless shore pickup.

Use an isolated copy with a staffed response building, water and one narrow approach. For a Fire Bell, enable volunteers and leave room for returns at the bell or in a reachable water tank. Watch the selected building when smoke crosses the approach before departure. If a worker’s path search hits the smoke and the crew cannot leave, use the route button. Compare the camera location with smoke density and the purple outlines on the Smoke tab at the indicated level. Lower the cutaway to see whether the road below is clear. Repeat with a disconnected path. A missing connection alone must never be labelled as smoke.

For Folktails, try a pond on a side path around the smoke. Check that the worker can reach the bank and then the throwing position. Block only the latter walk and look for a second position near the same fire. Block both and check the route button and water balance. With two participating workplaces, leave only the second worker a safe trip via water. Verify the second workplace gets a turn after the first fails. Check the saved throwing position before pickup, then the dose and return inventory after loading.

For a Warden, compare with a passable parallel lane and no other change. Watch both a loaded start and a trip from the refill point. Check the detour label, the final spray position, and stock before and after saving in the side lane. The [editor test](../scripts/qa/native/README.md#warden-launch-and-refill) checks these branches with supplied paths. It also submits the Fire Bell button and reads back the native camera target. Verify panel layout, final framing, path choice and water inventory separately in the game.

### Smoke control experiment

On the idle QA Mac run `python3 -B scripts/qa/season/airflow.py <extracted-Wildfire-folder> <private-fire-16420.timber>`. The batch editor uses the same pinned drought archive as Heat view. Compare all 1,155 rows of `results.csv` across two runs. Each key combines a seed, one of five starting fields and one of seven interventions. The two fan directions point toward the lower and higher map Y coordinates respectively, including when the synthetic puff changes ends. Compare the middle of the street, both outlets, whole-street clearance and the change in blocked path observations across the settlement. Compare wetting alone with mist before attributing an effect to fallout. Keep the private output outside Git.

Add `--repeated` to run four equal emissions on the cold street. Compare all 1,452 rows across two runs. Each of 33 seeds has two source positions, two grades and eleven interventions. `emitted` must be 16 for every row. The replay rejects a full or incompatible source before it could change the dose. `longest` counts consecutive clear steps across the whole street, including both junctions. Compare Mist with Water on steps 1, 4, 7 and 10, then MistLate with WaterLate one step later. Keep the recorded seed separate from the 32-seed totals.

MistSensor and MistCloud read the last settled smoke near the middle of the street. Both wait at least three steps between sprays. The low bit of `sprayMask` denotes step one, before smoke could trigger the sensor. Reject that bit and any two sprays closer than three steps. Compare the number of sprays and throws. MistCloud can still catch smoke for two more steps without adding water again. Each sprayed tile can catch at most two pairs of smoke per spray. Check final contamination as well as the number of captures.

Add `--crossings` alongside `--repeated` to run the volunteer bench on the same package. Compare `results.csv`, `volunteers/street.csv` and `volunteers/walk.csv` across two runs. Check 43,560 departures including the recorded seed. The summary excludes that seed. Every admitted volunteer must deliver once or keep one bucket. Plain wetting must match the untreated outcomes for each departure. Compare the number of workers caught by the plume with the number of successful throws.

### Heat sensor terrain and migration

Run `bun scripts/qa/season/heat-sensor.ts <archived-trial> <mode>` with the matching private save and compute bundle. Use `fresh` for the drought fire at tick 16420, `legacy` for the same cliff with two older sensors, and `resume` for the upgraded pair with different settings. Check exposed heat (7) and heat including solid ground (14) against the saved terrain and fire field. At a threshold of 10, verify opposite signals, switching via the native panel, copying settings, cutaway independence, and restoration before the fire advances. In `fresh`, switch the hillside sensor to Flame intensity and copy it beside the active fire. Check 0 and 7 with opposite signals at threshold 1, then restore the original heat threshold of 10. Inspect `combined.png` for a clear instrument header and an untinted toolbar with the heat view active.

## Focused regression boundaries

- In **Plan a burn**, hover over a grove, turn the camera and drag across wet and dry trees. Verify the orange targets, violet links, skipped counts and wind in the panel. Cancel, then leave the tool. No highlight or order should remain. Recheck after removing a connection, with the cutaway lowered and over a large forest. Compare the [native panel checks](../scripts/qa/native/BurnMapBench.cs) and the [Lakes replay](../scripts/qa/season/README.md#compare-a-break-in-the-lakes-grove).
- Check [heat buildup and exhaustion](../tests/Wildfire.Shader.Tests/FuelReactionWindowShaderTests.cs) on licensed Unity. Compare [filled and empty crossings](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-14--throwing-from-the-bank) on the same bundle. Track first spread, paid deliveries, reignition and surviving trees through dawn. Record any case where earlier suppression increases losses.
- GPU protocol changes: encoding of every supported override, ordered/capacity-bounded batches, failure-stage queue consumption, delta capacity, and actual shader captures.
- Runtime initialization: wait/retry, reject oversized worlds before import, fail once, reset on load/unload, and dispose an unpublished candidate if setup fails, and preserve original save encoding until readiness. Corrupt/unsupported saved state must fail initialization without silently replacing the payload.
- Stimulus scheduling: user-tool and QA input timing, unrelated-change priority, reset, and successful-tick proof accounting. `sustained_ignition_dispatch_ticks` reports duration (default 12, slow preset 96), not fire simulation cadence.
- Ash observation: read transport at most once per synchronized tick, preserve packed cells for persistence only, and verify transport-only changes reach gameplay consumers.
- Native consequences: preserve consumed/produced/existing-stock accounting and validate entity rebuild outcomes on a disposable save. Follow the [paused storage and housing checks](qa/owned-paid-rebuild.md#december-15--empty-storage) before running builders. Unit tests and build success do not prove native rollback safety.

### Native building recovery

On a disposable settlement, follow each affected structure through the
fire, the response and the next load. Use the following log suffixes to
locate transitions when tracing is enabled. Check the actual outcomes
against the saved entities and the visible settlement.

| Scenario | What to verify | Log suffixes after `wildfire_timberborn_structure_` |
| --- | --- | --- |
| Repair | The building unlocks once safe and the repaired model returns when the work finishes. | `repair_unlocked`, `repair_completed_visual_restored` |
| Status changes | The warning follows the active fire independently of the charred materials. | `burning_status_synchronized` |
| Storage | The replacement retains the player's settings. Rebuilding creates no duplicate goods. | `burn_rebuilt_unfinished` |
| Stacked buildings and paths | Check the overlapping path, the support and each dependent after native collapse and reconstruction. | `overlapping_path_rebuilt_unfinished`, `native_structural_collapse_applied`, `collapse_dependent_rebuilt_unfinished` |

### Empty plant yield during a harvest

[Issue 94](https://github.com/Ustice/Timberborn-Wildfire/issues/94)
identifies the player assembly in ZIP `1fbb2268918d` by module ID.
It does not include the offending plant or the native amounts.
`NativeYieldCaptureTests` reproduces its exception on that DLL and
the development build `df608545c01e`. Removing the remaining yield
and then applying a native one-unit debit gives −1. The test supplies
that sequence directly. Its occurrence in the reported colony remains
unconfirmed.

Check fresh capture and reuse against the same native plant. Both
should report zero available without mutating the counter or handing
out replacement goods. Check regrowth and the save path separately.
On 1.1.2.9, native plant persistence omits negative values. The repair
marks depletion explicitly so reloading cannot refill the plant.
Keep a separate pre-test save. Earlier Wildfire builds reject the new
depletion record if one is written.

Use the [harvest replay](../scripts/qa/season/README.md#harvest-during-a-burn)
to check the native sequence. In a day 452 Folktails colony on macOS
Experimental 1.1.2.9, applying the terminal oak actions during an active
cut left an outstanding two-log offer. The native completion callback
recorded a payment of two and a balance of −2. This reproduces one route
to a negative yield. We have not established the sequence in the reporter's save.

With claim cancellation, only the neighboring woodcutter received two
logs. A separate Iron Teeth replay interrupted one farmer at work and
one on the way. The third farmer finished normally. Both trials passed
again from the paused post-damage save. The untouched controls paid
every worker exactly once. These cases apply terminal damage directly,
including to a zero-fuel crop. Use the separate wheat comparison to
exercise ignition, damage and harvesting together. The damp wheat
resisted the spark and paid three. The same cell dried just before
ignition burned for eight simulation steps. By the depletion checkpoint
the unpaid farmer had claimed another plant.

## Release validation

Packaging and publication have their own [versioning](release/versioning.md) and [Workshop](release/workshop.md) runbooks. Validate the packaged artifact in the target game environment; package contents alone do not establish platform support. An authenticated upload is a separate action from generating or inspecting a package.

### Test both Steam branches before release

Run the same Mac candidate on **public** (stable) and **Experimental**. Keep the two results separate even if the title screens show the same version. Record which Steam branch was selected, the build and Mac depot IDs, the candidate checksum, the enabled mods, and the outcome. If the game fails before it lists Wildfire, check the same branch with mods disabled and verify the game files before attributing the failure.

With `WILDFIRE_QA_BRANCH` set, the launcher fingerprints Unity’s assembly manifest and the game DLLs it lists before and after the run. A change during a run invalidates that trial. The branch comparison reports whether the fingerprints match when both receipts have them. Differences between branches are allowed. Matching fingerprints alone cannot establish compatibility or verify the rest of the game installation.

The branch check requires all five required and five optional Mac probes to pass in the loaded world. Each named result must appear once in its expected role, with one matching summary. If the runtime probe catalog changes, review the expected list in [the branch check](../scripts/qa/forest/steam.ts) before comparing builds.

Use the same extracted player files and the same unedited midgame source for both runs. The QA Mac keeps this source under ExperimentalSaves. The launcher stages a uniquely named copy in the save folder for the requested branch. The original stays in place. Wait for Steam to finish updating each time. Run only the command for the installed branch.

```sh
export WILDFIRE_QA_PACKAGE="/path/to/extracted/Wildfire"
WILDFIRE_QA_BRANCH=experimental WILDFIRE_STOCK_WATCH=1 bun scripts/qa/season/play.ts midgame
WILDFIRE_QA_BRANCH=public WILDFIRE_STOCK_WATCH=1 bun scripts/qa/season/play.ts midgame
python3 -B scripts/qa/season/midgame.py PUBLIC_TRIAL_FOLDER --experimental EXPERIMENTAL_TRIAL_FOLDER
```

The private observer checks the stock warnings, burn review, badtide, fire clock and saves. Compare any differences in field contents against native changes. This exercises one settlement with the observer present. On each branch also do the clean package trial below, including a new settlement, an active fire and a save/reload with each faction. Leave compatibility open for any branch missing these checks. Restore the original installation and verify its build and mod files.

### Check a package against saved fires offline

Use .NET 10 and an extracted, trusted player ZIP. This runs the package’s
managed code locally. It needs neither Steam nor a game installation.
Use absolute paths and keep saves and output private.

```sh
export WILDFIRE_QA_PACKAGE="/path/to/extracted/Wildfire"
dotnet run --project scripts/qa/packaged/save -c Release -- "/private/fire.timber" "/private/after.timber"
```

The check prints both assembly hashes and numbers the saves in argument
order. Use saves made with Wildfire active. The check requires an exact
round trip of the version 2 snapshot and any separate `FlameContacts` field.
It checks that the save records a partial fire interval, including zero.
A missing phase cannot establish timing continuity even when a legacy
save can still load.
Include a checkpoint with unfinished doses and the next one after injury.
The check restores ash from transport twice and checks for changes to the ash history.
It also reads saved Misting Tower droplets and Smoke Fan power fractions
through their packed value constructors.

The `Supplies` row covers data saved outside the simulation snapshot.
It counts ash jobs, units in gatherers’ hands and ash stored at flags,
plus Warden jobs and borrowed duty. The last count includes `recoveries`,
workers returning unused water. The check restores each job’s progress
with the packaged code. A returning gatherer must carry one uncountable
unit of the saved grade. Any remaining capacity reservation must match that
transfer, with no competing stock claim. Include a save after a flag disappears
and another after the worker finds a warehouse. The check also requires an
assignment and one bucket of water for each active water recovery. An assigned
worker may still be on the way to the source, and a return destination may
disappear before the next tick.

Include two Wardens heading for the same fire. Each must carry a unit of
water after filling up. A Warden fetching water must have an empty tank.
Retargeting after a foam shot requires the water and a spent nozzle.
A returning Warden can have an empty tank after spraying or a full tank
if the other Warden put out the fire first.

Check a fertilizer pickup, a cancelled delivery and a return after the
warehouse closes. A farmer fetching ash needs an empty satchel. A farmer
approaching a plot, waiting to apply ash or returning a dose needs one unit
of fertile ash. Delivery and recovery cannot claim it at the same time.
After application, a rejected dose can remain in the satchel.

For stock checks, include a full Gatherer Flag with both grades of ash,
a Misting Tower, a Fire Bell with returned water
and a Warden Station with foam. Both ash grades share one limit. The
station has separate water and foam limits. Its reserve setting only
controls ordering.

On December 21, Mac .153 and Windows .138 gave matching results across
166 version 2 checkpoints on macOS, including repeat observations. Of
37 ash jobs, 21 had cargo. Of 109 borrowed jobs, 75 were recoveries.
There were also 10 Warden jobs. The same check rejected disposable
copies with the wrong ash grade, overfilled storage or missing return
water. Thirteen older version 1 fixtures fall outside this check.

`checkedBodies` counts retained objects whose saved fuel profiles match
the package. The check extracts the DLL’s building and plant blueprints
into a temporary directory so a local checkout cannot mask a change.
Thorns use the package’s brush rules after migration. Older saves can
still describe the same obstacle as inert.
Retired objects are skipped. A missing definition history or a changed
profile fails the check, even when the snapshot still round-trips.
Investigate any planned migration in Timberborn before treating a
difference as save damage.

On December 21, the Mac .149 and Windows .138 assemblies agreed on
175,198 retained objects across 76 saves, including repeat observations
of the same colonies. We changed one Misting Tower’s saved fuel profile
in a disposable copy. Both packages still decoded and re-encoded it
exactly, but the profile check caught the change. Both checks ran on
macOS. Windows gameplay still needs a Windows tester.

For a second package, change the environment variable and repeat with
the same copies. Compare the numbered rows. Keep the native trials for
actual entity binding, worker reservations, graphics, and the next fire step.

### Mac package trial

On the QA Mac, verify the ZIP checksum and extract it into a fresh directory outside Mods. Use only a trusted local build. The assembly test executes managed code from the package. From the matching checkout, run the regular development tests first, then check the extracted files. For numbered playtests set `WILDFIRE_PLAYTEST_BUILD` to the last component of the package version in the same shell (for example, `export WILDFIRE_PLAYTEST_BUILD=55` for 0.1.0.55). Leave it unset for the default release candidate.

```sh
export WILDFIRE_QA_PACKAGE="/path/to/extracted/Wildfire"
bun scripts/qa/packaged/assemblies.ts
```

The script builds the test harness with player defaults in a temporary output folder, replaces both Wildfire DLLs with the extracted copies, prints their SHA-256 hashes and runs the assembly suite. This needs local Timberborn assemblies and leaves the installed mod alone. Check the test count against the development run.

Repeat the assembly check against each installed branch with the same extracted package. [GameReferenceTests](../tests/Wildfire.Timberborn.Tests/GameReferenceTests.cs) resolves the adapter’s direct Timberborn and Bindito type and member references against the installed DLLs, including calls that the opening colony might never make. A missing getter on a dwelling, for instance, can affect housing recovery long after startup. The check does not cover names looked up by reflection, access permissions or behavior in Unity. Keep the in-game branch trials.

With a licensed editor, Unity and the game closed, and the same variable set, run `bun scripts/qa/native/check.ts`. Compare the two printed assembly hashes with the preceding suite. The [native component checks](../scripts/qa/native/README.md) use three fresh Unity processes to exercise the extracted assembly pair across save and reload. The first process also renders building damage with the packaged effects shader and stand-in materials. These checks leave the actual game closed.

For the in-game appearance pass, use the extracted kit, its verified `WILDFIRE_GROVE_SHADER_SHA256` and two private Iron Teeth archives. Run `bun scripts/qa/season/platform.ts scorch <dawn-trial>` on the day 217 save. Run `bun scripts/qa/season/platform.ts scorch-finished <priority-trial>` on the completed six-plank order. The checks inspect both model variants on three platforms, compare damage to the save, and require the middle platform to lose its scorch and damage warning when replaced. Each damaged platform must keep its native priority status. The three neighbors may show at most one floating repair icon. Review the screenshots at normal zoom as well. These paused checks complement the day-long construction test.

For the in-game trial, keep the same environment variable set. Start with a completed disposable trial whose checkpoint can run without any other mods. With Steam running and the game and editor closed, substitute the trial ID below.

```sh
bun scripts/qa/packaged/play.ts "$trial" primed.timber
```

The launcher uses the shared lock, stages the extracted files unchanged, and temporarily disables Hats, Camera Bookmarks and Wildfire Asset Preview. Check that only Wildfire is enabled. In Experimental Mode choose **Load game** and check the printed settlement ID. Inspect the scene, save as **package** and quit to desktop. Wait for the original installation and optional settings to be restored.

For a clean start use `bun scripts/qa/packaged/play.ts --new` instead. Choose **New game** and enter the complete printed trial ID as the settlement name. The launcher leaves that path absent for the game to create. Verify the district center and starting population, save as **package** and exit as above.

The audit checks the active mod, copied path, runtime, asset bundles, tools and manual save including its mod list. After restoring the original installation, it runs the [offline save check](#check-a-package-against-saved-fires-offline) on the manual save with the same extracted DLLs. To check in-game persistence, use the new trial ID and `copy/package.timber` as the next input. Save again before advancing time and compare the two private saves. Keep both trials local.

For the fresh settlement fire check, start with the Steam branch variable set
and only the extracted Wildfire package enabled. Use **Plan a burn** on a
tree in the disposable settlement. Wait for visible flame, pause and save
as **package**. Quit, then run the following with the same branch and kit.

```sh
bun scripts/qa/packaged/play.ts "$new_trial" copy/package.timber
# Load the printed copy, stay paused, save as package and quit.
bun scripts/qa/packaged/fire.ts "$new_trial" "$reload_trial"
```

The comparison requires a new settlement, a byte-identical copy of its save,
the same Steam receipt and player files, live flames, and unchanged Wildfire
singleton and entity data. It checks all native entity IDs and templates,
including settlers and the district center. The native clock must match
or lose exactly one tick to truncation on load. Repeat for the
other faction and on the other Steam branch.

For a continuation check on Normal, let the fire spread for several more
steps after saving **package** in the reload session. While it still burns,
save as **later** and quit. Add `--continued` to the comparison command.
If you overwrite either save, the final write of **package** must complete
before the final write of **later**. At least one initially burning cell
must lose fuel while retaining the same material target and slot. Removing
a tree or replacing it with a sapling cannot prove that it burned.
The check also requires a drop in total fuel, smoke, a continuing flame
with fuel and the correct fire clock advance for the elapsed game ticks.
New growth can offset local losses, so repeat with a longer burn if the
total has not fallen. A queued ignition can coexist with an active fire.

For migration coverage, use the Iron Teeth `it-spread` checkpoint from
[the cooling fixtures](../scripts/qa/season/cooling-inputs.json). Mac .292
on Experimental loaded the .1 fire with only Wildfire enabled. Saving and
reloading while paused preserved all Wildfire state at step 10, including
0.2 seconds toward the next step. Measure fuel loss after the first material
update. This map gained 96 fuel from 48 newly combustible Thorns on resume.
Keep the fresh settlement check separate.

## Settlement regressions

Choose the case that exercises the change. The [earlier package results](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/TEST_PLAN.md#mac-playtest-0102)
describe the original builds and fixtures.

### Folktails soap through two reloads

Use the [day 80 soap chain](../scripts/qa/season/README.md#folktails-soap-and-clean-fur)
with the extracted Mac playtest. Run `chain`, then `supply` from its oil
checkpoint. Run `paid` from each of those trials. Check the packaged files,
ash on the ground, worker progress, cargo and delivery reservations before
looking at the final inventory. The observer places the initial ash, seed
and buildings. Native workers do the gathering, production and delivery.

### Waterfalls cooling after reload

[Follow the same player burn](../scripts/qa/season/README.md#follow-a-player-burn-through-dawn)
from a paused save and an uninterrupted continuation. Compare active cells and smoke at the
same step. Track the last flame, heat and smoke independently through dawn. Compare each
faction against its own control because weather and seeds can differ.

### Planned burns near shift end

[End the shift](../scripts/qa/season/README.md#the-end-of-a-warden-shift) with a dry oak
in range. Check the station and burn review before and after the shift changes.
Cancel the review and compare the clock, field and native entities while paused.

### A building fire next to housing

Use [the same district ignition](../scripts/qa/season/README.md#industrial-fire-through-dawn).
Hold wind fixed for a comparison, then repeat with native wind changes. Inspect the
[weather trace](../scripts/qa/season/district_weather.py) before attributing a difference
to the crew. Compare running the bell with and without permission to borrow workers.
For [water supply](../scripts/qa/season/README.md#warehouse-water-supply), count shore and
tank pickups, throws, returns and outstanding loads separately.

#### Can a floodgate protect the warehouse?

Compare the [disconnected and connected gates](../scripts/qa/season/README.md#warehouse-floodgate).
Record water depth at the entrance when the first water arrives and when the flame goes out.
A thin film can arrive before there is enough water to suppress a fire. Reload with the
sensor active and compare the circuit, field and remaining stock through dawn.
[Reopen the district](../scripts/qa/season/README.md#following-the-same-warehouse-district-through-recovery)
to check that damage survives cooling.

### Rebuild a damaged power line

Compare a shaft supporting another shaft with an unsupported span. Verify that a
refused replacement leaves the world untouched. Check the builder access warning
before placing an order. Save during construction and compare orientation, paid
materials, both links and power under load after rebuilding.

### Planting, harvest and clearing

Repeat the [warehouse recovery comparison](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-19--from-a-warehouse-fire-to-a-carrot-field)
with and without a fertilizer order. Reload after pickup. Check that the same
farmer delivers once, that the mark remains and that the crop matches the
uninterrupted run at dawn. Account for replacement stock at the flags.
With the fertilizer tool open, compare gold marks on two stacked planting
levels. Lower the cutaway and erase part of the lower field. Reopen the tool
from the other menu and verify the upper field is intact. Marks should
disappear when switching tools and return on reentry, even after harvest.
Check that a legacy one-time order only turns gold when marked again.

Mark an empty planting area and a pine grove. Check planting by the same
worker directly after application. Verify uninhibited planting with no ash.
Follow a harvest with a nearby flag and check the protected dose, replanting,
15-day depletion, next delivery and Shift-drag cancellation.

Use **Clear planting area** on one of two fertilized plots. While its crop remains,
check for “No planting order” and keep the dose. Remove the last plant, advance
one fire step and check that only the cleared plot loses its applied unit and brown
overlay. Verify after reload. A normal harvest with the planting area intact keeps
the dose. Check [loose ash and order cancellation](ash-simulation-model.md) separately.

### Workshops and housing

For [workshop recovery](qa/owned-paid-rebuild.md#december-19--power-through-a-damaged-district)
check both the old and replacement inventories while paused. Verify
the interrupted batch is gone and the recipe survives. Reload during
construction, then compare the paid materials and each power connection.
Look for actual production where the network has power.
For the Geothermal Engine, verify that all nine tiles still belong to the
original field. Confirm that a connected automation input disables rebuilding
even when its signal is off. Disconnect the wire and check that the order
can proceed. Follow builders through reload and check the restored network
for power and fresh books at the press.

For a [damaged Lodge](qa/owned-paid-rebuild.md#december-20--rehousing-a-family-after-a-grove-fire),
compare a district with only workshop inputs to one with 12 logs in a
pile. Pause and keep the Lodge selected. Remove the path connecting
its road to the district. Verify that the builder access warning appears
as soon as the last reachable work tile is lost. Restore the path and
check that the warning disappears. Keep the cost visible and allow
the order in both states. Check that reselecting the Lodge gives the
same result after each edit. Inspect the empty site before unpausing.
Save again after the first delivery with another builder carrying logs.
Run the delivery check after reload, then follow construction and
resident assignments.

For [stacked housing](qa/owned-paid-rebuild.md#december-19--when-homes-support-other-buildings),
select a burned lodge with a path on top and a separate freestanding lodge.
Check that only the first names a supported object before any click. A
recheck must preserve both the home and path. On a disposable copy remove
the path, recheck and verify that the original home still exists until a
separate rebuild order. Repeat with a path placed after selection to test
the final safety check. The Iron Teeth platform observer in `supported`
mode checks the preview and deliberately bypasses it to test that guard.

### Gatherer Flag and ash deposits

On the [Iron Teeth settlement](../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag),
compare loose ash with doses protected beneath plants. Check the marker on
stacked tiles and revisit the first site. Count deposits after the initial field
settles. Compare native cargo and reserved space at pickup and on paused reload.
Try a full flag and an unavailable ash grade. Follow the next native gathering job.

### Two flags with overlapping work areas

[Interrupt two gatherers](../scripts/qa/season/README.md#interrupt-two-gatherers-at-one-flag)
before and after pickup. Check that each worker has a distinct deposit and
that only one receipt can pay for the last unit. Compare destinations and
reservations after reload, even when total deliveries happen to match.

### Losing the flag during an ash delivery

[Remove the destination](../scripts/qa/season/README.md#demolish-a-flag-before-the-gatherer-returns)
while the worker is carrying ash. Save before the next decision and reload.
Check that the same unit stays in hand until delivered or dropped. Repeat with
an accepting warehouse, a changed filter and no free space.

### Industrial spark at the Bakery

[Compare a working Bakery with paused and full-output controls](../scripts/qa/season/README.md#bakery-accident-and-response).
A prepared winning roll checks eligibility and targeting. It cannot measure frequency.
Check flour loss, the alert location and the first burning owner.

### Can the district reopen the Bakery?

Fill both warehouses, then free storage on a copy. Check that stock leaves by
hauling before rebuilding. Compare the recipe, orientation, staffing, construction
credit and inventories while paused. Reload during construction and follow the
first new batch of bread.
