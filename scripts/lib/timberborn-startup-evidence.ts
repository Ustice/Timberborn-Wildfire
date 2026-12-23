import { readFileSync, statSync } from "node:fs";

const runtimeReady = "wildfire_timberborn_runtime_ready";
const common = [
  runtimeReady,
  "wildfire_command_bridge_ready",
  "wildfire_timberborn_diagnostic_asset_loaded",
  "wildfire_timberborn_compute_asset_loaded",
  "wildfire_timberborn_gpu_simulator_initialized",
  "wildfire_timberborn_runtime_initialize_completed status=ready",
];
const legacy = [
  "wildfire_timberborn_gpu_factory_created",
  "wildfire_timberborn_runtime_simulator_initialized",
];
const owned = [
  "wildfire_owned_runtime_initialized origin=new_world",
  "wildfire_owned_runtime_initialized origin=saved_world",
];
const markers = [...common, ...legacy, ...owned];
const runtimeRequirement = [...owned, legacy.join(" + ")].join(" or ");
export const defaultRequiredTokens = [...common, runtimeRequirement];

const failureTokens = [
  "wildfire_timberborn_runtime_initialize_failed",
  "wildfire_timberborn_compute_asset_load_failed",
  "wildfire_timberborn_diagnostic_asset_load_failed",
  "wildfire_timberborn_gpu_dispatch_failed",
  "Mod JasonKleinberg.Wildfire failed",
  "Wildfire.Timberborn",
  "Exception",
];

export function captureLogBaseline(path: string) {
  const stats = statSync(path, { throwIfNoEntry: false });
  return {
    exists: !!stats,
    size: stats?.size ?? 0,
    mtimeMs: stats?.mtimeMs ?? 0,
    dev: stats?.dev,
    ino: stats?.ino,
  };
}

export type LogBaseline = ReturnType<typeof captureLogBaseline>;

export function readCurrentLogWindow(path: string, baseline: LogBaseline) {
  const current = captureLogBaseline(path);
  if (!current.exists) return "";
  const appended = baseline.exists && current.dev === baseline.dev && current.ino === baseline.ino &&
    current.size >= baseline.size && current.mtimeMs >= baseline.mtimeMs;
  // stat reports bytes, so skip the old log before decoding UTF-8.
  return readFileSync(path).subarray(appended ? baseline.size : 0).toString("utf8");
}

const matches = (line: string, marker: string) => line === marker || line.startsWith(marker + " ");

export function startupEvidence(text: string, extraTokens: string[] = []) {
  const lines = text.split(/\r?\n/u);
  // A second settlement must supply its own markers. Failures anywhere in the fresh log still count.
  let start = 0;
  lines.forEach((line, index) => {
    if (line.startsWith("Opening file: ") || line.startsWith("Starting new game at ") || matches(line, runtimeReady)) {
      start = index;
    }
  });
  const current = lines.slice(start);
  const has = (marker: string) => current.some((line) => matches(line, marker));
  const missingTokens = common.filter((marker) => !has(marker));
  if (!owned.some(has) && !legacy.every(has)) missingTokens.push(runtimeRequirement);
  missingTokens.push(...extraTokens.filter((token) => !text.includes(token)));

  return {
    failureLines: lines.filter((line) => failureTokens.some((token) => line.includes(token))),
    missingTokens,
    successLines: lines.filter((line, index) =>
      (index >= start && markers.some((marker) => matches(line, marker))) ||
      extraTokens.some((token) => line.includes(token))),
  };
}

export type EvidenceResult = ReturnType<typeof startupEvidence>;
