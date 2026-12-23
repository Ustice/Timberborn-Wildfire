import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stagePlayerObserver } from "../field/player";
import { stageResponse } from "../field/response";
import { markFieldAudit } from "./recovery";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

const [mode, parent, ...extra] = Bun.argv.slice(2);
// Keep historical reproduction modes separate from matched drying and normal cadence.
const modes = [
  ["start", "original"], ["resume", "quiet"], ["return", "return"], ["reload", "reload"],
  ["primed-standard", "primed"], ["second-standard", "second"],
  ["smoke-standard", "smoke"], ["refill-standard", "refill"], ["relit-standard", "relit"], ["recovery-standard", "recovery"],
  ["burnout-standard", "burnout"],
  ["fire", "early"], ["dry", "late"], ["station", "station"], ["standard", "station"],
  ["aligned", "station"], ["near", "station"], ["near-standard", "station"],
  ["grove", "grove"], ["grove-standard", "grove"], ["grove-control", "grove"],
  ["two-standard", "pair"], ["five-standard", "pair"],
  ["stocked", "grove"], ["stocked-standard", "grove"], ["injury-standard", "grove"], ["front-standard", "grove"], ["tainted-standard", "grove"], ["reversed-standard", "grove"],
] as const;
const kind = modes.find(([key]) => key === mode)?.[1];
if (!kind || extra.length || (kind === "original" ? parent !== undefined : !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? ""))
    || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Use an Iron Teeth mode with its matching parent and without district timing");
const foamRestart = kind === "primed" || kind === "second";
function foamTick() {
  if (!parent || !kind) throw new Error("Missing parent or checkpoint");
  const path = join(layout.runs, parent, kind + ".timber");
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "foam.py"), "tick", path]);
  const tick = result.stdout.toString().trim();
  if (!result.success || !/^6[0-9]{2}$/.test(tick)) throw new Error("Invalid foam checkpoint");
  return tick;
}
const restarts = {
  return: { tick: "4010", script: "restock.py", check: "audit" },
  reload: { tick: "209", script: "grove.py", check: "reload" },
  burnout: { tick: "982", script: "burnout.py", check: "audit" },
  recovery: { tick: "982", script: "recovery.py", check: "audit" },
  smoke: { tick: "607", script: "smoke_reload.py", check: "audit" },
  relit: { tick: "637", script: "relit.py", check: "audit" },
  refill: { tick: "637", script: "repeat.py", check: "reload" },
} as const;
const restart = foamRestart ? { tick: foamTick(), script: "foam.py", check: "reload" } : Object.entries(restarts).find(([key]) => key === kind)?.[1];
const pair = kind === "pair";
const grove = kind === "grove" || pair;
const tainted = mode === "tainted-standard" || mode === "reversed-standard";
const injury = mode === "injury-standard" || mode === "front-standard";
const reserve = injury || pair || mode === "stocked" || mode === "stocked-standard" || tainted;
const near = mode === "near" || mode === "near-standard";
const standard = mode === "standard" || mode.endsWith("-standard");
const aligned = !standard && (grove || near || mode === "aligned" || kind === "reload");
const station = kind === "station" || (grove && mode !== "grove-control");
const later = kind === "late" || grove || station || !!restart;
const fire = kind === "early" || kind === "late" || grove || station;

function check(script: string, ...args: string[]) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, script), ...args],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Iron Teeth settlement audit failed");
}

const name = newTrial();
const path = join(layout.runs, name);
console.log("Trial", path);
const previous = parent ? join(layout.runs, parent) : undefined;
if (previous && restart && kind !== "recovery") check(restart.script, "parent", previous);
else if (previous && !restart) check("iron.py", previous);
const nextDawn = kind === "recovery" || kind === "burnout";
const fromIncident = restart && !nextDawn;
const checkpoint = foamRestart ? kind + ".timber" : fromIncident ? `fire-${restart.tick}.timber` : later ? "end.timber" : "day-215.timber";
const source = previous ? join(previous, checkpoint)
  : join(layout.saves, "The Rig", "2026-04-21 20h21m, Day 11-18.autosave.timber");
