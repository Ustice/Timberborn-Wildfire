import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";

const [command, id, ...extra] = Bun.argv.slice(2);
const paired = command === "volunteers" || command === "protected";
const prepared = command === "prepared";
const mode = command === "standby" || prepared ? "pine" : paired ? "resume" : command;
if (!/^(start|pine|resume)$/.test(mode) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(id) || extra.length)
  throw new Error("Expected start, pine, standby, prepared, protected, volunteers or resume and a completed trial name");
const timing = Bun.env.WildfireTripTiming?.toLowerCase() === "true";
if (timing && !paired) throw new Error("Timing trials require the paired district checkpoint");
const pond = Bun.env.WILDFIRE_DISTRICT_POND;
const crossing = pond === "crossing" || pond === "crossing-empty";
if (prepared && !crossing && pond !== "path" && pond !== "path-empty")
  throw new Error("A prepared district needs a path or crossing basin at dawn");
if (!prepared && pond !== undefined && (!paired || !["empty", "filled", "stairs", "stairs-empty", "path", "path-empty"].includes(pond)))
  throw new Error("Use empty, filled, stairs, stairs-empty, path or path-empty with paired districts");
const holdWind = prepared || Bun.env.WILDFIRE_HOLD_WIND === "1";
if (holdWind && !paired && !prepared) throw new Error("Hold wind only on district comparisons");
const repeat = Bun.env.WILDFIRE_BELL_REPEAT;
if (repeat !== undefined && (command !== "volunteers" || !holdWind || !timing || pond !== "path" ||
    !["2", "40"].includes(repeat)))
  throw new Error("A second pine requires 2 or 40 steps, volunteers, steady wind, the filled path pond and slow fire");
const space = Bun.env.WILDFIRE_BELL_SPACE;
if (space !== undefined && (space !== "1" || repeat !== "2"))
  throw new Error("The spare tank capacity comparison requires the early second call");
const bridge = Bun.env.WILDFIRE_HILL_BRIDGE;
const pacedBridge = command === "volunteers" && timing && holdWind && (repeat === undefined || repeat === "2");
if (crossing && bridge !== "1") throw new Error("The crossing basin needs the hillside footbridge");
if (bridge !== undefined && (bridge !== "1" || (!crossing && pond !== "path") || (!prepared && !pacedBridge)))
  throw new Error("The hillside footbridge needs a prepared or paced volunteer trial with a compatible pond");
const haze = Bun.env.WILDFIRE_BELL_HAZE;
if (haze !== undefined && (haze !== "1" || !bridge || repeat))
  throw new Error("Bell access smoke requires one hillside fire and the footbridge");
const watch = prepared || Bun.env.WILDFIRE_BELL_WATCH === "1";
if (watch && ((!paired && !prepared) || timing || repeat || haze))
  throw new Error("The bell watch needs one district fire at the default cadence");
const parent = join(layout.runs, id);
const lead = 30;
const birch = 28 * 480 - lead;
const pine = 34 * 480 - lead;
function openingTick() {
  if (mode === "start") return birch;
  if (mode === "pine") return pine;
  const start = Number(readFileSync(join(parent, "incident"), "utf8"));
  if (start !== birch && start !== pine)
    throw new Error("Resume requires a completed start or pine trial");
  return start + lead;
}
const tick = openingTick();
const source = join(parent, mode === "resume" ? `fire-${tick}.timber` : "day-80.timber");
if (!existsSync(join(parent, "completed-lock/lock.json")) ||
    JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire")
  throw new Error("Expected a completed trial and development installation");
requireArchivedProbe(parent);
if (paired && (tick !== pine + lead || readFileSync(join(parent, "district"), "utf8") !== "standby"))
  throw new Error("The district comparison requires the prepared pine trial");
const seal = checksum(source);
if (holdWind && !prepared && seal !== "4d40f622c342b43b65f0ce1ea886de94bd74f0f104ac230e012cfa513260fc17")
  throw new Error("Use the pinned burning district for held wind");
const name = newTrial();
const path = join(layout.runs, name);
const copy = join(path, "copy", name + ".timber");
function check(script: string, ...args: string[]) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, script), ...args],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Incident check failed");
}
function verifyCopy() {
  if (prepared) check("incident.py", "verify-prepared", source, copy);
  else if (holdWind) check("../bell/wind.py", "verify", source, copy, "district");
  else check("incident.py", "verify", source, copy);
}
console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
writeFileSync(join(path, "incident"), String(tick));
if (watch) writeFileSync(join(path, "bell-watch"), "1");
if (repeat) writeFileSync(join(path, "repeat-bell"), repeat);
if (haze) writeFileSync(join(path, "bell-haze"), haze);
if (bridge) writeFileSync(join(path, "hill-bridge"), bridge);
if (space) writeFileSync(join(path, "bell-space"), space);
if (pond) writeFileSync(join(path, "pond"), pond);
if (timing) writeFileSync(join(path, "trip-timing"), "3");
if (paired || prepared || command === "standby") writeFileSync(join(path, "district"), command);
if (prepared) {
  writeFileSync(join(path, "hold-wind"), "81.25");
  check("incident.py", "prepare-district", source, copy);
} else if (mode !== "resume") check("incident.py", "prepare", source, copy);
else if (holdWind) {
  writeFileSync(join(path, "hold-wind"), "81.25");
  check("../bell/wind.py", "create", source, copy, "district");
} else copyFileSync(source, copy);
verifyCopy();
writeFileSync(join(path, "season"), "81");
stageResponse(path, "season");
await launch(name, "Following a drought incident in a private copy.");
if (checksum(source) !== seal) throw new Error("Original checkpoint changed");
verifyCopy();
if (repeat) check("recall.py", path);
else if (paired || prepared) check("district.py", path);
else check("incident.py", "audit", path);
