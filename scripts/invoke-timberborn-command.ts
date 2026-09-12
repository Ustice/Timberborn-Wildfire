#!/usr/bin/env bun

import { existsSync, mkdirSync, readFileSync, renameSync, statSync, writeFileSync } from "fs";
import { dirname, join, resolve } from "path";

type InvokeOptions = {
  command: string;
  commandDir: string;
  help: boolean;
  requireAdvancedTick: boolean;
  requireNonzeroDelta: boolean;
  requireSustainedHeatCycles: number | null;
  requireWaterChanged: boolean;
  waitSeconds: number;
};

const home = process.env.HOME ?? "";
const defaultCommandDir = join(home, "Library", "Application Support", "Mechanistry", "Timberborn", "WildfireQA");
const inboxFileName = "command-inbox.txt";
const outboxFileName = "command-outbox.txt";
const knownCommands = [
  "help",
  "qa-ash-cell",
  "qa-frame-profile",
  "qa-ash-water-stimulus",
  "qa-adjust-inventory",
  "qa-borrowed-duty-arm",
  "qa-borrowed-duty-water",
  "qa-borrowed-duty-source",
  "qa-save-copy",
  "qa-save-status",
  "qa-game-speed",
  "qa-owned-start",
  "qa-owned-step",
  "qa-owned-status",
  "qa-owned-verify",
  "qa-owned-stop",
  "qa-owned-cell",
  "qa-owned-ignite",
  "qa-owned-dry",
  "qa-owned-rebuild",
  "qa-owned-checkpoint",
  "qa-owned-resume",
  "qa-native-water-cell",
  "qa-native-water-taint",
  "qa-native-ash-washout",
  "qa-native-soil-cell",
  "qa-borrowed-duty-cancel",
  "qa-borrowed-duty-status",
  "qa-building-burnout-stimulus",
  "qa-burn-duration-stimulus",
  "qa-delta-stimulus",
  "qa-fire-preset",
  "qa-readiness",
  "qa-soil-moisture-range",
  "qa-stored-material-stimulus",
  "qa-water-suppression-stimulus",
  "status",
];

const usage = `Usage:
  bun scripts/invoke-timberborn-command.ts [command] [options]

Commands:
  status                    Read-only Wildfire runtime status. Default.
  qa-readiness              Read-only loaded-game readiness summary.
  qa-frame-profile start <5..300 seconds>  Capture bounded game Update wall intervals without changing gameplay.
  qa-frame-profile status   Read capture progress or completed frame quantiles (not GPU timings).
  qa-borrowed-duty-status   Read-only pending offer and active borrowed worker state.
  qa-borrowed-duty-arm <donor-guid> <x> <y> <z>
                            Offer one development duty at an explicit workplace; Unity y is vertical.
                            Requires QA mutations and borrowed-duty process switches.
  qa-borrowed-duty-source <input-x> <input-y> <input-z> <shore-x> <shore-y> <shore-z>
                            Create one explicit fixed input; input z/shore y are vertical.
  qa-borrowed-duty-water <donor-guid> <source-guid> <shore-x> <shore-y> <shore-z> <fire-cell> <approach-x> <approach-y> <approach-z> <return-owner-guid> <inventory-component>
                            Offer one clean-source sortie; no mixed-water shipping policy.
  qa-borrowed-duty-cancel   Disarm the offer and request active borrowed duty return.
  qa-save-copy <request-guid> <QA-name>
                            Request a disposable QA save copy; poll qa-save-status for completion.
  qa-save-status <request-guid>
                            Read the result of that exact save request.
  qa-game-speed <0|1>       Pause or resume the native game through the QA service.
  qa-owned-start           Start an isolated owned session in a copied world (development build only).
  qa-owned-step            Reconcile native membership and advance that owned session once.
  qa-owned-status          Read its material identities and complete snapshot digest.
  qa-owned-verify          Require exact complete restore against the current native world.
  qa-owned-stop            Dispose the isolated session and explicitly discard its QA checkpoint.
  qa-owned-checkpoint      Include validated owned state in subsequent native QA saves.
  qa-owned-resume          Restore that state from the loaded native save; never initialize fresh.
  qa-native-water-cell INDEX  Read the authoritative native water column (development only).
  qa-native-water-taint INDEX Convert 0.02 native clean volume to contamination without changing volume (development only).
  qa-native-ash-washout INDEX Pair an actual GPU ash-removal receipt with native water contamination (development only).
  qa-native-soil-cell INDEX Read native soil candidates, saved levels and published gameplay contamination (development only).
  qa-owned-cell <index>    Read actual owned GPU material and identity at one cell.
  qa-owned-ignite <index>  Queue ignition in the isolated owned session.
  qa-owned-dry <index>     Prepare one dry owned GPU cell for a controlled fixture.
  qa-owned-rebuild <index> Rebuild a cold fully destroyed supported structure at full native cost.
  qa-ash-cell <cell-index>  Read-only simulator transport/read-model ash state for one cell.
  qa-ash-water-stimulus <clean|tainted>
                            Queue simulator-owned ash plus water contact on one imported burnable field target.
  qa-adjust-inventory <stored-materials|persistence-matrix|all-consequences>
                            Stock allowlisted fixture goods into live Timberborn inventory targets.
  qa-stored-material-stimulus <explosive|contaminated|all>
                            Queue heat on stocked explosive or contaminated inventory target occupied cells.
  qa-delta-stimulus [burnable|tree|selected-tree|contaminated-tree|beaver-exposure|toxic-beaver-exposure|vegetation|crop|storage|building|lodge|district-center]
                            Queue heat on an imported burnable field target or allowlisted burn-damage target.
  qa-building-burnout-stimulus
                            Queue heat and fuel depletion on a real pausable building target.
  qa-burn-duration-stimulus <low|medium|high>
                            Queue heat on an imported burnable target in the selected fuel band.
  qa-fire-preset <preset>   Select an allowlisted fire-simulation tuning preset.
  qa-soil-moisture-range    Read-only scan of Timberborn SoilMoisture values over terrain.
  qa-water-suppression-stimulus [burnable|tree|vegetation|crop|storage|building]
                            Queue water on an imported burnable field target.
  help                      Read-only command list.

Options:
  --command-dir <path>      Command bridge directory. Default: ~/Library/Application Support/Mechanistry/Timberborn/WildfireQA.
  --require-advanced-tick   Fail unless the result reports numeric tick_count greater than 0. Unpause a loaded save before using this.
  --require-nonzero-delta   Fail unless the result reports numeric last_delta_count greater than 0. Use after qa-delta-stimulus.
  --require-sustained-heat-cycles <count>
                            Fail unless qa_delta_stimulus_sustained_heat_completed_cycles is at least count. Use after qa-delta-stimulus and enough unpaused dispatches.
  --require-water-changed   Fail unless the result reports durable last_positive_water_changed_count greater than 0. Use after qa-water-suppression-stimulus or qa-ash-water-stimulus.
  --wait <seconds>          Wait for command-outbox.txt to update. Default: 5.
  --help                    Show this help.
`;

