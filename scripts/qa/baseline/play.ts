import { isolateRecorder } from "./isolate";
import { cpSync, copyFileSync, existsSync, mkdirSync, readdirSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stageWildfire } from "../field/response";
import { layout, launch, newTrial, root } from "../forest/launch";
import { validateTimberbornModArtifact } from "../../release-package-validation";
import { checksum, requireArchivedProbe } from "../forest/session";

const [mode, trial, ...extra] = Bun.argv.slice(2);
const verify = mode === "wildfire" && trial === "local-verify";
const trace = mode === "wildfire" && (trial === "local-trace" || verify);
const budget = mode === "control" && (trial === "budget" || trial === "spread");
const sweep = trial === "speeds" || trial === "phases" || budget;
const local = trial === "local" || trace || sweep;
const slices = trial === "slices" || trial === "paired";
const watch = trial === "watch";
const startup = local || slices || watch ? undefined : trial;
if ((mode !== "control" && mode !== "wildfire") || extra.length ||
    (trial !== undefined && !local && (mode !== "wildfire" || !["cold", "prime", "slices", "paired", "watch"].includes(trial))))
  throw new Error("Expected control spread, control budget, control speeds, wildfire speeds, control phases, wildfire phases, control, control local, wildfire local, wildfire local-trace, wildfire local-verify, wildfire, wildfire cold, wildfire prime, wildfire slices, wildfire paired or wildfire watch");
const name = newTrial();
const path = join(layout.runs, name);
const source = local ? Bun.env.WILDFIRE_BASELINE_SOURCE : join(layout.saves, "Wildfire testing", "2026-05-03 09h47m, Day 23-18.autosave.timber");
const seal = local ? Bun.env.WILDFIRE_BASELINE_SHA256 : "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b";
if (!source?.endsWith(".timber") || !seal || !/^[0-9a-f]{64}$/.test(seal))
  throw new Error("Set WILDFIRE_BASELINE_SOURCE and WILDFIRE_BASELINE_SHA256 to a pinned private save");
const manifest = JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8"));
if (manifest.Id !== "JasonKleinberg.Wildfire" || checksum(source) !== seal) throw new Error("Unexpected mod or input");
console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
copyFileSync(source, copy);
if (checksum(copy) !== seal) throw new Error("Copy changed");
writeFileSync(join(path, "season"), "454");
writeFileSync(join(path, "baseline"), mode);
if (budget) writeFileSync(join(path, "tick-budget"), trial === "spread" ? "spread" : "1");
if (sweep) writeFileSync(join(path, "speed-sweep"), "96");
if (trial === "phases") writeFileSync(join(path, "tick-phases"), "1");
if (local) writeFileSync(join(path, "local-source"), seal);
if (trial === "paired") writeFileSync(join(path, "paired-ticks"), "1200");
if (verify) writeFileSync(join(path, "local-verify"), "trial");
if (trace) writeFileSync(join(path, "local-trace"), "trial");
if (watch) writeFileSync(join(path, "watch-members"), "trial");
if (slices) writeFileSync(join(path, "slices"), "512");
if (startup) writeFileSync(join(path, "startup"), startup);
if (startup === "cold") writeFileSync(join(path, "cold-layout"), "trial");
function build(project: string, ...flags: string[]) {
  const result = Bun.spawnSync(["dotnet", "build", project, "--nologo", "-c", "Release",
    "-o", join(path, "build"), ...flags], { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Build failed");
}
build(join(import.meta.dir, "FrameRecorder.csproj"), "-p:ForestDrill=" + path);
const probe = join(path, "probe");
if (mode === "control") {
  // Documents can recreate directories from the previous installation.
  // Stage their empty roots so sync produces recognizable numbered mirrors.
  mkdirSync(probe);
  for (const item of readdirSync(layout.mod, { withFileTypes: true }))
    if (item.isDirectory()) mkdirSync(join(probe, item.name));
  mkdirSync(join(probe, "Scripts"), { recursive: true });
  // Keep the local mod slot, with no Wildfire content or gameplay assemblies.
  writeFileSync(join(probe, "manifest.json"), JSON.stringify({ ...manifest,
    Name: "Frame Recorder", Description: "Disposable native clock comparison." }));
} else if (sweep) {
  const source = Bun.env.WILDFIRE_QA_PACKAGE;
  if (!source) throw new Error("Use an extracted macOS playtest for the speed comparison");
  const kit = validateTimberbornModArtifact(source, "Wildfire");
  const files = Object.fromEntries(kit.files.map(file => [file, checksum(join(source, file))]));
  cpSync(source, probe, { recursive: true, force: false, errorOnExist: true });
  for (const [file, digest] of Object.entries(files))
    if (checksum(join(probe, file)) !== digest) throw new Error("Player file changed during staging");
  writeFileSync(join(path, "player-package.json"), JSON.stringify(files));
} else {
  build(join(root, "src/Wildfire.Timberborn/Wildfire.Timberborn.csproj"),
    "-p:WildfireDevelopmentQa=false", "-p:ForestDrill=", "-p:WildfireVerifyProjection=" + verify,
    "-p:WildfireLocalTrace=" + (trace ? path : ""),
    "-p:WildfireWatchTrial=" + (watch ? path : ""),
    "-p:WildfireRegistryTrial=" + (slices ? path : ""),
    "-p:WildfireStartupTrial=" + (startup === "cold" ? path : ""));
  stageWildfire(path);
}
renameSync(join(path, "build/FrameRecorder.dll"), join(probe, "Scripts/FrameRecorder.dll"));

if (verify) Bun.env.WildfireVerifyProjection = "true";
await launch(name, "Following native ticks in a disposable colony.", () => isolateRecorder(path));
requireArchivedProbe(path);
if (!existsSync(copy) || checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Source or copy changed");
const log = readFileSync(join(path, "game.log"), "utf8");
if (!log.includes("BASELINE complete") || /BASELINE failed|Exception:|^wildfire_\w+_failed /m.test(log))
  throw new Error("Recorder did not finish cleanly");
if (trial === "phases" && !existsSync(join(path, "phases.tsv")))
  throw new Error("Native tick phase recording is missing");
if (trial === "local-trace" && Bun.env.WildfireAuditFieldDeltas?.toLowerCase() === "true") {
  const ticks = (event: string) => Array.from(log.matchAll(new RegExp("^wildfire_field_" + event + " tick=(\\d+)", "gm")), m => m[1]);
  const published = ticks("published");
  if (!published.length || published.join() !== ticks("updates_verified").join())
    throw new Error("Incomplete field audit");
  console.log("Verified GPU planes and public observations on " + published.length + " steps");
}
console.log(log.match(/^BASELINE complete.*$/m)?.[0]);
