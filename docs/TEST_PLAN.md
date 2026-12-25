# Wildfire Validation Runbook

Choose validation that reaches the changed behavior. Portable contract tests, actual shader execution, and live game integration answer different questions. Record the revision, command, environment, result, and remaining uncertainty; a historical pass is evidence for its recorded build only.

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

For ordinary gameplay, the [settlement watch](../scripts/qa/season/README.md) follows a copied colony through a native drought. It checks the default ignition schedule and replays the dry day from its opening save. See [measured outcomes and limits](qa/settlement-season.md).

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
checks. Exclude that run from timing comparisons. For a district pond trial the first save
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

Run `bun scripts/qa/season/heat-sensor.ts <archived-trial> <mode>` with the matching private save and compute bundle. Use `fresh` for the drought fire at tick 16420, `legacy` for the same cliff with two older sensors, and `resume` for the upgraded pair with different settings. Check exposed heat (7) and heat including solid ground (14) against the saved terrain and fire field. At a threshold of 10, verify opposite signals, switching via the native panel, copying settings, cutaway independence, and restoration before the fire advances. Inspect `combined.png` for a clear instrument header and an untinted toolbar with the heat view active.

## Focused regression boundaries

- In **Plan a burn**, hover over a grove, turn the camera and drag across wet and dry trees. Verify the orange targets, violet links, skipped counts and wind in the panel. Cancel, then leave the tool. No highlight or order should remain. Recheck after removing a connection, with the cutaway lowered and over a large forest. Compare the [native panel checks](../scripts/qa/native/BurnMapBench.cs) and the [Lakes replay](../scripts/qa/season/README.md#compare-a-break-in-the-lakes-grove).
- Check [heat buildup and exhaustion](../tests/Wildfire.Shader.Tests/FuelReactionWindowShaderTests.cs) on licensed Unity. Compare [filled and empty crossings](qa/settlement-season.md#december-14--throwing-from-the-bank) on the same bundle. Track first spread, paid deliveries, reignition and surviving trees through dawn. Record any case where earlier suppression increases losses.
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

For stock checks, include a full Gatherer Flag with both grades of ash,
a Misting Tower, a fertilizer satchel, a Fire Bell with returned water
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

The audit checks the active mod, copied path, runtime, asset bundles, tools and manual save including its mod list. It does not assert gameplay outcomes. To check persistence, use the new trial ID and `copy/package.timber` as the next input. Save again before advancing time and compare the two private saves. Keep both trials local.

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
It checks the two manual saves in order. It requires burning fuel, a drop
in both total fuel and fuel in at least one initially burning cell, smoke
and the correct fire clock advance for the elapsed game ticks.
A harvest elsewhere cannot satisfy the local check. New plant growth can
offset losses, so repeat with a longer burn if the total has not fallen. A final flash in a cell with no fuel cannot pass this check.

On 2026-12-16 the local Mac build from `70a1b198` (ZIP SHA-256 prefix
`8885b21d04c7`) passed both clean starts and paused reloads on Waterfalls,
Normal, Experimental build 26732583. All four launches passed ten
compatibility probes each, with only Wildfire enabled.

| Faction | Beavers | Fire tick | Burning cells with fuel | Paused Wildfire data |
| --- | ---: | ---: | ---: | --- |
| Folktails | 13 | 39 | 1 | Exact match |
| Iron Teeth | 13 | 31 | 3 | Exact match |

The Iron Teeth continuation advanced 54 fire steps in 90 game ticks and
finished with 101 fewer fuel units and 15 cells containing smoke. Each
paused reload lost one tick on the native day clock. Wildfire kept its
phase. These results apply only to this candidate on Experimental.
The published 0.1.0.1 archive has different bytes.

On the same map and branch the private `f592ba29` package (ZIP SHA-256
prefix `8a44f26d8ee1`) passed a clean Folktails start, pause, reload and
continuation. All 2,116 entity IDs and templates matched at fire step 45.
The original burning cell went from seven fuel units to four in 15 more
steps over 25 game ticks. Total fuel fell by nine and 20 cells held smoke.
The Iron Teeth start and a clean repeat reload also matched all 2,116 IDs
and templates at step 10. After 80 game ticks the fire had advanced 48
steps, with 64 fueled cells burning, 185 smoky cells and 314 fewer fuel
units. Both paused reloads lost one native tick and kept the exact
Wildfire state. All four accepted sessions passed ten probes apiece.
Two earlier Iron Teeth reloads with extra empty directories were excluded.
Stable remains untested on this ZIP.

### Mac playtest 0.1.0.2

The [published ZIP](https://github.com/Ustice/Timberborn-Wildfire/releases/tag/0.1.0.2)
from `06d11f92` has SHA-256 prefix `fd58717c7dda`. The public ZIP, guide
and checksum matched the verified kit byte for byte. Push CI, 2,832
managed adapter tests and the Unity bench passed. The bench covered
61,813 movement ticks across 114 runs. The following settlement checks
used the extracted kit with a private observer on macOS Experimental
1.1.2.9 (Steam build 26732583).

- The [delayed Fire Bell crossing](../scripts/qa/season/README.md#walking-through-a-turn-while-the-fire-changes)
  matched all 82,500 packed fire cells on every one of 432 observations
  from the earlier `5a3e907f2e9b` run despite the rebuilt compute bundle.
  Ten shore fills produced seven throws and three returns. The only
  differences among 73 crew transitions were four empty retreats that
  now released their storage assignment immediately.
- The Iron Teeth Waterfalls spread replay preserved the paused field
  and matched the earlier manual continuation at step 58, including
  smoke. The fire peaked at 271 fueled cells and the map cooled by dawn.
  A second Iron Teeth replay matched the manual continuation at step 85
  and stayed clear of fire, heat and smoke through dawn after step 102.
  Both older saves came from development builds labeled 0.1.0.1.
  Compatibility with every public 0.1.0.1 save remains unproven.

These checks cover this Mac package only. The stable game branch and
Windows remain unverified. A tester should keep the original save
before upgrading, especially when a harvest has been interrupted.

### Folktails soap through two reloads

Use the [day 80 soap chain](../scripts/qa/season/README.md#folktails-soap-and-clean-fur)
with the extracted Mac playtest. Run `chain`, then `supply` from its oil
checkpoint. Run `paid` from each of those trials. Check the packaged files,
ash on the ground, worker progress, cargo and delivery reservations before
looking at the final inventory. The observer places the initial ash, seed
and buildings. Native workers do the gathering, production and delivery.

On 0.1.0.2 (`fd58717c7dda`, macOS Experimental 1.1.2.9), the save at
fire step 16337 had five units of band-five ash on the ground, one at the
flag and four on a carrier headed for the Herbalist. Another beaver had
started gathering. Both jobs, the pressed oil and the full fire and air
fields matched on paused reload. Both runs delivered all ten ash at 16415,
made four bars and one badwater at 16451 and stocked the Shower at 16456.

The first paid visitor changed after the supply reload. The wash began at 16481
in the uninterrupted run and 16495 in the continuation. At the delivery
checkpoint the resumed colony also had a newly replanted carrot where
the other plot was empty. Compare conservation and job continuity across
runs. For each mid-wash reload, check the identity of that run’s visitor.
Both visits finished with three bars, one badwater and a single Clean Fur
benefit. Both mid-wash reloads lost one native tick to clock rounding.

Use `python3 -B scripts/qa/season/soap.py TRIAL_DIRECTORY SOURCE_SAVE` to
audit a private archive again. After pruning screenshots, add `--state-only`
to check the probe, saves, logs and wash decisions without the captures.
Fresh runs still require their screenshots. Review the images separately
to judge how the bubbles look. Keep saves and logs local. The older
single-bar experiments use a different recipe.

### Waterfalls cooling after reload

On 2026-12-16 the [private observer](../scripts/qa/season/README.md#follow-a-player-burn-through-dawn)
followed both burns through dawn on Experimental build 26732583 with the
same local player package from `de3892be`. These replays used different
weather and seeds, without crews. They measure unattended fires. They
cannot establish faction balance.

| Faction | Steps observed after reload | Peak fueled cells on fire | Last fueled flame | Last smoke | Last heat | Cells with ash at dawn |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Folktails | 345 | 1 | 92 | 97 | 100 | 9 |
| Iron Teeth | 353 | 18 | 97 | 101 | 102 | 50 |

Each fire gave a final flash one step after the last fueled flame. Both
maps stayed cold through step 384. The openings preserved every packed
cell, transport value and fire phase. The native clock lost one tick on
the Folktails reload and none on the Iron Teeth reload. All 698 dispatches
matched their expected game updates from those openings. At step 85 every
cell showing flame, heat, smoke or ash on the Iron Teeth map matched the
earlier manual continuation, including its packed fuel and air values.

On the same Mac build, the private ZIP `2c525fee78c0` from `a8fbd446`
passed both replays. The active cells and their values matched the earlier
runs across all 698 steps. At dawn each colony differed at six cold cells
where the native saves had different saplings. All transport values agreed.
The ZIP also passed the 2,795 adapter tests. These runs included a private
observer. The published ZIP is unchanged.

The second Iron Teeth save (`it-spread`) started with a single fueled
flame at step 10. With the private observer and Mac player package
`86275b5f7571`, all 374 dispatches through dawn matched the native clock.
At step 58 the full active field matched the earlier manual continuation.
The first replay was excluded because extra directories appeared during
the trial. The repeat passed the archive check.

| Concurrent fueled flames | Game updates since the paused opening |
| ---: | ---: |
| 2 | 8 |
| 10 | 23 |
| 50 | 72 |

This unattended fire peaked at 271 fueled cells on step 83. The last
fueled flame was on step 138, the last flash on 139 and the last smoke
on 144. Heat persisted through 185. At dawn 765 cells held ash.
These are cells, which can include several heights of a single tree.
The clock starts mid-fire. In the [station comparison](qa/settlement-season.md#december-16--can-one-warden-save-the-waterfalls-pines)
the first spray arrived after 17 updates. One Warden could not contain
the connected stand. Use the paused station for the control because
adding infrastructure already changed the field before the first spray.

### Planned burns near shift end

The [Warden shift trial](../scripts/qa/season/README.md#the-end-of-a-warden-shift)
uses a dry oak with 15 fuel, a single assigned Warden and five water.
On Mac Experimental build 26732583, the station and burn review changed
at the end of the 16-hour shift. The oak stayed in range. Cancelling the
second review preserved the clock, Wildfire state and every entity.

When lit on duty, the oak received a spray and had 13 fuel left with
no flame after 60 steps. When lit after the shift, it received no spray
and was still burning with seven fuel left. These are separate starts
at different times. Only the dispatch outcome tests the staffing warning.

A repeat on the private Mac ZIP from `0b5d5e59` (SHA-256 prefix
`c0faa8e2c50d`) showed the same two outcomes. The first ignition alert
focused the reviewed oak in each case. At step 798 it reported a Warden
on duty. At step 830 it reported nobody on watch. These are observed
player-package trials with the private observer. The Unity bench checked
the Keeper, the shared edge of both ranges and a flame above that edge.

The private `eb18c191701b` Mac ZIP passed the 2,803 adapter tests and the
native Unity bench. The bench selected a Fire Bell, checked its camera
button and exercised a vertical stack of flames, a spent flash and a
second tile on the boundary. In a live daytime repeat on Experimental,
the selected Warden station showed **Show fire · 1 tile burning** after
ignition. Submitting the button targeted the oak at (65.5, 16, 56.5).
One spray put it out. The button disappeared and the oak retained 13 fuel.

### A building fire next to housing

Use the [district replay](../scripts/qa/season/README.md#industrial-fire-through-dawn)
with the private Mac package on Experimental 26732583. The factory case
[cooled in both runs](qa/settlement-season.md#which-building-caught-fire).
The paper warehouse is a different test of spread, warning frequency and
the transition to the next day while fire is active.

Two runs on the same ZIP (`856155b9c376`) gave the same active cells
through step 25. The first difference at step 26 coincided with the
scheduled wind change. At dawn there were 390 and 3 horizontal tiles
with fueled flames respectively. The warehouse still stood in both.
The second run repeated the earlier ZIP by mistake. It reproduced the
excess alerts and failed the new reminder check. The comparison
below postpones the next wind change to isolate that input. Avoid
comparing total warning counts as if the fires were identical.

The revised package (`7c5d3a60c880`) matched the earlier active fields
through step 25. The opening building warning still focused the warehouse.
In both older runs the same site interrupted again at steps 14 and 26.
In the new run its next reminder came at 31. All nine building alerts
passed the spacing check across the district. Seven choking alerts were
separate, including two on the same step as building warnings. At settlement
zoom, floating warnings covered the housing. See the spacing check below.

This time the last fueled flame was at 240 and the last smoke at 249.
The map was cold at dawn with ash in 903 cells. The full 60-step cooling
criterion remains unproven for the warehouse. The test started with a
forced ignition and no local responders. It says nothing about the
likelihood of that fire in an ordinary game.

#### Does the wind explain the different outcomes?

Three more warehouse runs used the same extracted Mac player ZIP
(`7c5d3a60c880`), seed, opening cells and air, spark and 250 dispatch times.
The [observer](../scripts/qa/season/district_weather.py) sampled native
wind after each step. Two copies deferred the next wind change until after
dawn. Their active cell recordings matched byte for byte across all 250
steps. Resident smoke alerts differed, so the colonies were still moving
independently.

| Wind during the trial | Peak burning tiles | Tiles that burned | Burning at dawn |
| --- | ---: | ---: | ---: |
| Opening 41% wind held, both runs | 90 | 272 | 2 |
| Native changes at 26 and 227 | 275 | 718 | 249 |

Counts merge floors and require burning fuel. All three matched through
step 25. At 26 the native wind turned from mostly east to mostly west and
rose to 88%. Flame, heat, smoke and ash first differed on that very step.
This supports a weather explanation for this warehouse. It doesn't prove
that every settlement replays identically under fixed wind or isolate the
effect of direction from strength. Keep native wind in play and use the
held copy for repeatable comparisons.

#### Reading the map during a fire

Run `heat-view.ts` on the pinned drought replay. In the extracted Mac
kit `30db44ca20e4`, the gold arrow on all four layers matched the projected
wind within half an octant. Turning the camera while paused changed the
arrow from upper right to upper left at the same 12% strength. Both views
showed 419 hot columns. The resource counter above the panel stayed visible.
The field advanced after unpausing.

The [marker check](../scripts/qa/season/DistrictMarkers.cs) inspected
native priority statuses at 12 checkpoints in another held warehouse
replay (`2bb09902a841`). At step 72 the colony had 48 hot structures
sharing nine heat icons. Three cooled structures shared two damage
icons. All 24 hot paths had a selection warning only. At step 240 there
were 86 repair warnings with 14 floating icons. The native statuses
still identified each affected structure. Review both close and distant
views because these are map counts, not on-screen counts.

Compared with the earlier held ZIP, dispatch times, sampled wind and all
250 active field recordings matched byte for byte. Resident behavior
and warning timing varied. This does not measure frame cost.

In the same kit, the Iron Teeth platform check found one floating repair
icon for three damaged platforms. Replacing the middle platform removed
its damage warning and scorch. Both neighbors retained their warnings
and shared one icon at the order and on a separate completed-order load.

#### Does the Fire Bell protect the warehouse?

Use the [three warehouse bell trials](../scripts/qa/season/README.md)
on separate Day 452 copies. The first matched pair used Mac Experimental
kit `2bb09902a841` and held the wind through dawn. Both had a keeper by
step 4. Only the staffed brigade had permission to borrow volunteers.

| Workplace permission | Tank throws | Peak burning tiles | Tiles ever burning | Still burning at dawn | Damaged buildings and stockpiles at dawn |
| --- | ---: | ---: | ---: | ---: | ---: |
| Off | 0 | 89 | 271 | 2 | 104 |
| On | 5 | 85 | 270 | 5 | 104 |

The active fields first differed at step 20, when the first bucket hit
the warehouse. Both trials had a second burning tile inside its footprint
by step 14. The bucket put out the ignition tile, but the neighboring tile
kept burning. Spread beyond the warehouse footprint moved from step 21
to step 27. The ignition tile caught again at step 33, eight steps before
the next throw. The brigade spent 84 volunteer steps. Its five buckets
accounted for only part of the net 40-unit tank draw. Both districts
had 280 saved damage points across structures and stockpiles at dawn.
A lower peak alone gives little evidence of protection. Repeat with a
nearby shore and measure time to the first throw and damage after cooling
before changing the power of a bucket.

At a different, placement-valid entrance the bell had no district.
With kit `49327b0e157e` the panel and opening alert both called for
a path, matching the game's unconnected building warning. All 58
workplaces had permission, yet nobody took a bucket.

In a connected repeat with kit `53866d3bf762`, six tank pickups led
to four throws and two returns. No water remained with volunteers at
dawn. Between trips the panel showed a new search and never asked for
tank space on the basis of a partial shore search. The different trip
timings illustrate why a single pair cannot settle balance.

#### Can a nearby pond stop the warehouse fire?

Use the [warehouse water supply trials](../scripts/qa/season/README.md#warehouse-water-supply).
Mac Experimental kit `53866d3bf762` used the same excavated tile, wind,
permissions and starting tank stock of 1159 in both copies. The only
basin difference was 0.8 m of clean water. Ordinary hauling continued.
The first active field difference came on the first shore throw at step 15.

| Basin | Throws | Peak burning tiles | Tiles ever burning | Damaged structures and stockpiles at dawn |
| --- | --- | ---: | ---: | ---: |
| Dry | Four from storage | 84 | 267 | 104 |
| Filled | Two from shore | 2 | 2 | 1 |

Both trials had a second burning tile at step 14. The shore crew put
out both tiles at steps 15 and 18. Smoke cleared after step 19 and heat
after 21. With the dry basin, the first tank throw arrived at step 20,
the fire crossed the warehouse footprint at step 27 and four tiles were
still burning at dawn. This pair measures one layout and one dispatch
sequence. It does not establish typical losses or either faction's win rate.

The original colony also exposed a planning problem. A delivery had
reserved the last slot in a 1199/1200 tank. Even with a usable 0.9 m
pond, the previous code needed room for a possible return before
dispatching a shore crew. The first response came from the tank.

With `72741171fec0` and tank backup **off**, the first volunteer left
at step 7 while storage was at 1200/1200. Two buckets came from shore,
neither drew from the tank, and the fire ended at step 18. One damaged
building remained at dawn. Check cancellation separately in the native
bench. A full destination must never force a deposit or erase a bucket.

#### Can a floodgate protect the warehouse?

Use the [warehouse floodgate trials](../scripts/qa/season/README.md#warehouse-floodgate).
Mac Experimental 1.1.2.9, private kit `df608545c01e`. The same day 452
settlement started with 92 adults, eight kits, 745 paper and a fixed
wind through dawn. A single spark started at the warehouse entrance.
The reservoir was one tile across, with a road between its gate and the
warehouse. All three sensors first signaled at fire step 5.

| Gate when hot | First water at entrance | Peak burning tiles | Tiles ever burning | Damaged structures and stockpiles at dawn |
| --- | --- | ---: | ---: | ---: |
| Disconnected | None | 92 | 274 | 106 |
| 0 m | Step 7 | 1 | 1 | 0 |
| 0.85 m | Step 7 | 1 | 1 | 0 |

With the gate disconnected, the fire crossed the warehouse footprint
at step 21. With the gate connected, the first flame went out at step
7, the output switched off at step 8 and the last heat was at step 11.
The two connected runs had the same active fire, heat, smoke and ash
through dawn. The water behaved differently. The lower gate left about
0.05 m in the reservoir when the signal cleared. The higher setting
left 0.29 m, yet the entrance was wet at 150 fire steps compared
with 12 for the lower gate. These are sampled
depths in one layout. A gate setting does not specify how much water
will reach the fire.

The 0.85 m case is a balance check worth keeping. At step 7 only
0.00068 m had reached the entrance, compared with 0.091 m in the
fully open case. That version saturated the fuel cell at
either depth. By step 9 the shallower release had delivered 0.102 m
at the entrance. This trial cannot establish whether an isolated
trickle would protect a larger fire.

In a separate run with the gate set to zero, we saved after step 6 with the sensor
reading 8 and the gate input on. Finishing the current game tick had
already brought a film of water to the entrance. Reloading paused
preserved the circuit, water map, fire state, Wildfire components and
stored goods. All 244 remaining dispatches matched the uninterrupted
run for active field cells, heat readings, gate signals and water
contact at the entrance. The largest difference in sampled water
depth across the four tiles was below 0.000001 m.

#### How much water reaches the fire?

Three disposable copies of the same day 452 district used the extracted
0.1.0.33 Mac kit (`9bfb7bcc0467`). All held the wind constant and opened
the same gate fully on the first high signal at step 5. The observer
charged the one-tile pond directly. The 100 residents went about their
normal jobs. The warehouse held 745 paper at ignition.

| Starting depth | Furthest observed contact | Peak burning tiles | Damage records at dawn |
| --- | --- | ---: | ---: |
| 0.05 m | Pond only | 92 | 106 |
| 0.20 m | Road at step 7 | 92 | 106 |
| 0.40 m | Warehouse at step 7 | 1 | 0 |

The first two runs both reached 274 distinct horizontal tiles. Their
fields differed starting at step 9. In the last run the entrance
was only 0.0031 m deep at step 7, yet that extinguished the fire
immediately. The water rose to 0.0447 m at step 8 and peaked at
0.0558 m at step 9. These observations motivated depth-dependent
wetting. Repeat the [gate comparison](../scripts/qa/season/README.md#warehouse-floodgate)
after changes. Check when heat and flame disappear separately from the
first positive depth. The volumes depend on the road and terrain.

On 0.1.0.34 the same 0.40 m release left the fire burning in 0.0031 m
of water at step 7. It went out in 0.0447 m at step 8 and no damage
remained at dawn. The 0.20 m release again stopped at the road and
left 106 damage records. A separate 0.90 m release reached 0.0912 m
at step 7 and extinguished the flame then. Reloading the last case
from step 6 reproduced the sensor, gate signals and active field
through all 244 remaining steps. The observer supplied the initial
fire and pond. Native water transport determined the depth at the fire.

### Reopen the warehouse district

Use the [warehouse follow-up](../scripts/qa/season/README.md#following-the-same-warehouse-district-through-recovery)
on the two day 453 saves above. On Mac Experimental 1.1.2.9 with private
package `72741171fec0`, both retained the exact Wildfire runtime snapshot,
entity settings and inventory through a new game process. Each advanced
461 fire steps in 768 native ticks. The dry case still had six burning
cells on reload. Its last fueled flame was at step 18, its last smoke
at 22 and its last heat at 43. The bank case stayed cold. Their respective
104 and one damaged structures remained damaged at the next dawn. The
cooling check allows deposited ash to stay. These are two continuations
of the original incidents, not independent balance samples.

### Rebuild a damaged power line

Use the dry district at day 454. On Mac Experimental with private package
`15efbbfd3cb1`, a lower Vertical Power Shaft supporting another shaft
refused replacement with no entity or fire snapshot changes. The neighboring
span with nothing resting on it started as an empty construction site. Ordinary builders
brought one gear, two logs and two planks. Gear stock in the damaged
warehouse went from 930 to 929. At fire step 47 the finished shaft
had its original orientation and both direct mechanical links. This
checks reconnection, not power output under load. The live case covers
a Folktails vertical shaft. Exercise the horizontal and Iron Teeth
versions before treating them as playtested.

On a separate copy, ordering the shaft farther down the line produced
a native district access warning **after** the old shaft was gone. Its
site received no goods all day. With `1dd066e0fa5e` select that shaft
before ordering. Confirm the warning appears while it is still intact.
Select the reachable span and check that the warning is absent. The
player can still queue work while arranging access.

The same package also reopened the repaired district on day 455.
Through the first fire step the replacement still connected to its
two neighbors, kept its full material backing and showed no new
rebuild action. Of those three shafts only the replacement had fuel.
The other 103 damaged structures kept their recorded damage.

Repeat the [warehouse recovery comparison](qa/settlement-season.md#december-19--from-a-warehouse-fire-to-a-carrot-field)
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

Use **Clear planting area** on one of two adjacent fertilized crops. Select
each crop. Only the cleared one should say “No planting order”. Save and
reload. Both doses and fertilizer marks should remain, with a planting
order only on the untouched tile.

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

Use the [day 218 Iron Teeth copies](../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag)
with the same player package. Mac Experimental 1.1.2.9, private build
`25927f5aa94f`, showed two loose fertile ash units and 25 under living
plants. Three locator presses visited the upper site, the lower site
and then the upper site. The click-through marker identified the tile
under the canopy. Check both camera targets and the marker in the images.

The opening field contained 41 units across the map. Before either
worker set out, one upper unit cleared above an oak already holding two.
This happened with either priority. Use the settled 40 as the baseline
for labor. The fertile priority yielded one paid pickup. Native cargo
and the flag reservation survived a restart at fire step 1462. The flag
received one unit and 39 remained in the field. The reloaded native
clock opened one game tick earlier than the save, while the fire field
and phase matched. The unavailable contaminated priority instead let
the same flag produce three berries. All three left its output inventory
before dawn. The flag retained its priority.

With no priority, the public 0.1.0.7 control produced three berries and
collected no ash. The automatic gathering trial on the same day produced
three berries and collected two fertile units. The first came from bare
ground. A farmer harvested the kohlrabi at the second site before the
first delivery, leaving another unit loose. The other 38 stayed in the
field. Reloading the first carrier restored the job and capacity reservation,
delivered one unit and left the field unchanged. Farm timing can change
the second opportunity. Compare the actual sites and receipts.

### Two flags with overlapping work areas

On the same Iron Teeth save the `pair` observation runs for 96 fire steps.
With `25927f5aa94f` two workers set out for the same unit on steps 2 and
3. Both began gathering. Only one obtained a receipt and the other lost
the trip. Three units reached storage in the observation period.

With `df608545c01e` the second worker skipped that trip. Both later worked
on different deposits at the same time. The two flags held one and three
units respectively, with 36 left in the field. The earlier save fails
the new check on the outbound checkpoint. This comparison demonstrates
one avoided trip. Harvest totals also depend on planting and travel.

### Losing the flag during an ash delivery

[Reproduction and controls](../scripts/qa/season/README.md#demolish-a-flag-before-the-gatherer-returns)
use an Iron Teeth day 218 copy on macOS Experimental 1.1.2.9. Removing
the destination on 0.1.0.2 left one unit of fertile ash in native hands
without a reservation. Reloading that save emptied the hands before the
first work tick. The job still expected the unit and saving failed.

The local candidate with adapter hash `b4938372964b` used the 0.1.0.2
bundles. With the flag standing, one unit reached its inventory. With
the flag removed, one unit reached a native recovered goods pile. The
same candidate recovered the stranded 0.1.0.2 save, preserved the unit
in a paused save and put it down by the fifth fire step. The pile and
its unit survived another reload. No trial charged the ash field twice.
These checks cover fertile ash and a valid pile site.

On day 217 the Iron Teeth gatherer carried one contaminated unit from
an oak burn. In 0.1.0.3, saving immediately after demolition retained
the obsolete workplace reference. Reload removed that reference and
preserved the ash. The worker left one unit in a recovered goods pile.

With an empty warehouse accepting contaminated ash, the worker instead
reserved a space there. At fire revision 3 we switched that warehouse
back to kohlrabi. The game still reported reserved capacity with an ash
limit of zero. At revision 10 the worker in 0.1.0.3 was still returning
to that warehouse. The trial stopped before arrival. This reproduces
the stale reservation, without establishing a player crash.

The local candidate with adapter hash `f493f11aa181` used the 0.1.0.3
bundles. The same switch left exactly one contaminated unit in a pile
by revision 10. Reloading the original save at the switch also preserved
the unit through a paused save and recovery. With the filter unchanged,
the empty warehouse received it. With 106 kohlrabis still inside, the
warehouse could not accept ash and the gatherer left a pile. All four
trials preserved every field cell’s ash quantity and grade.

### Industrial spark at the Bakery

[Reproduction and controls](../scripts/qa/season/README.md#bakery-accident-and-response)
use a private day 452 Folktails district on Mac Experimental 1.1.2.9.
We advanced only the saved Wildfire clock to four steps before a known
winning roll. The normal player package sampled 64 of 2,019 sources at
step 21,600. The roll was 0 against 1/64 in temperate weather. This
isolates a successful accident. It cannot establish its frequency.

On 0.1.0.4, making room for five loaves allowed production at the
staffed Bakery. It caught fire at (48, 40, 5). Losing the first flour
triggered a blast. The first save with a flame already lacked the Bakery
and two paths. Pausing that same workshop kept it out of the draw.

The candidate (`55f43c7d37ac`, 0.1.0.4 bundles) kept the original
Bakery through the first flame. Flour dropped from 38 to 37. The alert
named the Bakery and focused on that tile. The stock panel explained
the risk before ignition. Paused and full-output controls reported an
idle workshop. In both controls the same roll started a fire at a dead
pine instead. Pausing prevents a local accident, and other sources in
the settlement remain eligible.

In two restarts from the same first flame on the initial prototype
(`999c77a8d32b`), the unattended fire exhausted the first tile at age
22 and the Bakery was gone by age 32. In the other restart the observer
added one unit of native water at (48, 41, 5) at age 5. The next step
was still dry. At age 7 water reached the fire and put it out. The same
Bakery remained at age 32 with 33 flour, two fuel bands on the original
tile and no further fire. No blast fired in the wet trial. This proves
that the outcome can change through native water, without establishing
a fixed response window or a volunteer travel time.

The final candidate repeated the wet restart from its own first-flame
save. It matched the prototype at water contact, extinction and the
last checkpoint. Its uninterrupted dry run also reached burnout on the
original tile at age 22.

### Can the district reopen the Bakery?

The water trial continued on macOS Experimental with the rescued Bakery
still holding 33 wheat flour and 184 bread. With both warehouses full,
0.1.0.5 still had 29 flour and 170 bread in the workshop 380 steps later.
The old panel offered no reconstruction.

In the first rebuild trial, the observer made room for 400 units in
each full warehouse on a separate copy. The button stayed disabled
while the Bakery still had goods. Native hauling cleared its inventory
in 20 steps. The observer invoked the panel order and compared saves
while paused. Exactly one building changed identity. Its orientation,
flip, Bread recipe and staffing settings survived. The furnace lost its
remaining charge. The replacement received no stock or construction
credit. No unrelated entity or packed fire field changed.

On reload the empty order survived. By step 222 of this restart ordinary
builders had finished the workshop for 10 gears, 15 logs and 15 planks.
It was still short a worker during the next shift. Rebuilding restores a
workplace, and the district still needs someone to run it.

The first watch timed out after 900 steps without observing bread.
In the repeat with the final candidate (`f3040c5e9860` and 0.1.0.5
bundles), the observer set very high workplace priority on the damaged
Bakery before ordering reconstruction. Native hauling again emptied it
in 20 steps. The preference survived replacement, saving and reloading.
Builders finished at step 221 after reload. By step 261 the Bakery held
five bread and had started the next batch. The observer assigned no
individual workers. Grill and Smelter coverage is limited to native
blueprints and shared guard tests.
