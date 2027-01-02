# Wildfire

[Wildfire](https://steamcommunity.com/sharedfiles/filedetails/?id=3730392791) brings fire into Timberborn’s water management, settlement planning and recovery.

[Install or update the Mac playtest](#mac-playtest) · [Windows x64 test](#windows-x64-playtest) · [Manual Mac download](https://ustice.github.io/Timberborn-Wildfire/playtest/) · [Report a problem](docs/release/support.md)

## Mac playtest

Select **Experimental** under Timberborn’s Game Versions & Betas in Steam. Wait for the update to finish and save your settlement. The stable branch can crash even if its version number looks identical.

Paste this line into **Terminal** and press Return. Use the same line for future updates. If the first connection fails, it tries a second GitHub address for the same installer.

```sh
for url in https://raw.githubusercontent.com/Ustice/Timberborn-Wildfire/58f73bf6d0109df48810b62e455bf3e6ed8c852c/scripts/playtest/Update-Wildfire.command https://api.github.com/repos/Ustice/Timberborn-Wildfire/git/blobs/cf8a6ec59784ae5ce9175c2dbe4401efdec62ef3; do wf=$(curl -qfsSL --connect-timeout 15 --max-time 45 -H 'Accept: application/vnd.github.raw+json' "$url") && break; done && /bin/zsh -f -c "$wf"
```

The [Mac installer](scripts/playtest/Update-Wildfire.command) downloads the latest verified playtest, checks its SHA-256 and installs it in `~/Documents/Timberborn/Mods/Wildfire`. If the game is open, it asks before quitting. It keeps the previous folder in `~/Documents/Timberborn/Wildfire Backups` and starts Timberborn through Steam.

If you saw `Another updater may be running`, wait for any other Wildfire updates to finish and copy the current command above. If it asks about an older update, type `y` only if you’re sure the other updater has stopped. Press Return to cancel if you’re unsure. Leave hidden files and folders in place.

The installer checks Steam’s library list, including games on external drives. Before starting the game, it checks that Steam has both selected and installed Experimental. If it asks you to confirm the branch, check **Game Versions & Betas** in Steam first. Type `y` and press Return only when Experimental is selected and the update is complete. Press Return alone to cancel.

Enable **Wildfire** in Mods and restart if prompted. Use a separate save. For a manual install, the [download page](https://ustice.github.io/Timberborn-Wildfire/playtest/) links to the matching guide and [earlier builds](https://github.com/Ustice/Timberborn-Wildfire/releases). [Report a problem](docs/release/support.md) with the build number and Steam branch. Keep saves and logs private.

For the Folktails, try **Water → Misting Tower** beside a busy path. The operator uses water to cool the street and settle smoke as ash. [See how to aim it and protect drinking water](docs/firefighting.md#keeping-a-street-clear).

For the Iron Teeth, try **Power → Smoke Fan**. Connect 50 HP and aim across the path. Check **Smoke** view for drifting smoke where Wardens walk back, even on open ground.

## Windows x64 playtest

[Download the Windows ZIP](https://github.com/Ustice/Timberborn-Wildfire/releases/download/windows-test-0.1.0.138/Wildfire-0.1.0.138-Windows-x64-Experimental.zip) · [Instructions and first test](docs/release/windows-test.txt) · [Checksum and release notes](https://github.com/Ustice/Timberborn-Wildfire/releases/tag/windows-test-0.1.0.138)

**We need Windows testers.** Build 0.1.0.138 targets Timberborn 1.1.2.9 on **Steam Experimental**. We compiled the Direct3D shaders and checked the package on a Mac. In-game Windows testing is still pending. The stable branch can crash, even with the same version number.

With the game closed, extract the ZIP and copy only the `Wildfire` folder into `Documents\Timberborn\Mods`. Enable Wildfire in Mods and restart if prompted. Use a new settlement. [Tell us how it went](https://github.com/Ustice/Timberborn-Wildfire/issues), including your graphics card and whether you could see fire and smoke and reload a save. Keep logs and saves private.

## Development builds

Follow the [Mac playtest guide](docs/release/playtest.txt) or the [Windows instructions](docs/release/windows-test.txt) for your download. The [firefighting guide](docs/firefighting.md) covers both factions. If you received a newer ZIP directly, use the instructions that came with it.

Development happens on `main`. Read the [gameplay design](docs/DESIGN.md) for intent and the [architecture](docs/ARCHITECTURE.md) for the existing implementation. The [Forest Watch playtest](scripts/qa/forest/README.md#play-forest-watch) follows an autonomous water delivery in a disposable settlement on the development Mac. [Explore the recorded trials](https://ustice.github.io/Timberborn-Wildfire/).

Use [GitHub milestones](https://github.com/Ustice/Timberborn-Wildfire/milestones) in numbered order. Pick an open issue in the earliest unfinished milestone. When pausing substantial work, leave the tested commit, outcome and next unresolved question on that issue. Older issue templates and dated notes provide context only.

The [documentation index](docs/INDEX.md) includes the original [simulation specifications](docs/BASELINE.md) and [research](docs/research/native-water-and-fire.md).

## Project layout

- `src/Wildfire.Core/`: packed cells, field formats, parameters, fixtures, and simulator contracts.
- [Counterpoint](https://github.com/Ustice/Counterpoint) powers the adaptive score. [Conduct it in your browser](https://ustice.github.io/Counterpoint/).
- `src/Wildfire.Cli/`: seeded scenario preview and fixture export.
- `src/Wildfire.Unity/`: compute abstractions, shaders, and the Unity batchmode harness.
- `src/Wildfire.Timberborn/`: native compute binding, runtime, gameplay, visuals, persistence, and QA bridge.
- `tests/`: .NET and TypeScript tests.
- `scripts/`: development, packaging, deployment, and QA tooling.
- `docs/`: design, architecture, validation, reference material, and dated history.

## Development

Use Bun and .NET 10. The packaging tests also use `zip` and Python 3.8 or newer. Run these checks from the repository root.

```bash
bun install --frozen-lockfile
bun run typecheck
bun run blueprints:check
bun run test:portable
bun run test:scripts
dotnet run --project src/Wildfire.Cli -- --scenario=single-ignition --layer=0
```

The music adapter and its portable tests [import a pinned Counterpoint release](scripts/music/README.md#reuse-the-playback-engine) from GitHub on the first build.

The portable suite runs the checked-in Core, CLI, music and compute-contract tests without Timberborn. Shader tests are reported as skipped unless explicitly enabled. The full `dotnet test Wildfire.slnx` suite additionally requires compatible installed Timberborn managed assemblies. Shader execution needs a licensed Unity Editor and compute-capable graphics. See the [validation runbook](docs/TEST_PLAN.md) for commands and the limits of each check.

## License and credits

[Embers on the Wind](scripts/music/README.md), the original Wildfire score and recordings by Jason Kleinberg, is licensed under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). See the [music credit](NOTICE.md#music-license) for attribution and scope.

The [MIT License](LICENSE) covers original Wildfire code and tools only. Game assets, artwork, screenshots and third-party material are excluded. See [credits and scope](NOTICE.md) and the [release asset inventory](docs/release/asset-sources.md).
