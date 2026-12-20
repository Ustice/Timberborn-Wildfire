import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout, launch, newTrial } from "../forest/launch";
import { stagePlayerObserver } from "../field/player";
import { stageResponse } from "../field/response";
import { checksum, requireArchivedProbe } from "../forest/session";

const [command = "observe", id, ...extra] = Bun.argv.slice(2);
const fresh = command === "fresh" || command === "delivery";
const shore = fresh || command === "shore" || command === "shore-fire";
const modes = new Map([["delivery", "observe"], ["fresh", "pause"], ["steady", "pause"], ["shore", "pause"], ["shore-fire", "observe"]]);
const mode = modes.get(command) ?? command;
const replay = ["resume", "salvage", "remove", "held"].includes(mode);
if (extra.length || (replay ? !/^QA-Wildfire-[a-f0-9]{32}$/.test(id ?? "")
    : id !== undefined || (mode !== "observe" && mode !== "pause")))
  throw new Error("Expected observe, pause, steady, shore, shore-fire, fresh, delivery, resume, salvage, remove or held QA-Wildfire-…");
const film = Bun.env.WILDFIRE_POUR_FILM === "1";
if (film && mode !== "observe") throw new Error("Film the ordinary delivery with observe");
const tower = Bun.env.WILDFIRE_BELL_CAMERA === "1";
if (tower && (film || Bun.env.WILDFIRE_GEAR_REVIEW === "1" || replay))
  throw new Error("Use observe or pause with only the bell camera");
const workplace = command === "delivery" || Bun.env.WILDFIRE_WORKPLACE_REVIEW === "1";
if (workplace && (mode !== "observe" || film || tower || Bun.env.WILDFIRE_GEAR_REVIEW === "1"))
  throw new Error("Use the workplace review alone with observe, shore-fire or delivery");
const name = newTrial();
const path = join(layout.runs, name);
const original = join(layout.saves, "QA Generated Folktails 2026-09-10", "QA-FireBell-FinalPositive841.timber");
const expected = "2a6abc2eed1125cdbedd36f5b47fdd64f7f8499b974fa1ec552786eb38747be5";
const manifest = join(layout.mod, "manifest.json");
if (JSON.parse(readFileSync(manifest, "utf8")).Id !== "JasonKleinberg.Wildfire" || checksum(original) !== expected)
  throw new Error("Expected the development mod and the single seeded Folktails incident");
function audit(folder: string, control?: string) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "check.py"), folder, ...(control ? [control] : [])],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Bell response did not match the native save");
}

function steady(operation: "verify" | "create", file: string, fixture: "bell" | "shore" | "fresh") {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "wind.py"), operation, original, file, fixture],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Invalid steady fixture");
}

const control = id ? join(layout.runs, id) : undefined;
const delivery = command === "delivery" || (control !== undefined && existsSync(join(control, "delivery")));
const incoming = Bun.env.WILDFIRE_BELL_INCOMING === "1";
if (incoming && (delivery || !["resume", "held"].includes(mode) || Bun.env.WILDFIRE_GEAR_REVIEW === "1"))
  throw new Error("Review incoming water on a returned bucket with resume or held");
if (delivery && replay && (mode !== "resume" || Bun.env.WILDFIRE_GEAR_REVIEW === "1"))
  throw new Error("Use resume alone with a delivery checkpoint");
