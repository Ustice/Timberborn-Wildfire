// One Mac development fixture. The launcher owns the QA lock until the game exits.
import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join, resolve } from "node:path";
import { checksum, install, restore } from "./session";

const root = resolve(import.meta.dir, "../../..");
const home = homedir();
const library = join(home, "Library");
const game = join(home, "Documents/Timberborn");
const locks = join(library, "Application Support/Timberborn/WildfireQA/locks");
const layout = {
  mod: join(game, "Mods/Wildfire"),
  saves: join(game, "ExperimentalSaves"),
  lock: join(locks, "build-deploy.lock"),
  runs: join(root, "artifacts/grove/drills"),
};
const input = join(layout.runs, "input");
const log = join(library, "Logs/Mechanistry/Timberborn/Player.log");

function running(app: string) {
  const result = Bun.spawnSync(["/usr/bin/pgrep", "-x", app]);
  if (result.exitCode === 1) return false;
  if (!result.success) throw new Error("Could not check " + app);
  return true;
}

function requireIdle() {
  if (running("Timberborn") || running("Unity")) throw new Error("A game or editor is already running");
}

function prepare(name: string, start: number, timing: boolean) {
  const path = join(layout.runs, name);
  const manifest = join(layout.mod, "manifest.json");
  if (JSON.parse(readFileSync(manifest, "utf8")).Id !== "JasonKleinberg.Wildfire") {
    throw new Error("Expected the Wildfire development installation");
  }
  const original = join(input, "forest.timber");
  if (checksum(original) !== "47721b5c6f9ab31db62d9491ab8ee10b90360d56ce15a4b995047c788b7b9842") {
    throw new Error("Only the isolated forest fixture is supported");
  }
  mkdirSync(path);
  console.log("Trial", path);
  const build = Bun.spawnSync(["dotnet", "build", join(root, "scripts/qa/field/FieldProbe.csproj"),
    "--nologo", "-p:ForestDrill=" + path, "-o", join(path, "build")], { stdout: "inherit", stderr: "inherit" });
  if (!build.success) throw new Error("Probe build failed");
  mkdirSync(join(path, "probe/Scripts"), { recursive: true });
  copyFileSync(manifest, join(path, "probe/manifest.json"));
  copyFileSync(join(path, "build/FieldProbe.dll"), join(path, "probe/Scripts/FieldProbe.dll"));
  copyFileSync(join(input, "field"), join(path, "field"));
  copyFileSync(join(root, "docs/research/grove/wind.csv"), join(path, "wind.csv"));
  for (const flag of ["forest", "ridge-pines", "terrain", "export-scars", "export-aftermath",
    "trace-pines", "trace-traffic", "native-wind", "paced", "living-patch", "apply-mortality", "plan-break"]) {
    writeFileSync(join(path, flag), "");
  }
  if (timing) writeFileSync(join(path, "plan-ignition"), "");
  writeFileSync(join(path, "weather-start"), String(start));
  writeFileSync(join(path, "ash-source"), "spark");
  writeFileSync(join(path, "spark-tile"), "22");
  mkdirSync(join(path, "copy"));
  const copy = join(path, "copy", name + ".timber");
  copyFileSync(original, copy);
  if (checksum(copy) !== checksum(original)) throw new Error("Save copy differs");
  return path;
}

async function play(start: number, timing = false) {
  if (existsSync(layout.lock)) throw new Error("Shared QA lock is held");
  if (!running("steam_osx")) throw new Error("Start Steam first");
  const name = "QA-Wildfire-" + crypto.randomUUID().replaceAll("-", "");
  const path = prepare(name, start, timing);
  requireIdle();
  const waitForExit = () => console.warn("Quit Timberborn to finish restoring the original mod.");
  process.on("SIGINT", waitForExit);
  process.on("SIGTERM", waitForExit);
  install(layout, name);
  try {
    const launch = Bun.spawnSync(["/usr/bin/open", "steam://rungameid/1062090"]);
    if (!launch.success) throw new Error("Steam launch failed");
    for (let i = 0; i < 120 && !running("Timberborn"); i++) await Bun.sleep(500);
    if (!running("Timberborn")) throw new Error("No Timberborn process appeared");
    console.log("Choose a plan in Timberborn. Finish review closes the drill.");
    while (running("Timberborn")) await Bun.sleep(1000);
    copyFileSync(log, join(path, "game.log"));
  } finally {
    while (running("Timberborn")) await Bun.sleep(1000);
    restore(layout, name);
    console.log("Original mod verified. The disposable save is back in the trial folder.");
  }
  const result = readFileSync(join(path, "game.log"), "utf8");
  const active = existsSync(join(path, "incident.timber"));
  const cold = existsSync(join(path, "aftermath.timber"));
  if (active === cold || (active && !result.includes("GROVE incident captured in Save")) || !result.includes("STAND done") ||
      !result.includes("GROVE starting forest drill") || /Exception:|Shader error/.test(result)) {
    throw new Error("Drill ended without a verified completion. See the trial log.");
  }
  if (active) console.log("The last trees were still burning. Saved full state in incident.timber.");
  for (const line of result.split("\n")) {
    if (/^GROVE (selected|cleared|outcome|scars saved)/.test(line)) console.log(line);
  }
}

if (process.platform !== "darwin") throw new Error("This fixture currently requires the Mac development setup");
requireIdle();
const [command = "240", id, ...extra] = Bun.argv.slice(2);
if (command === "restore" && id && !extra.length) restore(layout, id);
else if (command === "burn" && id === undefined) await play(210, true);
else if (/^(0|30|60|90|120|150|180|210|240)$/.test(command) && id === undefined) await play(Number(command));
else throw new Error("Expected burn, a wind offset in seconds (0–240, every 30) or restore QA-Wildfire-…");
