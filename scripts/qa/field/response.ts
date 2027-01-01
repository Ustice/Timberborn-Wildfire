import { cpSync, mkdirSync, renameSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout, root } from "../forest/launch";
import { observers } from "./player";
import { stageLocalAssets } from "./local";

export function stageResponse(path: string, faction: keyof typeof observers) {
  const observer = observers[faction];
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
  const revision = Bun.spawnSync(["git", "describe", "--always", "--abbrev=10", "--dirty", "--match", ""], { cwd: root });
  const checkout = revision.success ? revision.stdout.toString().trim() : "an unversioned checkout";
  stageLocalAssets(layout.mod, stage, checkout);
  mkdirSync(join(stage, "Scripts"));
  // Both directories belong to this one fresh trial. Archive a single
  // copy of each assembly inside the exact, hash-checked probe.
  for (const dll of ["Wildfire.Core.dll", "Wildfire.Timberborn.dll"])
    renameSync(join(path, "build", dll), join(stage, "Scripts", dll));
}