const seal = previous ? checksum(source) : "6c3532711e89e672a71d2b9bf0bbe1c6916d65d94bb83701bf13c97720bf9bff";
if (checksum(source) !== seal || JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire")
  throw new Error("Expected the pinned colony and development installation");

mkdirSync(path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
if (!standard) writeFileSync(join(path, "season-clock"), "3");
if (aligned) writeFileSync(join(path, "settlement-drying"), "3");
if (near) writeFileSync(join(path, "pine-road"), "67,56,16");
const watchSpeed = mode === "tainted-standard" && process.env.WildfireStageTrace === "true"
  && process.env.WildfireVerifyProjection !== "true";
if (watchSpeed)
  writeFileSync(join(path, "watch-smoke-speed"), "1");
if (tainted) {
  writeFileSync(join(path, "tainted-oaks"), "fuel");
  writeFileSync(join(path, "review-grove"), "1");
}
if (mode === "reversed-standard") writeFileSync(join(path, "reverse-wind"), "1");
if (pair) writeFileSync(join(path, "repeat-grove"), "40");
if (reserve) writeFileSync(join(path, "reserve"), mode === "two-standard" ? "2" : "5");
if (station) writeFileSync(join(path, "district"), "station");
const arm = Bun.env.WILDFIRE_WARDEN_PAIR;
if (arm !== undefined) {
  if (mode !== "stocked-standard" || !["plain", "primed"].includes(arm)
      || Bun.env.WILDFIRE_WARDEN_FOAM !== undefined || Bun.env.WILDFIRE_WARDEN_HAZE !== undefined)
    throw new Error("Use plain or primed with stocked-standard and no foam or haze overrides");
  writeFileSync(join(path, "warden-pair"), arm);
  if (Bun.env.WILDFIRE_FIRE_ZOOM === "1") writeFileSync(join(path, "fire-zoom"), "1");
}
const foam = arm === "primed" ? "1" : Bun.env.WILDFIRE_WARDEN_FOAM;
if (Bun.env.WILDFIRE_FOAM_PANEL === "1") {
  if (foam !== "1" || arm !== undefined) throw new Error("The Warden panel check needs one cartridge in a fresh grove");
  writeFileSync(join(path, "foam-panel"), "1");
}
if (foam === "1" || foam === "batch") {
  if (mode !== "stocked-standard" || Bun.env.WILDFIRE_WARDEN_HAZE === "1")
    throw new Error("Foam needs a fresh stocked-standard trial without artificial smoke");
  writeFileSync(join(path, "warden-foam"), foam);
  if (foam === "batch") writeFileSync(join(path, "foam-batch"), "704");
}
if (Bun.env.WILDFIRE_WARDEN_HAZE === "1") {
  if (mode !== "stocked-standard") throw new Error("Warden haze needs a fresh stocked-standard trial");
  writeFileSync(join(path, "warden-haze"), "1");
}
if (injury) writeFileSync(join(path, "injure-warden"), mode === "front-standard" ? "applying" : "approaching");
if (grove) check("grove.py", "prepare", source, copy);
else if (fire) check("ironfire.py", "prepare", source, copy);
else copyFileSync(source, copy);
const copySeal = fire ? checksum(copy) : seal;
if (checksum(copy) !== copySeal) throw new Error("Copy changed");
writeFileSync(join(path, "season"), nextDawn ? "218" : later ? "217" : "216");
if (restart) {
  if (foamRestart) writeFileSync(join(path, "foam-reload"), kind);
  writeFileSync(join(path, "district"), "return");
  writeFileSync(join(path, "incident"), restart.tick);
  if (kind === "refill") writeFileSync(join(path, "show-refill"), "1");
}
if (kind === "smoke" && previous) check("smoke_reload.py", "prepare", path, previous);
if (kind === "recovery" && previous) check("recovery.py", "prepare", path, previous);
if (grove || kind === "burnout") markFieldAudit(path);
if (Bun.env.WILDFIRE_QA_PACKAGE !== undefined) {
  if (!standard) throw new Error("Use a standard-clock trial with the player package");
  stagePlayerObserver(path, "season");
} else stageResponse(path, "season");
const bundle = "ComputeShaders/wildfire_compute_mac";
// Only fresh comparison burns can compare a pinned dawn against another shader.
// Restart and continuation trials always keep the exact parent bundle.
const comparison = Bun.env.WILDFIRE_GROVE_SHADER_SHA256;
if (comparison !== undefined && (!pair && !tainted && !injury && mode !== "stocked-standard"
  || !/^[a-f0-9]{64}$/.test(comparison) || checksum(join(path, "probe", bundle)) !== comparison))
  throw new Error("Expected a fresh burn comparison with the specified shader");
if (previous && comparison === undefined && checksum(join(previous, "probe", bundle)) !== checksum(join(path, "probe", bundle)))
  throw new Error("Use the same compute bundle on restart");
await launch(name, "Following a drought in an Iron Teeth colony.");
if (!existsSync(copy) || checksum(copy) !== copySeal || checksum(source) !== seal) throw new Error("Source or copy changed");
if (restart && previous) check(restart.script, restart.check, path, previous);
else if (pair) check("repeat.py", "audit", path, source);
else if (grove) {
  check("grove.py", "audit", path, source);
  if (injury) check("injury.py", path);
  if (watchSpeed)
    check("breathing.py", path, "--warnings", ...(process.env.WildfireFrameTrace === "true" ? [] : ["--worker-only"]));
  if (mode === "front-standard") {
    check("front.py", path);
    if (process.env.WildfireVerifyProjection === "true")
      check("settled.py", path, "522", "982", "--residents");
  }
}
else if (fire) check("ironfire.py", "audit", path, source);
else check("iron.py", path, ...(previous ? [previous] : []));
