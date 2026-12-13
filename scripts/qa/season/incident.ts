import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";

const [mode, id, ...extra] = Bun.argv.slice(2);
if (!/^(start|resume)$/.test(mode) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(id) || extra.length)
  throw new Error("Expected start or resume and a completed trial name");
const parent = join(layout.runs, id);
const source = join(parent, mode === "start" ? "day-80.timber" : "fire-13440.timber");
if (!existsSync(join(parent, "completed-lock/lock.json")) ||
    JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire")
  throw new Error("Expected a completed trial and development installation");
requireArchivedProbe(parent);
const seal = checksum(source);
const name = newTrial();
const path = join(layout.runs, name);
const copy = join(path, "copy", name + ".timber");
function run(...args: string[]) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "incident.py"), ...args],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Incident check failed");
}
console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
if (mode === "start") run("prepare", source, copy);
else copyFileSync(source, copy);
run("verify", source, copy);
writeFileSync(join(path, "season"), "81");
writeFileSync(join(path, "incident"), mode === "start" ? "13410" : "13440");
stageResponse(path, "season");
await launch(name, "Following a drought incident in a private copy.");
if (checksum(source) !== seal) throw new Error("Original checkpoint changed");
run("verify", source, copy);
run("audit", path);
