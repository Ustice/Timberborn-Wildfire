import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout, launch, newTrial } from "../forest/launch";
import { stagePlayerObserver } from "../field/player";
import { stageResponse } from "../field/response";
import { checksum } from "../forest/session";

const [mode = "allow", id, ...extra] = Bun.argv.slice(2);
if (extra.length || (mode === "resume" ? !/^QA-Wildfire-[a-f0-9]{32}$/.test(id ?? "")
    : id !== undefined || !["allow", "corner", "clear", "stand"].includes(mode)))
  throw new Error("Expected allow, corner, clear, stand or resume QA-Wildfire-…");
const name = newTrial();
const path = join(layout.runs, name);
const original = join(layout.saves, "QA Generated Folktails 2026-09-10", "QA-Owned-FireBellPineReady.timber");
const expected = "48b21ab5e3c2b814a8126644e06d7601aae554546686449dec6392f0cfc95672";
if (JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire"
    || checksum(original) !== expected) throw new Error("Expected the development mod and prepared settlement");
function steady(operation: "create" | "verify", file: string) {
  const script = polluted ? "soil.py" : "../bell/wind.py";
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, script), operation, original, file, polluted || "owned"],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Unexpected wind fixture");
}
function audit(trial: string, prior?: string) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "check.py"), trial, ...(prior ? [prior] : [])],
    { stdout: trial === path ? "inherit" : "pipe", stderr: "inherit" });
  if (!result.success) throw new Error("Planned burn did not match native saves");
}
const control = id ? join(layout.runs, id) : undefined;
if (control && (!existsSync(join(control, "completed-lock/lock.json")) ||
    readFileSync(join(control, "burn"), "utf8") !== "allow"))
  throw new Error("Expected completed allow trial");
function marker(name: string, input: string | undefined) {
  if (!control) return input ?? "";
  const file = join(control, name);
  return existsSync(file) ? readFileSync(file, "utf8") : "";
}
const polluted = marker("polluted", Bun.env.WILDFIRE_BURN_SOURCE);
if (polluted && (!["roots", "whole"].includes(polluted) || !["allow", "resume"].includes(mode)))
  throw new Error("Use roots or whole with the four-pine trial");
const release = marker("release", Bun.env.WILDFIRE_RIVER_STEP);
const validFlow = release === "160" ? polluted !== "roots" : !polluted && ["4", "5", "25", "30"].includes(release);
if (release && (!["allow", "resume"].includes(mode) || !validFlow))
  throw new Error("Use step 4, 5, 25 or 30 for clean suppression, or 160 for clean or whole-tree ash washout");
const pulse = marker("pulse", Bun.env.WILDFIRE_SMALL_PULSE);
if (pulse && (pulse !== "1" || release !== "5"))
  throw new Error("Use a small pulse only with an early release");
const gate = marker("gate", Bun.env.WILDFIRE_GATE);
const air = ["air-low", "air-high", "air-sill", "air-notch", "air-early"].includes(gate);
const simple = ["closed", "open", "half", "late", "pulse", "sensor", "sensor-sill", "unwired"].includes(gate);
if (gate && ((!air && !simple) || !["allow", "resume"].includes(mode) || release || (polluted && !air)))
  throw new Error("Use a four-pine gate trial. Only air circuits support polluted fuel");
const staffed = marker("staffed", Bun.env.WILDFIRE_STAFFED);
if (staffed && (!["river", "pond", "empty", "last", "shallow"].includes(staffed) || !["allow", "resume"].includes(mode) || release || polluted || gate))
  throw new Error("Use river, pond, empty, last or shallow in a staffed four-pine trial without a gate");
const fixed = staffed || gate || release || polluted || (control ? existsSync(join(control, "fixed")) : Bun.env.WILDFIRE_FIXED_BURN === "1");
if (control) {
  const start = join(control, "copy", id + ".timber");
  if (fixed) steady("verify", start);
  else if (checksum(start) !== expected) throw new Error("Unexpected starting settlement");
  audit(control);
}
const continuing = Bun.env.WILDFIRE_GATE_CONTINUE === "1";
if (continuing && (!control || !["late", "pulse", "sensor", "sensor-sill", "air-high"].includes(gate)))
  throw new Error("Resume a late, pulse, sensor, sensor-sill or air-high trial at its checkpoint");
