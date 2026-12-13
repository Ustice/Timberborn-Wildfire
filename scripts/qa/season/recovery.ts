import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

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
  stageResponse(path, "season");
  prepare?.(join(path, "probe"));
  const bundle = "ComputeShaders/wildfire_compute_mac";
  if (checksum(join(previous, "probe", bundle)) !== checksum(join(path, "probe", bundle)))
    throw new Error("Use the same compute bundle on restart");
  await launch(name, "Following the colony after the grove burn.");
  if (checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Source or copy changed");
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, audit), path, source],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Recovery audit failed");
}
