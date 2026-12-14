import { copyFileSync, existsSync, mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";

const [id, mode, ...extra] = Bun.argv.slice(2);
const prepared = mode === "prepared" || mode === "heat";
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(id) || extra.length || (mode !== undefined && !prepared) ||
    prepared === (Bun.env.WildfireTripTiming === "true"))
  throw new Error("Use a prepared pond at normal cadence or an early recall with WildfireTripTiming=true");
const parent = join(layout.runs, id);
requireArchivedProbe(parent);
const source = join(parent, prepared ? "fire-16320.timber" : "recall.timber");
const seal = checksum(source);
const name = newTrial();
const path = join(layout.runs, name);
const copy = join(path, "copy", name + ".timber");
const bundle = join("probe", "ComputeShaders", "wildfire_compute_mac");
const audit = mode === "heat" ? "burn_heat.py" : prepared ? "wetness.py" : "bucket.py";
function inspect(action: string) {
  const check = Bun.spawnSync(["python3", "-B", join(import.meta.dir, audit), action, parent, path],
    { stdout: "inherit", stderr: "inherit" });
  if (!check.success) throw new Error("Bucket replay check failed");
}

console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
copyFileSync(source, copy);
writeFileSync(join(path, "season"), "81");
inspect("prepare");
stageResponse(path, "season");
const expected = (!prepared && Bun.env.WILDFIRE_BUCKET_SHADER) || checksum(join(parent, bundle));
if (checksum(join(path, bundle)) !== expected || checksum(copy) !== seal)
  throw new Error("Expected the pinned shader and an unchanged ignition copy");
await launch(name, "Replaying bucket delivery schedules in isolated GPU buffers.");
if (!existsSync(join(path, "completed-lock", "lock.json")) || checksum(source) !== seal || checksum(copy) !== seal)
  throw new Error("Incomplete replay or modified save");
inspect("audit");
