import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { stagePlayerObserver } from "../field/player";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

export function needsWardenBundle(mode: string) {
  return ["day", "night", "empty", "late", "late-empty", "late-extra", "late-reopen"].includes(mode) || mode.startsWith("closure");
}

export function markFieldAudit(path: string) {
  if (Bun.env.WildfireAuditFieldDeltas?.toLowerCase() !== "true") return;
  if (Bun.env.WildfireStageTrace !== "true" || Bun.env.WildfireVerifyProjection?.toLowerCase() === "true")
    throw new Error("Filtered field audits require stage timing without projection verification");
  writeFileSync(join(path, "audit-fields"), "1");
}

// Only a freshly created temporary copy may be transformed. watchRecovery
// archives its own sealed input and verifies it again after shutdown.
export async function withPrivateFixture(script: string, mode: string, input: string, run: (file: string) => Promise<void>) {
  const temp = mkdtempSync(join(tmpdir(), "wildfire-fixture-"));
  try {
    const file = join(temp, "prepared.timber");
    const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, script), mode, input, file],
      { stdout: "inherit", stderr: "inherit" });
    if (!result.success) throw new Error("Could not prepare private fixture");
    await run(file);
  } finally {
    rmSync(temp, { recursive: true });
  }
}

const playerTrials = new Set([
  "fan", "mist", "ash-dawn", "runoff",
  "brigade-panel", "bakery", "ash-loss", "plant-surfaces", "bell-review", "bell-backup", "bell-spread", "tank", "heat-view",
  "factory-day", "cooling", "warehouse", "shaft", "mill", "warden-shift",
]);

export function packagedSoap(previous: string, mode: string) {
  return mode === "chain" || mode === "supply" ||
    (mode === "paid" && ["chain", "supply"].includes(readFileSync(join(previous, "soap"), "utf8")));
}

export async function watchRecovery(previous: string, source: string, seal: string, marker: string,
    mode: string, finishDay: number, audit: string, prepare?: (probe: string) => void) {
  if (checksum(source) !== seal || JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire")
    throw new Error("Expected the pinned colony and development installation");
  const name = newTrial();
  const path = join(layout.runs, name);
  console.log("Trial", path);
  mkdirSync(path);
  mkdirSync(join(path, "copy"));
  const copy = join(path, "copy", name + ".timber");
  copyFileSync(source, copy);
  if (checksum(copy) !== seal) throw new Error("Copy changed");
  writeFileSync(join(path, marker), mode);
  writeFileSync(join(path, "season"), String(finishDay));
  const farmTrial = marker === "crop" && ["plots", "plots-control", "satchel-return", "satchel-blocked", "sowing", "sowing-resume", "sowing-repaint", "sowing-cancelled"].includes(mode);
  const shower = marker === "soap" && ["check", "suds", "visitors", "herbalist"].includes(mode) && Bun.env.WILDFIRE_QA_PACKAGE;
  const soapChain = marker === "soap" && packagedSoap(previous, mode);
  const surfaces = marker === "platform" && (mode === "scorch" || mode === "scorch-finished");
  const survey = marker === "collect-ash" && ["ordinary", "ash-only", "mismatch", "capacity", "clearance", "stacked", "stumps", "ordinary-before", "ordinary-return", "survey", "survey-return", "berries", "pair", "pair-outbound", "pair-pending"].includes(mode);
  const sparkPanel = marker === "factory" && mode === "hold" && Bun.env.WILDFIRE_SPARK_WATCH === "1" &&
    Bun.env.WILDFIRE_QA_PACKAGE;
  if (sparkPanel && !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
    throw new Error("Pin the player compute bundle for the spark panel check");
  if ((farmTrial && Bun.env.WILDFIRE_QA_PACKAGE) || soapChain || shower || surfaces || survey || sparkPanel || playerTrials.has(marker)) stagePlayerObserver(path, "season");
  else stageResponse(path, "season");
  const traffic = Bun.env.WILDFIRE_TRAFFIC;
  const traceTraffic = traffic === "1" || traffic === "bypass";
  if (traceTraffic) {
    if (!existsSync(join(path, "player-package.json"))) throw new Error("Traffic sampling needs a player trial");
    writeFileSync(join(path, "traffic"), traffic);
  }
  prepare?.(join(path, "probe"));
  const bundle = "ComputeShaders/wildfire_compute_mac";
  // Fresh comparison runs can use a new, explicitly pinned shader against
  // the same archived input. Continuations retain the parent shader.
  const comparison = (marker === "plant-surfaces" && (mode === "scar" || mode === "pine")) ||
    (marker === "ash-dawn" && (mode === "queue" || mode === "last")) || marker === "mist" || marker === "runoff" || marker === "fan" || shower || marker === "brigade-panel" ||
    marker === "bakery" || marker === "ash-loss" || surfaces || farmTrial ||
    (survey && ["ordinary", "ash-only", "mismatch", "capacity", "clearance", "stacked", "stumps", "ordinary-before", "survey", "berries", "pair"].includes(mode)) ||
    (marker === "heat-view" && (mode === "air" || mode === "plume")) ||
    (marker === "warden-shift" && (["watch", "idle"].includes(mode) || needsWardenBundle(mode))) ||
    marker === "factory-day" || marker === "bell-review" || marker === "bell-backup" || (marker === "bell-spread" && mode === "seeded") ||
    (marker === "tank" && mode === "start") ||
    (marker === "timber" && mode === "burn") ||
    (marker === "factory" && (mode === "hold" || mode === "hold-live")) ||
    (marker === "soap" && ["field", "batch", "mill", "chain"].includes(mode))
    ? Bun.env.WILDFIRE_GROVE_SHADER_SHA256 : undefined;
  const expected = comparison ?? checksum(join(previous, "probe", bundle));
  if (expected !== checksum(join(path, "probe", bundle)))
    throw new Error("Use the same compute bundle on restart");
  await launch(name, "Following the colony after the grove burn.");
  if (checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Source or copy changed");
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, audit), path, source],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Recovery audit failed");
  if (traceTraffic) {
    const report = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "traffic.py"), path, "--complete"],
      { stdout: "inherit", stderr: "inherit" });
    if (!report.success) throw new Error("Traffic audit failed");
  }
}
