import { copyFileSync, cpSync, mkdirSync } from "node:fs";
import { join } from "node:path";
import { layout, root } from "../forest/launch";

// Settlement observers load release code, current source data and the installed Mac shaders.
export function stageResponse(path: string, faction: "warden" | "bell" | "burn" | "automation" | "season") {
  const observer = { bell: "BellObserver", warden: "WardenObserver", burn: "BurnObserver", automation: "SensorObserver", season: "SeasonObserver" }[faction];
  const build = Bun.spawnSync(["dotnet", "build", join(root, "scripts/qa", faction, observer + ".csproj"),
    "--nologo", "-c", "Release", "-p:WildfireDevelopmentQa=false", "-p:ForestDrill=" + path,
    "-o", join(path, "build")], { stdout: "inherit", stderr: "inherit" });
  if (!build.success) throw new Error("Observer build failed");
  const stage = join(path, "probe");
  cpSync(join(root, "src/Wildfire.Timberborn/Data"), stage, { recursive: true });
  cpSync(join(layout.mod, "ComputeShaders"), join(stage, "ComputeShaders"), { recursive: true });
  copyFileSync(join(layout.mod, "manifest.json"), join(stage, "manifest.json"));
  mkdirSync(join(stage, "Scripts"));
  for (const dll of ["Wildfire.Core.dll", "Wildfire.Timberborn.dll", observer + ".dll"])
    copyFileSync(join(path, "build", dll), join(stage, "Scripts", dll));
}
