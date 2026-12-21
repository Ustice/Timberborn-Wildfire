# Reporting a Wildfire problem

For a private playtest, reply to the person who sent you the build. For a public report, [search existing issues](https://github.com/Ustice/Timberborn-Wildfire/issues) first. If you don’t find a match, open a [gameplay report](https://github.com/Ustice/Timberborn-Wildfire/issues/new?template=bug.md) for problems during play or a [compatibility report](https://github.com/Ustice/Timberborn-Wildfire/issues/new?template=compatibility.md) for installation and mod conflicts.

**Keep saves and logs private.** If a video won’t attach, describe the steps or add before and after screenshots. Crop them to the game and check for personal details. Include the selected building and nearby paths. For a pause, include the game speed, population, what was burning and how often it happened.

## Identify the build

Include the Timberborn version and branch. For a manual install, copy the ZIP filename exactly. Two test builds can share a version number. If you received a SHA256.txt file, you can check the download in Terminal on Mac. Type `shasum -a 256` followed by a space, drag the ZIP into Terminal and press Return. Compare the first 64 characters with the supplied checksum. If they differ, keep the ZIP out of Mods and tell the sender.

## When the game closes before the menu

Check **Game Versions & Betas** in Steam against the branch listed on the download page. See [Timberborn’s branch instructions](https://steamcommunity.com/app/1062090/discussions/4/3195864334794799969/). Wait for any updates to finish. Test the menu without mods before re-enabling Wildfire. Keep your existing saves closed.

If the same branch also fails with mods disabled, try [Steam’s game file check](https://help.steampowered.com/en/faqs/view/0C48-FCBD-DA71-93EB). Report which combination starts successfully. A branch switch may replace game files, so success after a switch leaves more than one possible explanation.

## Check the game log

Before starting Timberborn again, open the [game log](https://timberborn.wiki.gg/wiki/Game_Directories) in a text editor.

- On Windows, paste `%USERPROFILE%\AppData\LocalLow\Mechanistry\Timberborn` into File Explorer’s address bar and open `Player.log`.
- On Mac, press Shift-Command-G in Finder and enter `~/Library/Logs/Mechanistry/Timberborn/Player.log`.

1. Look for `Wildfire (v` in the mod list to check which version loaded.
2. Search for `wildfire_timberborn_compatibility_probe_result` and check for a failed probe. If the game stopped, look for the first error near that point.
3. Report the probe name or exception type and summarize what failed. Omit paths, usernames, identifiers and save names. If there is no log, describe the last screen you reached.

## Test a conflict safely

Keep the original save and its required mods together. Try to reproduce the problem in a fresh settlement with Wildfire alone. If it works, add the suspected mod and its dependencies to a fresh test and repeat the same steps. Include both results and the enabled mod order. If a problem starts only after reloading, describe what the beavers were doing when you saved.
