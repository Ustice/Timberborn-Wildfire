import { copyFileSync, cpSync, mkdirSync, renameSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout, root } from "../forest/launch";
import { checksum } from "../forest/session";

// Use the installed bundle unless testing a newly compiled shader in the private probe.
export function stageResponse(path: string, faction: "warden" | "bell" | "burn" | "automation" | "season") {
  const observer = { bell: "BellObserver", warden: "WardenObserver", burn: "BurnObserver", automation: "SensorObserver", season: "SeasonObserver" }[faction];
  const build = Bun.spawnSync(["dotnet", "build", join(root, "scripts/qa", faction, observer + ".csproj"),
    "--nologo", "-c", "Release", "-p:WildfireDevelopmentQa=false", "-p:ForestDrill=" + path,
    "-o", join(path, "build")], { stdout: "inherit", stderr: "inherit" });
  if (!build.success) throw new Error("Observer build failed");
  if (faction === "season" && process.env.WILDFIRE_SEASON_VIEWS === "1")
    writeFileSync(join(path, "season-views"), "1");
  stageWildfire(path);
  renameSync(join(path, "build", observer + ".dll"), join(path, "probe/Scripts", observer + ".dll"));
}

export function stageWildfire(path: string) {
  const stage = join(path, "probe");
  cpSync(join(root, "src/Wildfire.Timberborn/Data"), stage, { recursive: true });
  cpSync(join(layout.mod, "ComputeShaders"), join(stage, "ComputeShaders"), { recursive: true });
  const compute = process.env.WILDFIRE_QA_COMPUTE;
  if (compute) {
    const bundle = "wildfire_compute_mac";
    for (const file of [bundle, bundle + ".manifest"])
      copyFileSync(join(compute, file), join(stage, "ComputeShaders", file));
    console.log("Private compute bundle", checksum(join(stage, "ComputeShaders", bundle)));
  }
  const effects = process.env.WILDFIRE_QA_EFFECTS;
  if (effects) {
    const bundle = "wildfire_effects_mac";
    for (const file of [bundle, bundle + ".manifest"])
      copyFileSync(join(effects, file), join(stage, "ComputeShaders", file));
    console.log("Private effects bundle", checksum(join(stage, "ComputeShaders", bundle)));
  }
  copyFileSync(join(layout.mod, "manifest.json"), join(stage, "manifest.json"));
  mkdirSync(join(stage, "Scripts"));
  // Both directories belong to this one fresh trial. Archive a single
  // copy of each assembly inside the exact, hash-checked probe.
  for (const dll of ["Wildfire.Core.dll", "Wildfire.Timberborn.dll"])
    renameSync(join(path, "build", dll), join(stage, "Scripts", dll));
}
