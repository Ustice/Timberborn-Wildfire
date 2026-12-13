import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

const [mode, parent, ...extra] = Bun.argv.slice(2);
const returning = mode === "return";
const near = mode === "near" || mode === "near-standard";
const standard = mode === "standard" || mode === "near-standard";
const aligned = mode === "aligned" || mode === "near";
const station = mode === "station" || standard || aligned;
const later = mode === "dry" || station || returning;
const fire = mode === "fire" || mode === "dry" || station;
if (extra.length || (mode === "resume" || fire || returning ? !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")
    : mode !== "start" || parent !== undefined) || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Use start, resume, fire, dry, station, standard, aligned, near, near-standard or return with QA-Wildfire-… without district timing");

function check(script: string, ...args: string[]) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, script), ...args],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Iron Teeth settlement audit failed");
}

const name = newTrial();
const path = join(layout.runs, name);
console.log("Trial", path);
const previous = parent ? join(layout.runs, parent) : undefined;
if (previous && returning) check("restock.py", "parent", previous);
else if (previous) check("iron.py", previous);
const source = previous ? join(previous, returning ? "fire-4010.timber" : later ? "end.timber" : "day-215.timber")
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
if (station) writeFileSync(join(path, "district"), "station");
if (fire) check("ironfire.py", "prepare", source, copy);
else copyFileSync(source, copy);
const copySeal = fire ? checksum(copy) : seal;
if (checksum(copy) !== copySeal) throw new Error("Copy changed");
writeFileSync(join(path, "season"), later ? "217" : "216");
if (returning) writeFileSync(join(path, "district"), "return");
if (returning) writeFileSync(join(path, "incident"), "4010");
stageResponse(path, "season");
const bundle = "ComputeShaders/wildfire_compute_mac";
if (previous && checksum(join(previous, "probe", bundle)) !== checksum(join(path, "probe", bundle)))
  throw new Error("Use the same compute bundle on restart");
await launch(name, "Following a drought in an Iron Teeth colony.");
if (!existsSync(copy) || checksum(copy) !== copySeal || checksum(source) !== seal) throw new Error("Source or copy changed");
if (returning && previous) check("restock.py", "audit", path, previous);
else if (fire) check("ironfire.py", "audit", path, source);
else check("iron.py", path, ...(previous ? [previous] : []));
