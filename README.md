# Wildfire

[Wildfire](https://steamcommunity.com/sharedfiles/filedetails/?id=3730392791) brings fire into Timberborn’s water management, settlement planning and recovery.

[Download the Mac playtest](https://github.com/Ustice/Timberborn-Wildfire/releases/tag/0.1.0.1) for **Timberborn Experimental**. In Steam, check the selected branch before you start. The version number alone can look the same on both branches.

Choose `Wildfire-0.1.0.1-macOS-1fbb2268918d.zip` under Assets. Follow the [installation instructions](https://github.com/Ustice/Timberborn-Wildfire/blob/0.1.0.1/docs/release/playtest.txt) and [firefighting guide for both factions](https://github.com/Ustice/Timberborn-Wildfire/blob/0.1.0.1/docs/firefighting.md) for that download. Use a new settlement or a separate copy of a save.

[Report a gameplay or compatibility problem](docs/release/support.md). Include the ZIP filename and the selected Steam branch. Keep saves and logs private.

## Development builds

The [development playtest](docs/release/playtest.txt) and [current firefighting guide](docs/firefighting.md) cover features added since the public download. If you received a newer ZIP directly, use the instructions that came with it.

Development happens on `codex/wildfire-next`. Read the [gameplay design](docs/DESIGN.md) for intent and the [architecture](docs/ARCHITECTURE.md) for the existing implementation. The [Forest Watch playtest](scripts/qa/forest/README.md#play-forest-watch) follows an autonomous water delivery in a disposable settlement on the development Mac. [Explore the recorded trials](https://ustice.github.io/Timberborn-Wildfire/).

Use [GitHub milestones](https://github.com/Ustice/Timberborn-Wildfire/milestones) in numbered order. Pick an open issue in the earliest unfinished milestone. When pausing substantial work, leave the tested commit, outcome and next unresolved question on that issue. Older issue templates and dated notes provide context only.

The [documentation index](docs/INDEX.md) includes the original [simulation specifications](docs/BASELINE.md) and [research](docs/research/native-water-and-fire.md).

## Project layout

- `src/Wildfire.Core/`: packed cells, field formats, parameters, fixtures, and simulator contracts.
- `src/Wildfire.Cli/`: seeded scenario preview and fixture export.
- `src/Wildfire.Unity/`: compute abstractions, shaders, and the Unity batchmode harness.
- `src/Wildfire.Timberborn/`: native compute binding, runtime, gameplay, visuals, persistence, and QA bridge.
- `tests/`: .NET and TypeScript tests.
- `scripts/`: development, packaging, deployment, and QA tooling.
- `docs/`: design, architecture, validation, reference material, and dated history.

## Development

Use Bun and .NET 10. The portable starting checks are:

```bash
bun install --frozen-lockfile
bun run typecheck
bun run blueprints:check
bun run test:portable
bun run test:scripts
dotnet run --project src/Wildfire.Cli -- --scenario=single-ignition --layer=0
```

The portable suite runs the checked-in Core, CLI, and compute-contract tests without Timberborn. Shader tests are reported as skipped unless explicitly enabled. The full `dotnet test Wildfire.slnx` suite additionally requires compatible installed Timberborn managed assemblies. Shader execution needs a licensed Unity Editor and compute-capable graphics. See the [validation runbook](docs/TEST_PLAN.md) for commands and the limits of each check.