let source = original;
let digest = expected;
let remaining = 25;
if (control) requireArchivedProbe(control);
if (control && mode === "held") {
  if (readFileSync(join(control, "bell"), "utf8") !== "remove")
    throw new Error("Expected the trial that removed the Fire Bell during the return");
  const parent = readFileSync(join(control, "parent"), "utf8");
  if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent)) throw new Error("Invalid shore parent");
  const shoreTrial = join(layout.runs, parent);
  requireArchivedProbe(shoreTrial);
  audit(shoreTrial);
  audit(control, shoreTrial);
  source = join(control, "after.timber");
  digest = checksum(source);
} else if (control) {
  if (readFileSync(join(control, "bell"), "utf8") !== (delivery ? "observe" : "pause"))
    throw new Error("Expected a completed pause or delivery trial from the pinned settlement");
  const start = join(control, "copy", id + ".timber");
  if (existsSync(join(control, "steady"))) steady("verify", start,
    existsSync(join(control, "fresh")) ? "fresh" : existsSync(join(control, "shore")) ? "shore" : "bell");
  else if (checksum(start) !== expected) throw new Error("Unexpected trial input");
  audit(control);
  const log = readFileSync(join(control, "game.log"), "utf8");
  const saved = delivery ? /^BELL saved delivery at (\d+)\r?$/gm : /^BELL saved return at (\d+)\r?$/gm;
  const entries = [...log.matchAll(saved)];
  if (entries.length !== 1 || /Exception:|Shader error|BELL failed/.test(log)) throw new Error("Missing clean checkpoint");
  remaining -= Number(entries[0]![1]);
  if (!(remaining > 0 && remaining < 25)) throw new Error("Invalid remaining time");
  if ((mode !== "resume" || incoming) && !existsSync(join(control, "shore")))
    throw new Error("Expected a shore trial");
  source = join(control, delivery ? "delivery.timber" : mode === "salvage" ? "after.timber" : "return.timber");
  digest = checksum(source);
}
mkdirSync(path);
console.log("Trial", path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
if (mode === "resume") writeFileSync(join(path, "remaining"), String(remaining));
if (mode === "remove" && id) writeFileSync(join(path, "parent"), id);
if (command === "steady" || shore) {
  steady("create", copy, fresh ? "fresh" : shore ? "shore" : "bell");
  if (fresh) writeFileSync(join(path, "fresh"), "1");
  if (shore) writeFileSync(join(path, "shore"), "1");
  writeFileSync(join(path, "steady"), "4");
} else {
  copyFileSync(source, copy);
  if (checksum(copy) !== digest) throw new Error("Fixture copy differs");
}
writeFileSync(join(path, "bell"), mode);
if (incoming) writeFileSync(join(path, "incoming"), "1");
if (delivery) writeFileSync(join(path, "delivery"), "review");
if (film) writeFileSync(join(path, "film"), "review");
if (workplace) writeFileSync(join(path, "workplace"), "review");
if (tower) writeFileSync(join(path, "tower"), "review");
if (film || Bun.env.WILDFIRE_GEAR_REVIEW === "1") writeFileSync(join(path, "gear"), "review-pour");
if (Bun.env.WILDFIRE_QA_PACKAGE !== undefined) stagePlayerObserver(path, "bell");
else stageResponse(path, "bell");
if (control) {
  const previous = join(control, "player-package.json");
  const current = join(path, "player-package.json");
  if (existsSync(previous) !== existsSync(current) ||
      (existsSync(previous) && checksum(previous) !== checksum(current)))
    throw new Error("Use the same player package for a Fire Bell replay");
}
await launch(name, "Observing the staffed bell on the disposable copy.");
const log = readFileSync(join(path, "game.log"), "utf8");
for (const line of log.split("\n")) if (line.startsWith("BELL ")) console.log(line);
if (!existsSync(join(path, "after.timber")) || !log.includes("BELL finished") || /Exception:|Shader error|BELL failed/.test(log))
  throw new Error("Incomplete bell trial");
// Unity can finish writing a screenshot several frames after the request.
if ((mode === "remove" || mode === "held") &&
    (!existsSync(join(path, "held.png")) || !existsSync(join(path, "held-side.png"))))
  throw new Error("Missing held bucket camera view");
if (command === "delivery" && !existsSync(join(path, "delivery-bell.png")))
  throw new Error("Missing Fire Bell view during the trip");
audit(path, control);
if (mode === "pause" || command === "delivery") console.log("To restart, run bun scripts/qa/bell/play.ts resume " + name);
