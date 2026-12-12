import { copyFileSync, cpSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout, launch, newTrial, root } from "../forest/launch";
import { checksum } from "../forest/session";

const [mode = "observe", ...extra] = Bun.argv.slice(2);
if (extra.length || (mode !== "observe" && mode !== "pause")) throw new Error("Expected observe or pause");
const name = newTrial();
const path = join(layout.runs, name);
const original = join(layout.saves, "QA Generated Folktails 2026-09-10", "QA-FireBell-FinalPositive841.timber");
const expected = "2a6abc2eed1125cdbedd36f5b47fdd64f7f8499b974fa1ec552786eb38747be5";
const manifest = join(layout.mod, "manifest.json");
if (JSON.parse(readFileSync(manifest, "utf8")).Id !== "JasonKleinberg.Wildfire" || checksum(original) !== expected)
  throw new Error("Expected the development mod and the single seeded Folktails incident");
mkdirSync(path);
console.log("Trial", path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
copyFileSync(original, copy);
if (checksum(copy) !== expected) throw new Error("Fixture copy differs");
writeFileSync(join(path, "bell"), mode);
const build = Bun.spawnSync(["dotnet", "build", join(import.meta.dir, "BellObserver.csproj"),
  "--nologo", "-c", "Release", "-p:WildfireDevelopmentQa=false", "-p:ForestDrill=" + path,
  "-o", join(path, "build")], { stdout: "inherit", stderr: "inherit" });
if (!build.success) throw new Error("Observer build failed");
const stage = join(path, "probe");
cpSync(join(root, "src/Wildfire.Timberborn/Data"), stage, { recursive: true });
cpSync(join(layout.mod, "ComputeShaders"), join(stage, "ComputeShaders"), { recursive: true });
copyFileSync(manifest, join(stage, "manifest.json"));
mkdirSync(join(stage, "Scripts"));
for (const dll of ["Wildfire.Core.dll", "Wildfire.Timberborn.dll", "BellObserver.dll"])
  copyFileSync(join(path, "build", dll), join(stage, "Scripts", dll));
await launch(name, "Observing the staffed bell on the disposable copy.");
const log = readFileSync(join(path, "game.log"), "utf8");
for (const line of log.split("\n")) if (line.startsWith("BELL ")) console.log(line);
if (!existsSync(join(path, "after.timber")) || !log.includes("BELL finished") || /Exception:|Shader error|BELL failed/.test(log))
  throw new Error("Incomplete bell trial");
const audit = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "check.py"), path], { stdout: "inherit", stderr: "inherit" });
if (!audit.success) throw new Error("Bell response did not match the native save");