const fail = (message: string): never => {
  throw new Error(`[wildfire-command] ${message}`);
};

const requireValue = (args: string[], index: number, flag: string): string => {
  const value = args[index];
  if (!value || value.startsWith("--")) {
    fail(`${flag} requires a value.`);
  }

  return value;
};

const parseWait = (value: string): number => {
  const parsed = Number(value);
  if (!Number.isFinite(parsed) || parsed < 0) {
    fail(`Invalid wait value: ${value}`);
  }

  return parsed;
};

const parsePositiveInteger = (value: string, flag: string): number => {
  const parsed = Number(value);
  if (!Number.isInteger(parsed) || parsed <= 0) {
    fail(`${flag} requires a positive integer.`);
  }

  return parsed;
};

const parseArgs = (args: string[]): InvokeOptions => {
  const options: InvokeOptions = {
    command: "status",
    commandDir: defaultCommandDir,
    help: false,
    requireAdvancedTick: false,
    requireNonzeroDelta: false,
    requireSustainedHeatCycles: null,
    requireWaterChanged: false,
    waitSeconds: 5,
  };
  let skipNext = false;
  const commandParts: string[] = [];

  args.reduce((_, arg, index) => {
    if (skipNext) {
      skipNext = false;
      return undefined;
    }

    if (arg === "--help" || arg === "-h") {
      options.help = true;
    } else if (arg === "--command-dir") {
      options.commandDir = resolve(requireValue(args, index + 1, arg));
      skipNext = true;
    } else if (arg.startsWith("--command-dir=")) {
      options.commandDir = resolve(arg.slice("--command-dir=".length));
    } else if (arg === "--require-advanced-tick") {
      options.requireAdvancedTick = true;
    } else if (arg === "--require-nonzero-delta") {
      options.requireNonzeroDelta = true;
    } else if (arg === "--require-sustained-heat-cycles") {
      options.requireSustainedHeatCycles = parsePositiveInteger(requireValue(args, index + 1, arg), arg);
      skipNext = true;
    } else if (arg.startsWith("--require-sustained-heat-cycles=")) {
      options.requireSustainedHeatCycles = parsePositiveInteger(
        arg.slice("--require-sustained-heat-cycles=".length),
        "--require-sustained-heat-cycles",
      );
    } else if (arg === "--require-water-changed") {
      options.requireWaterChanged = true;
    } else if (arg === "--wait") {
      options.waitSeconds = parseWait(requireValue(args, index + 1, arg));
      skipNext = true;
    } else if (arg.startsWith("--wait=")) {
      options.waitSeconds = parseWait(arg.slice("--wait=".length));
    } else if (arg.startsWith("--")) {
      fail(`Unknown argument: ${arg}`);
    } else {
      commandParts.push(arg);
    }

    return undefined;
  }, undefined);

  options.command = commandParts.length > 0 ? commandParts.join(" ") : options.command;

  return options;
};

const commandName = (command: string): string => command.trim().split(/\s+/u)[0]?.toLowerCase() ?? "";

