# Wildfire Release Versions

## Windows x64 test builds

Use a clean checkout with the same `src` and `build` as the published Mac playtest. The two platforms share the game data, managed assemblies and notices. The Windows package replaces the four Unity bundles, their manifests and the platform description. It adds a Windows testing guide outside the mod folder.

On the development Mac, use the project’s licensed Unity editor with **Windows Build Support (Mono)**. Close Timberborn and Unity. Install Bun, uv and the GitHub CLI. Choose fresh output directories. For example, with the path to the Unity executable in `UNITY` and the downloaded numbered Mac ZIP in `MAC_ZIP`, run

```sh
bun scripts/playtest/windows-bundles.ts "$UNITY" artifacts/win-138
uv run --script scripts/playtest/windows.py 0.1.0.138 "$MAC_ZIP" artifacts/win-138/bundles artifacts/win-138/kit
```

The builder keeps graphics enabled for the editor probes. The packager verifies the published Mac digest, file inventory and source revision, checks both DLLs for AnyCPU, then reads the Windows bundles to verify target, asset names, CRCs and Direct3D kernels. It checks each ZIP member against staging. The tools only create local files.

A Windows test release uses a separate `windows-test-<version>` prerelease tag. Keep the numbered Mac channel and Workshop separate. Verify the downloaded ZIP against `SHA256.txt`. Collect [in-game Windows results](windows-test.txt) before claiming Windows support.

## Automatic Mac playtests

The mod folder carries the repository’s `LICENSE` as `LICENSE.txt` and
`NOTICE.md` beside the manifest. The release validator compares both with
the source commit before packaging for players or staging for Workshop.

Building a ZIP requires `zip` and Python 3.8 or newer on the build machine.
The [verifier](../../scripts/verify-release-zip.py) uses only the Python
standard library. It reads each member directly, checks its CRC and compares
its bytes with the staged files. Players do not need Python to install Wildfire.

