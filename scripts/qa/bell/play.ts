import { copyFileSync, cpSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout, launch, newTrial, root } from "../forest/launch";
import { checksum } from "../forest/session";

const [command = "observe", id, ...extra] = Bun.argv.slice(2);
const mode = command === "steady" ? "pause" : command;
if (extra.length || (mode === "resume" ? !/^QA-Wildfire-[a-f0-9]{32}$/.test(id ?? "")
    : id !== undefined || (mode !== "observe" && mode !== "pause")))
  throw new Error("Expected observe, pause, steady or resume QA-Wildfire-…");
const film = Bun.env.WILDFIRE_POUR_FILM === "1";
if (film && mode !== "observe") throw new Error("Film the ordinary delivery with observe");
const name = newTrial();
const path = join(layout.runs, name);
const original = join(layout.saves, "QA Generated Folktails 2026-09-10", "QA-FireBell-FinalPositive841.timber");
const expected = "2a6abc2eed1125cdbedd36f5b47fdd64f7f8499b974fa1ec552786eb38747be5";
const manifest = join(layout.mod, "manifest.json");
if (JSON.parse(readFileSync(manifest, "utf8")).Id !== "JasonKleinberg.Wildfire" || checksum(original) !== expected)
  throw new Error("Expected the development mod and the single seeded Folktails incident");
function audit(folder: string, control?: string) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "check.py"), folder, ...(control ? [control] : [])],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Bell response did not match the native save");
}

function steady(operation: "verify" | "create", file: string) {
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "wind.py"), operation, original, file],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Expected only the postponed weather roll");
}

const control = id ? join(layout.runs, id) : undefined;
let source = original;
let digest = expected;
let remaining = 25;
if (control) {
  if (!existsSync(join(control, "completed-lock/lock.json")) ||
      readFileSync(join(control, "bell"), "utf8") !== "pause")
    throw new Error("Expected a completed pause trial from the pinned settlement");
  const start = join(control, "copy", id + ".timber");
  if (existsSync(join(control, "steady"))) steady("verify", start);
  else if (checksum(start) !== expected) throw new Error("Unexpected trial input");
  audit(control);
  const log = readFileSync(join(control, "game.log"), "utf8");
  const entries = [...log.matchAll(/^BELL saved return at (\d+)\r?$/gm)];
  if (entries.length !== 1 || /Exception:|Shader error|BELL failed/.test(log)) throw new Error("Missing clean return");
  remaining -= Number(entries[0]![1]);
  if (!(remaining > 0 && remaining < 25)) throw new Error("Invalid remaining time");
  source = join(control, "return.timber");
  digest = checksum(source);
}
mkdirSync(path);
console.log("Trial", path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
if (control) writeFileSync(join(path, "remaining"), String(remaining));
if (command === "steady") {
  steady("create", copy);
  writeFileSync(join(path, "steady"), "4");
} else {
  copyFileSync(source, copy);
  if (checksum(copy) !== digest) throw new Error("Fixture copy differs");
}
writeFileSync(join(path, "bell"), mode);
if (film) writeFileSync(join(path, "film"), "review");
if (film || Bun.env.WILDFIRE_GEAR_REVIEW === "1") writeFileSync(join(path, "gear"), "review-pour");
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
audit(path, control);
if (mode === "pause") console.log("To restart, run bun scripts/qa/bell/play.ts resume " + name);
