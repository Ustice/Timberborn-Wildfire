import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";

const [mode, parent, ...extra] = Bun.argv.slice(2);
if (!["start", "reload", "priority", "finished", "supported"].includes(mode) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length
    || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Expected start, supported, priority, finished or reload and the matching archive");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const reload = mode === "reload" || mode === "priority";
const finished = mode === "finished";
const source = join(previous, finished ? "built.timber" : reload ? "ordered.timber" : "end.timber");
const dawn = "70affbb3eb6e680dddd2390263deca0258de6aa0ace32771e1c3f9b12f66fc71";
if (reload && (readFileSync(join(previous, "platform"), "utf8") !== "start"
    || checksum(join(previous, "copy", parent + ".timber")) !== dawn))
  throw new Error("Expected the original order trial");
if (finished && readFileSync(join(previous, "platform"), "utf8") !== "priority")
  throw new Error("Expected the completed high-priority trial");
const seal = reload || finished ? checksum(source) : dawn;
if (checksum(source) !== seal || JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire")
  throw new Error("Expected the pinned day 217 dawn and development installation");
const name = newTrial();
const path = join(layout.runs, name);
console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
copyFileSync(source, copy);
if (checksum(copy) !== seal) throw new Error("Copy changed");
writeFileSync(join(path, "platform"), mode);
writeFileSync(join(path, "season"), "218");
stageResponse(path, "season");
const bundle = "ComputeShaders/wildfire_compute_mac";
if (checksum(join(previous, "probe", bundle)) !== checksum(join(path, "probe", bundle)))
  throw new Error("Use the same compute bundle on restart");
await launch(name, "Following the replacement of a burned platform.");
if (checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Source or copy changed");
const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "deck.py"), path, source],
  { stdout: "inherit", stderr: "inherit" });
if (!result.success) throw new Error("Platform recovery audit failed");
