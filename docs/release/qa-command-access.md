# QA command access in release

Local Debug and Release builds enable QA mutations by default. The file bridge
chooses access at startup from the compiled default and exact launch arguments.
Loading a save or changing player settings cannot change access.

Release and Workshop packagers pass `--release-qa-policy` to the deploy script.
It requires a fresh build with `-p:WildfireDevelopmentQa=false` and
`-p:WildfireReleasePackage=true`. The player build defaults to diagnostics
and excludes private probes. MSBuild imports environment variables, so
[the shared build rules](../../build/Timberborn.Trace.props) reset inherited
`DefineConstants` before the adapter, observer and tests add their own
symbols. This keeps a playtest shell from enabling development commands
or per-tick logging in a player package.

## Available commands

| Access | Commands | Behavior |
|---|---|---|
| Diagnostics | `help`, `status`, `qa-readiness` | Report registered commands, runtime state, and loaded-world readiness. `qa-readiness` does not prepare a fixture. |
| Diagnostics | `qa-soil-moisture-range`, `qa-ash-cell <index>` | Inspect native soil moisture or one simulator ash cell without changing the world. |
| Diagnostics | `qa-borrowed-duty-status` | Report an explicit development offer and current borrowed executor ownership; no recruitment. |
| Diagnostics | `qa-save-status <request-guid>` | Read the result of a native QA save request. |
| Diagnostics | `qa-frame-profile start <seconds>`, `qa-frame-profile status` | Sample frame intervals for 5 to 300 seconds or read the current profile. The settlement command host handles this separately, so it does not appear in bridge help. |
| Development | `qa-save-copy <request-guid> <QA-name>` | Queue a separate save of the loaded settlement. Check completion with `qa-save-status`. |
| Development | `qa-game-speed 0`, `qa-game-speed 1` | Pause or resume at normal speed. |
| Development | `qa-borrowed-duty-arm <donor-guid> <x> <y> <z>`, `qa-borrowed-duty-cancel` | Arm one explicit workplace offer or request its cancellation. Arm also requires `--wildfire-enable-borrowed-duty`; [controller semantics](../qa/borrowed-duty-native-prototype.md). |
| Development | `qa-delta-stimulus`, `qa-building-burnout-stimulus`, `qa-burn-duration-stimulus`, `qa-stored-material-stimulus` | Force heat, burn, or stored-material consequence scenarios. |
| Development | `qa-water-suppression-stimulus`, `qa-ash-water-stimulus` | Force water/ash suppression or washout inputs. |
| Development | `qa-fire-preset`, `qa-adjust-inventory` | Change simulator tuning or native inventories. |

The access policy allowlists the diagnostics above. Newly registered commands require development access unless their read-only behavior is explicitly reviewed and added to the allowlist. The historical `qa-fixture-readiness` command is not implemented or registered in the current bridge; it must not be treated as safe merely because of its name.

Disabled mutation requests return `status=failure` and `message=qa_mutations_disabled` before querying runtime state or invoking a handler. They are omitted from `help` and `known_commands`. Unknown commands still return an unknown-command failure. `help` and the `wildfire_command_bridge_ready` startup log disclose `command_access=diagnostics` or `command_access=development`.

## File requests

Use one controller and wait for a fresh reply before sending another request. Publish a complete request by renaming it to `WildfireQA/command-inbox.txt` in the game’s persistent data directory. The bridge reads and removes it before dispatch. It publishes a result line and an `updated_at_utc` line together in `command-outbox.txt`.

A command can succeed even if the reply cannot be written. In that case the log reports `wildfire_command_reply_unavailable` and the previous reply may still be visible. Check the settlement state before retrying a mutation.

## Deliberate development access

Local development builds already have access. To enable it in a packaged build, use a copied or disposable save and start Timberborn with this exact standalone process argument:

```text
--wildfire-enable-qa-mutations
```

There is no inbox command, environment variable, settings toggle, or saved-world value that enables it. Similar spellings and `--wildfire-enable-qa-mutations=false` are ignored; they do not override the compiled default. To force diagnostics in either build, launch with `--wildfire-disable-qa-mutations`. Disable wins if both exact arguments are present. Relaunching a packaged build without arguments also returns it to diagnostics.

For Steam, add the argument to Timberborn's Launch Options for the QA session and remove it afterward. Valve also documents the `steam://run/<appid>//<command line>/` launch format; a controller can request a single launch without changing saved Launch Options:

```bash
open 'steam://run/1062090//--wildfire-enable-qa-mutations/'
```

Respect the shared controller and launch guard before using that route. Confirm `command_access=development` in the new process log before issuing a stimulus; the URI alone does not prove the game received the argument. The one-shot route was verified in the [native Warden run](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/warden-native-charge-return-live.md): source `85961c2`, PID31274, fresh `command_access=development`, and a successful copied-save `qa-delta-stimulus`. Saved Steam launch options were unchanged. See [Valve's launch-parameter documentation](https://partner.steamgames.com/doc/api/ISteamApps#GetLaunchCommandLine).

## Files and packaging

The bridge uses `WildfireQA/command-inbox.txt` and `command-outbox.txt` beneath Unity's persistent data directory. On this Mac that is `~/Library/Application Support/Mechanistry/Timberborn/`. A loaded bridge reads and removes an inbox request, executes the gated command, then writes a result and UTC timestamp through a temporary outbox file. The outbox is replaced for each result. The existing single-request transport is for the sole QA controller, not concurrent clients; a stale outbox or the startup log alone does not prove that a newly loaded world consumed a command.

A pending mutation file cannot bypass diagnostic access. Development access intentionally permits forced changes, so inspect the inbox before starting a development session and use a disposable save. See [the QA runbook](../TEST_PLAN.md) for fresh-response and advancing-tick checks.

Deployment copies the mod manifest, compiled assemblies, four required macOS bundles, and selected game data directories. Package validation rejects source/test/docs/QA directories and source-code extensions. Repository launch, scenario-generation, inventory, publishing, and cleanup scripts are developer tools and are not copied into the player payload. The diagnostic bundle is intentional runtime support; bundle presence does not enable debug overlays. Visual debug visibility defaults to hidden and is controlled by the existing accepted release setting.

## Verifying a normal launch

Use a disposable copy of the [staffed Fire Bell settlement](../../scripts/qa/bell/README.md). Launch the game normally. Wait for the new process to identify the copy and report diagnostics access. After the world loads, request `qa-readiness`, `help`, `qa-delta-stimulus`, `qa-game-speed 1` and `qa-borrowed-duty-status` in sequence. Check each fresh reply against the corresponding game log entry. Both the simulator change and the speed request must return `qa_mutations_disabled`. The three reads must succeed. Check that the bell still puts out the fire and the volunteer returns.

On macOS Experimental, the .225 player package and a copy with the command changes at `0a6f916f` passed this check. A normal restart on the original package also passed. The two refusals matched byte for byte across all three runs. The first water-fetch observation varied by one step between the two control runs. The repeat control matched the changed adapter on every volunteer transition, the saved fire simulation and the water balance at tick 866.

Keep the separate opt-in restart check for release acceptance. After a development session, verify that the next normal process rejects a fresh mutation. The three runs above all started in diagnostics mode.