The [current Mac download](https://ustice.github.io/Timberborn-Wildfire/playtest/)
points to a numbered prerelease. Group related changes into a playtest
when there is something useful to try. A player fix can ship on its own.
After CI passes, the Mac automation runs `bun run playtest:publish` using
the local checkout, licensed Unity, installed Experimental game and GitHub CLI. It never
pulls or runs a pull request from GitHub. A sleeping or busy Mac can
delay an update. Mac package preparation and Unity checks defer while
a Mac application from a Steam library is running.
After publication, check the page link and compare the public ZIP with the verified SHA-256 digest.

- The local branch must be clean and match the tip of `main`
  on Ustice/Timberborn-Wildfire. The push CI for that exact commit must
  pass. Documentation or test changes alone do not need another download.
- Run `zsh -f scripts/playtest/test-update.zsh` on macOS to check the
  installer with a disposable home, synthetic ZIP and simulated Steam.
  The README pins an installer revision. When the script changes, test
  it and pin both README URLs to the same script using its commit ID
  and Git blob ID. The script selects the latest verified game package
  each time it runs.
- Run `bun run playtest:prepare` for the same checks without publishing.
  The publisher omits authoring assets, Workshop artwork, reference screenshots,
  status icon references and Grove media from its temporary export. It keeps
  the menu icon references and CSV fixtures. It discards the temporary tar,
  build outputs and staging copies as each phase finishes using them.
  It rebuilds the four Unity bundles, checks the ZIP against staging and runs
  the managed tests on the extracted package. Before the native Unity bench,
  it removes the adapter code and both .NET project files from the temporary
  export. It keeps the adapter’s `Data` folder so the bench can check each
  extracted file against its source. Unity still imports the local package in
  `Wildfire.Core/Combustion`. The bench checks both managed DLLs against
  the extracted player assemblies byte for byte. All cleanup stays
  inside the private build directory. The process does not install the
  mod, launch Timberborn, touch saves or require a new live playthrough.
- Only successful kits reach `release/verified/<commit>-<version>/assets`.
  The private receipt records all three hashes. Reusing a kit checks
  those hashes again. A Steam build change requires compatibility review.
- The next bare four-part version follows the last published Mac playtest.
  The build process passes the fourth component as `WILDFIRE_PLAYTEST_BUILD`.
  To reproduce the version from a numbered tag, set that variable to its
  fourth component before running `bun run release:playtest` on the tag.
  Automatic test builds share the Unreleased notes between milestones.
- The uploader stages only the Mac ZIP, guide and SHA-256 file in a
  draft. It checks every uploaded digest and the branch again before
  making the prerelease public. It never replaces old assets or promotes
  a stable GitHub or Steam Workshop release. Only the single file
  `playtest/index.html` on gh-pages changes after publication.
- Repeat the command to finish an interrupted matching draft or repair
  the page. A conflicting draft, tag, changed asset or lock needs
  inspection. Never remove a lock while another builder is active.

## Tagged releases

The manifest version, package version, release tag, and changelog entry identify the same release.

### Version Sources

- `scripts/release-manifest.ts` defines the version used by deployment and package validation.
- `CHANGELOG.md` owns the human-readable release notes for that same version.
- `bun run release:package` owns the packaged artifact name and ZIP validation.
- The automated release workflow uses `v<manifest-version>`, for example `v0.1.0.0`.
- For a manual GitHub prerelease of an already tested ZIP, use the bare four-part version, for example `0.1.0.1`. Validate it with `--tag 0.1.0.1`. This keeps the tag outside the automatic rebuild and upload workflow. Mark the release as a prerelease and verify the downloaded ZIP against the original SHA-256.

## Version Format

Use four numeric components:

```text
major.minor.patch.build
```

The first three components follow normal release meaning. The fourth component keeps the Timberborn manifest format explicit and should usually be `0` for public releases.

## Bump Rules

- Prerelease or internal validation builds: increment the fourth component, for example `0.1.0.1`, when the package needs a distinct installable identity before the public release.
- Patch releases: increment the third component and reset the fourth component to `0`, for example `0.1.1.0`, for compatible fixes or release-note corrections.
- Minor releases: increment the second component and reset patch/build to `0`, for example `0.2.0.0`, for new player-facing behavior, new settings, or meaningful compatibility changes.
- Release-candidate builds use the intended release version in the manifest and changelog. Candidate labels belong outside `manifest.json`; Timberborn expects four numeric components.

## Package Validation

1. Update the version in `scripts/release-manifest.ts`.

2. Add or promote the matching `CHANGELOG.md` entry.

   - Keep the heading exactly as `## [x.y.z.w] - YYYY-MM-DD` for a final release.
   - `Unreleased` is acceptable while preparing a package that has not been tagged yet.

3. Run the version validation before release handoff.

```bash
bun scripts/package-release.ts --no-zip --version 0.1.0.0 --deploy-arg --skip-build --deploy-arg --skip-asset-bundle
```

4. For a tagged release candidate or final release, validate the tag too.

```bash
bun run release:package -- --tag v0.1.0.0
```

5. Confirm the package output reports the same version everywhere.

Expected release package output includes:

- `manifest_version=x.y.z.w`.
- `release_version=x.y.z.w`.
- `release_tag=vx.y.z.w` when `--tag` or a release-tag environment variable is supplied.
- `changelog_entry=CHANGELOG.md#[x.y.z.w]`.
- `release_package_zip=.../Wildfire-x.y.z.w.zip` when ZIP output is enabled.

## Validation Contract

`scripts/package-release.ts` fails when:

- The generated manifest version is not four numeric components.
- `--version` does not match `manifest.json`.
- `--tag`, `WILDFIRE_RELEASE_TAG`, or a GitHub tag ref does not normalize to the manifest version.
- `CHANGELOG.md` does not contain a `## [manifest-version] - ...` entry.
- The package ZIP name does not include the manifest version.