const waitForOutbox = async (outboxPath: string, previousModified: number, waitSeconds: number): Promise<string | null> => {
  const startedAt = Date.now();
  const timeoutMs = waitSeconds * 1000;

  while (Date.now() - startedAt <= timeoutMs) {
    if (existsSync(outboxPath)) {
      const modified = statSync(outboxPath).mtimeMs;
      if (modified > previousModified) {
        return readFileSync(outboxPath, "utf8");
      }
    }

    await Bun.sleep(100);
  }

  return null;
};

const writeCommandInbox = (inboxPath: string, command: string): void => {
  mkdirSync(dirname(inboxPath), { recursive: true });
  const tempPath = `${inboxPath}.tmp-${process.pid}-${Date.now()}`;
  writeFileSync(tempPath, `${command.trim()}\n`);
  renameSync(tempPath, inboxPath);
};

const requireAdvancedTick = (result: string): void => {
  const tickMatch =
    result.match(/\btick_count=(\d+)\b/u) ??
    fail("Result did not include numeric tick_count. Is the command reporting simulator state?");
  const tickValue = tickMatch[1];
  const tickCount = Number(tickValue);
  if (tickCount <= 0) {
    fail(`Result reported tick_count=${tickCount}. Unpause the loaded save and rerun the command.`);
  }
};

const requireNonzeroDelta = (result: string): void => {
  const deltaMatch =
    result.match(/\blast_delta_count=(\d+)\b/u) ??
    fail("Result did not include numeric last_delta_count. Is the command reporting simulator state?");
  const deltaValue = deltaMatch[1];
  const deltaCount = Number(deltaValue);
  if (deltaCount <= 0) {
    fail(`Result reported last_delta_count=${deltaCount}. Run qa-delta-stimulus against an unpaused loaded save, wait for a simulator tick, then rerun status or qa-readiness.`);
  }
};

const requireSustainedHeatCycles = (result: string, requiredCycles: number): void => {
  const completedMatch =
    result.match(/\bqa_delta_stimulus_sustained_heat_completed_cycles=(\d+)\b/u) ??
    fail("Result did not include numeric qa_delta_stimulus_sustained_heat_completed_cycles. Did this build include the sustained crop stimulus proof fields?");
  const requestedMatch =
    result.match(/\bqa_delta_stimulus_sustained_heat_requested_cycles=(\d+)\b/u) ??
    fail("Result did not include numeric qa_delta_stimulus_sustained_heat_requested_cycles. Did this build include the sustained crop stimulus proof fields?");
  const completedCycles = Number(completedMatch[1]);
  const requestedCycles = Number(requestedMatch[1]);
  if (requestedCycles < requiredCycles || completedCycles < requiredCycles) {
    fail(`Result reported sustained heat completed_cycles=${completedCycles} requested_cycles=${requestedCycles}. Run qa-delta-stimulus against an unpaused loaded save, wait for ${requiredCycles} simulator dispatches, then rerun status or qa-readiness.`);
  }
};

const requireWaterChanged = (result: string): void => {
  const waterMatch =
    result.match(/\blast_positive_water_changed_count=(\d+)\b/u) ??
    fail("Result did not include numeric last_positive_water_changed_count. Is the command reporting persistent water-change state?");
  const waterValue = waterMatch[1];
  const waterChangedCount = Number(waterValue);
  if (waterChangedCount <= 0) {
    fail(`Result reported last_positive_water_changed_count=${waterChangedCount}. Run qa-water-suppression-stimulus against an unpaused loaded save, wait for a simulator tick, then rerun status or qa-readiness.`);
  }
};

const main = async (): Promise<void> => {
  const options = parseArgs(Bun.argv.slice(2));
  if (options.help) {
    console.log(usage);
    return;
  }

  const requestedCommandName = commandName(options.command);
  if (!knownCommands.includes(requestedCommandName)) {
    fail(`Unknown command: ${options.command}. Known commands: ${knownCommands.join(", ")}.`);
  }

  const inboxPath = join(options.commandDir, inboxFileName);
  const outboxPath = join(options.commandDir, outboxFileName);
  const previousModified = existsSync(outboxPath) ? statSync(outboxPath).mtimeMs : 0;

  writeCommandInbox(inboxPath, options.command);
  console.log(`[wildfire-command] wrote ${inboxPath}`);

  const result = await waitForOutbox(outboxPath, previousModified, options.waitSeconds);
  if (result === null) {
    return fail(`Timed out waiting for ${outboxPath}. Is Timberborn running with a loaded game?`);
  }

  console.log(result.trimEnd());
  if (options.requireAdvancedTick) {
    requireAdvancedTick(result);
  }

  if (options.requireNonzeroDelta) {
    requireNonzeroDelta(result);
  }

  if (options.requireSustainedHeatCycles !== null) {
    requireSustainedHeatCycles(result, options.requireSustainedHeatCycles);
  }

  if (options.requireWaterChanged) {
    requireWaterChanged(result);
  }
};

try {
  await main();
} catch (error) {
  console.error(error instanceof Error ? error.message : String(error));
  process.exit(1);
}