const gateCheckpoint = new Map([
  ["sensor", "gate-12"], ["sensor-sill", "gate-12"], ["late", "step-45"], ["air-high", "gate-4"],
]).get(gate) ?? "after";
const crewCheckpoint = staffed && control ? Bun.env.WILDFIRE_CREW_STEP : undefined;
if (staffed && control && (!["pond", "last"].includes(staffed) || !["5", "6", "7", "8", "9", "10"].includes(crewCheckpoint ?? "")))
  throw new Error("Use WILDFIRE_CREW_STEP from 5 through 10 to restart a pond delivery");
const rollWind = Bun.env.WILDFIRE_ROLL_WIND;
if (rollWind !== undefined && rollWind !== "1" && rollWind !== "step-2")
  throw new Error("Use WILDFIRE_ROLL_WIND=1 at confirmation or step-2 during kindling");
if (rollWind && (!control || !fixed || staffed || gate || release || polluted))
  throw new Error("Roll wind only on a fixed four-pine restart without other changes");
const restart = rollWind === "step-2" ? rollWind : "queued";
const checkpoint = crewCheckpoint ? "crew-" + crewCheckpoint : continuing ? gateCheckpoint : restart;
const source = control ? join(control, checkpoint + ".timber") : original;
mkdirSync(path);
console.log("Trial", path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
if (continuing) writeFileSync(join(path, "continue"), checkpoint);
if (gate && Bun.env.WILDFIRE_GATE_PANEL === "1") writeFileSync(join(path, "inspect"), "1");
if (staffed) {
  writeFileSync(join(path, "staffed"), staffed);
  if (crewCheckpoint) writeFileSync(join(path, "crew-step"), crewCheckpoint);
  if (crewCheckpoint && Bun.env.WILDFIRE_RECALL === "1") writeFileSync(join(path, "recall"), "1");
  if (!crewCheckpoint && Bun.env.WILDFIRE_CREW_FILM === "1") writeFileSync(join(path, "crew-film"), "1");
}
if (gate) writeFileSync(join(path, "gate"), gate);
if (pulse) writeFileSync(join(path, "pulse"), pulse);
if (release) writeFileSync(join(path, "release"), release);
if (polluted) writeFileSync(join(path, "polluted"), polluted);
if (fixed) writeFileSync(join(path, "fixed"), "7");
if (rollWind) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "pending_wind.py"), source, copy],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Could not advance the wind schedule");
  writeFileSync(join(path, "roll-wind"), rollWind);
} else if (fixed && !control) steady("create", copy);
else {
  copyFileSync(source, copy);
  if (checksum(copy) !== checksum(source)) throw new Error("Fixture copy differs");
}
writeFileSync(join(path, "burn"), mode);
writeFileSync(join(path, "tree-layers"), "1");
if (Bun.env.WILDFIRE_QA_PACKAGE !== undefined) stagePlayerObserver(path, "burn");
else stageResponse(path, "burn");
if (control) {
  const previous = join(control, "player-package.json");
  const current = join(path, "player-package.json");
  if (existsSync(previous) !== existsSync(current) ||
      (existsSync(previous) && checksum(previous) !== checksum(current)))
    throw new Error("Use the original player package for a planned burn restart");
}
await launch(name, "Watching a planned burn in a copied settlement.");
const log = readFileSync(join(path, "game.log"), "utf8");
for (const line of log.split("\n")) if (line.startsWith("BURN ")) console.log(line);
if (!existsSync(join(path, "after.timber")) || !log.includes("BURN finished") || /Exception:|Shader error|BURN failed/.test(log))
  throw new Error("Incomplete planned burn");
audit(path, control);
