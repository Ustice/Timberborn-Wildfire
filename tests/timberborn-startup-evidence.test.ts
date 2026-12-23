import { expect, test } from "bun:test";
import { appendFileSync, mkdtempSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import {
  captureLogBaseline,
  readCurrentLogWindow,
  startupEvidence,
} from "../scripts/lib/timberborn-startup-evidence.ts";

const bridge = [
  "wildfire_timberborn_runtime_ready cadence_interval_ms=1000",
  "wildfire_command_bridge_ready command_access=diagnostics",
];
const factory = "wildfire_timberborn_gpu_factory_created backend=unity_compute";
const compute = "wildfire_timberborn_compute_asset_loaded bundle=wildfire_compute_mac";
const scanOnly = "wildfire_timberborn_compute_asset_loaded_bundle_scan count=1";
const gpu = [
  "wildfire_timberborn_diagnostic_asset_loaded bundle=wildfire_diagnostic_mac",
  scanOnly,
  compute,
  "wildfire_timberborn_gpu_simulator_initialized width=128",
];
const legacy = "wildfire_timberborn_runtime_simulator_initialized width=100";
const owned = "wildfire_owned_runtime_initialized origin=saved_world tick=2830";
const ready = "wildfire_timberborn_runtime_initialize_completed status=ready width=128";
const settlement = [...bridge, ...gpu, owned, ready];
const scan = (lines: string[]) => startupEvidence(lines.join("\r\n"));

test("new and restored settlements finish without the legacy factory", () => {
  for (const origin of ["new_world", "saved_world"]) {
    const line = owned.replace("saved_world", origin);
    const result = scan([...bridge, ...gpu, line, ready]);
    expect(result.missingTokens).toEqual([]);
    expect(result.failureLines).toEqual([]);
    expect(result.successLines).toContain(line);
  }
});

test("legacy startup still needs both the factory and the initialized runtime", () => {
  const lines = [...bridge, factory, ...gpu, legacy, ready];
  expect(scan(lines).missingTokens).toEqual([]);
  for (const omitted of [factory, legacy]) {
    expect(scan(lines.filter((line) => line !== omitted)).missingTokens).not.toEqual([]);
  }
});

test("a ready bridge, a bundle scan or an unsupported world cannot prove startup", () => {
  expect(scan(bridge).missingTokens).not.toEqual([]);
  for (const omitted of settlement.filter((line) => line !== scanOnly)) {
    expect(scan(settlement.filter((line) => line !== omitted)).missingTokens).not.toEqual([]);
  }
  const unsupported = ready.replace("status=ready", "status=unsupported");
  expect(scan([...bridge, ...gpu, owned, unsupported]).missingTokens).not.toEqual([]);
  expect(scan(settlement).successLines).not.toContain(scanOnly);
  expect(scan(settlement.filter((line) => line !== scanOnly)).missingTokens).toEqual([]);
});

test("a new settlement cannot borrow a previous world's markers", () => {
  for (const next of ["Opening file: second.timber", "Starting new game at 2026-12-22"]) {
    expect(scan([...settlement, next]).missingTokens).toContain("wildfire_timberborn_runtime_ready");
  }
  const result = scan([...settlement, ...bridge]);
  expect(result.missingTokens).toContain("wildfire_timberborn_gpu_simulator_initialized");
  expect(result.successLines).toEqual(bridge);
});

test("extra literal tokens remain additive and failures survive a later load", () => {
  const failure = "Exception during load";
  const text = [failure, ...settlement].join("\n");
  const result = startupEvidence(text, ["origin=saved", "missing extra"]);
  expect(result.missingTokens).toEqual(["missing extra"]);
  expect(result.failureLines).toEqual([failure]);
});

test("fresh log starts at the byte offset for appends and at zero for a replacement", () => {
  const dir = mkdtempSync(join(tmpdir(), "wildfire-log-"));
  try {
    const path = join(dir, "Player.log");
    const empty = captureLogBaseline(path);
    expect(readCurrentLogWindow(path, empty)).toBe("");
    const prior = "Érable 水\n";
    writeFileSync(path, prior);
    expect(readCurrentLogWindow(path, empty)).toBe(prior);
    const baseline = captureLogBaseline(path);
    expect(readCurrentLogWindow(path, baseline)).toBe("");
    appendFileSync(path, compute);
    expect(readCurrentLogWindow(path, baseline)).toBe(compute);
    renameSync(path, join(dir, "Player-prev.log"));
    writeFileSync(path, ready);
    expect(readCurrentLogWindow(path, baseline)).toBe(ready);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
