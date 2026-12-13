import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

const [mode, parent, ...extra] = Bun.argv.slice(2);
if (extra.length || (mode === "resume" ? !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")
    : mode !== "start" || parent !== undefined) || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Use start or resume QA-Wildfire-… without district timing");

function audit(path: string, previous?: string) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "iron.py"), path, ...(previous ? [previous] : [])],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Iron Teeth settlement audit failed");
}

const name = newTrial();
const path = join(layout.runs, name);
console.log("Trial", path);
const previous = parent ? join(layout.runs, parent) : undefined;
if (previous) audit(previous);
const source = previous ? join(previous, "day-215.timber")
  : join(layout.saves, "The Rig", "2026-04-21 20h21m, Day 11-18.autosave.timber");
const seal = previous ? checksum(source) : "6c3532711e89e672a71d2b9bf0bbe1c6916d65d94bb83701bf13c97720bf9bff";
if (checksum(source) !== seal || JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire")
  throw new Error("Expected the pinned colony and development installation");

mkdirSync(path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
copyFileSync(source, copy);
if (checksum(copy) !== seal) throw new Error("Copy changed");
writeFileSync(join(path, "season"), "216");
writeFileSync(join(path, "season-clock"), "3");
stageResponse(path, "season");
const bundle = "ComputeShaders/wildfire_compute_mac";
if (previous && checksum(join(previous, "probe", bundle)) !== checksum(join(path, "probe", bundle)))
  throw new Error("Use the same compute bundle on restart");
await launch(name, "Following a drought in an Iron Teeth colony.");
if (!existsSync(copy) || checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Source or copy changed");
audit(path, previous);
