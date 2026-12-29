# Workshop Release Assets

## Private Mac playtests

Run `bun run release:playtest` from the development checkout on the build Mac. This builds the managed assemblies and Unity bundles, validates the ZIP and prepares a local folder under `release/testers/`. No Steam account or upload is involved.

To use an existing tested ZIP without rebuilding, run `bun scripts/package-playtest.ts /path/to/package`. Point it at the directory containing both `Wildfire/` and `Wildfire-<version>.zip`. The default is `release/package`, the output of `bun run release:package`.

The command prints the folder to share privately after testing. It contains just the ZIP, [tester instructions](playtest.txt) and `SHA256.txt`. The folder and ZIP filename use the first twelve characters of the ZIP’s SHA-256 so testers can identify their exact download even when two builds share a manifest version. The ZIP bytes remain unchanged. Repeating the command reuses an identical kit and leaves a modified folder alone. Keep the commit and test results separately. Keep saves and logs private.

The ZIP contains one Wildfire folder. Release builds omit local debug symbols and map the render graph’s caller path to `/_/Wildfire.Timberborn`. The package check scans both DLLs for the checkout path in UTF-8 and UTF-16LE. A managed string can carry the path even when there is no PDB.
Validation checks the two managed assemblies for the build directory and rejects
additional scripts, missing files and unexpected ZIP files. It also compares the decompressed bytes of every file with the staging folder, including both assemblies and every bundle. Use `bun scripts/qa/packaged/assemblies.ts` with `WILDFIRE_QA_PACKAGE` set to the trusted extracted Wildfire folder to verify the player DLLs. Test the extracted build in Timberborn before claiming in-game compatibility. The [Mac package trial](../TEST_PLAN.md#mac-package-trial) checks a disposable settlement with only Wildfire enabled. Include the tested game branch in the invitation.

## Listing and screenshots

Review the [asset sources and pending attribution checks](asset-sources.md) before publishing. Use the [draft copy and gallery order](workshop-listing.md) for the two-faction playtest. The local dry run uses its title, description and change note when there is no reviewed VDF. Keep screenshots, cover art and copy outside the installable mod folder.

## Testing the verified ZIP through Steam

On December 20 a new **private** Workshop item delivered the Mac Experimental playtest on Steam build 26732583. We used the signed-in desktop client and Steamworks. The private item has its own ID. The contest item was untouched.

- The clean subscription delivered all 93 files from .138 under `version-1.0/`. With the development mod moved aside and only the Workshop copy active, the game loaded a disposable .88 settlement at fire step 3678. All four bundles loaded. We advanced the settlement and saved at 3684.
- We installed the verified .137 package on that same subscription, then updated to .138. All 93 installed files matched their respective ZIPs. Twelve files changed, including the assemblies, four bundles and Misting Tower icon.
- We relaunched through Steam with only the updated Workshop mod enabled. The save reopened at 3684 with 785 ash entries and 4,148 owners. We advanced and saved again at 3688. We removed the test subscription and verified the original local installation and mod settings.
- This covers one settlement on Mac Experimental. Windows, stable and saves from other versions still need independent checks.

To stage a numbered ZIP, check out its exact source revision and set the build number. Supply an unused output directory, the trusted ZIP and the extracted Wildfire folder. The last command verifies a downloaded Workshop item in place. Point it at the item root containing `version-1.0/`.

```sh
export WILDFIRE_PLAYTEST_BUILD=138
bun scripts/qa/packaged/workshop.ts "$new_content" "$zip" "$extracted_wildfire"
bun scripts/qa/packaged/workshop.ts "$installed_item" "$zip"
```

These commands never contact Steam. Use the single-version check only on playtest items. A multi-version public item may have other legitimate folders. Keep the item ID and all trial paths in private records.

## Workshop staging

Keep `release/` as local Steam Workshop staging output. The durable Workshop thumbnail source and final upload preview live at:

- Source: `release/workshop/wildfire-workshop-thumbnail.png`
- Final upload preview: `release/workshop/wildfire-workshop-thumbnail.jpg`
- Generated background source: `release/workshop/wildfire-workshop-thumbnail-source.png`
- Provenance notes: `release/workshop/thumbnail-provenance.md`

Before publishing, regenerate the compressed Workshop preview image from the tracked source:

```bash
magick release/workshop/wildfire-workshop-thumbnail.png -resize 1920x1080^ -gravity center -extent 1920x1080 -strip -quality 82 release/workshop/wildfire-workshop-thumbnail.jpg
```

Build the Workshop content root before publishing:

```bash
bun run workshop:package
```

The Workshop package shape is deliberate:

- `release/workshop/content/` is the SteamCMD VDF `contentfolder`.
- `release/workshop/content/version-1.0/` is the Timberborn mod payload folder.
- `release/workshop/content/version-1.0/manifest.json` is the Timberborn mod manifest.
- The payload must include the same required shippable files as the release package, including `Scripts/`, `ComputeShaders/`, Timberborn data folders, and `Sprites/`.

Do not point the VDF `contentfolder` at `release/workshop/content/version-1.0/`, and do not upload `release/package/Wildfire-*.zip` as the Workshop item content. Steam stores the folder supplied by `contentfolder`; Timberborn then sees the versioned mod payload inside that Workshop item root.

The generated `release/workshop/wildfire-workshop-thumbnail.jpg` is referenced by the generated local VDF and is the file Steam receives as the preview. Steam rejects preview files at or above 1 MB, so the publish script generates a compressed JPG from the tracked PNG source and must not use the larger PNG as the upload preview.

Do not publish from `docs/assets/workshop/wildfire-workshop-cover-source.png`; that older cover source includes a fleeing beaver and is not the approved honest Workshop thumbnail.

## Local review without a Steam account

After building the Workshop payload, run the preflight.

```sh
bun run workshop:publish -- --dry-run --skip-preview
```

This reads the existing preview and checks the whole folder Steam would receive.
For the Mac playtest, put only the `version-1.0` directory in `content/`.
Keep logs, saves and gallery files outside `content/`. The helper checks
single-version items only. Relative content paths in a reviewed VDF resolve from
the project root. The helper writes the absolute path into the generated copy.

The dry run writes
`release/workshop/wildfire-workshop-item.generated.vdf` and a command with
the login details omitted in `release/workshop/last-publish-command.txt`.
It does not call SteamCMD. Keep both files local since they contain absolute paths.

With no reviewed VDF, the dry run drafts a [private listing](https://partner.steamgames.com/doc/api/ISteamRemoteStorage#ERemoteStoragePublishedFileVisibility)
with visibility 2. The default item ID is 0. An explicit `--published-file-id`
or `STEAM_WORKSHOP_PUBLISHED_FILE_ID` sets the draft target. Do not assume
the old contest item 3730392791 is the destination. Changing the visibility
of an existing item can hide it from subscribers.

## Review and publication

1. Review the generated file and save the approved choices separately in
   `release/workshop/wildfire-workshop-item.vdf`. Confirm the app ID, target,
   visibility, content folder, preview, title, description and change note.
   Keep the screenshots separate for the Workshop gallery. The helper only
   supplies the cover image.
2. Repeat the dry run. An existing reviewed file takes precedence over the
   Markdown draft. Refresh its copy manually for later updates. The helper
   rejects a conflicting item ID. Confirm that the generated file points to
   the intended content and cover.
3. Wait for Jason's approval of the specific release. A live upload requires
   SteamCMD on PATH, a publishing account and Steam Guard access. Use
   `bun run workshop:publish -- --skip-preview --user <steam-account>`
   to reuse the reviewed image. Omitting `--skip-preview` on a live run
   regenerates it with ImageMagick. Prefer the interactive Steam prompt
   with `STEAM_PASSWORD` unset.
4. Verify the resulting Workshop page, installed mod and visibility. Record
   the confirmed item ID and URL for the next update. Keep credentials,
   command logs and local paths out of release notes.
