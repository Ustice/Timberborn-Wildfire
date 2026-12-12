// One Mac development fixture. The launcher owns the QA lock until the game exits.
import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join, resolve } from "node:path";
import { checksum, install, restore } from "./session";
import { backupAudit, dispatched, type Drill, freshStart, instructions, interactive, isChallenge, markers, twoFlags } from "./drill";
import { checkCrew, checkWind, windOffset } from "./crew";
import { bucketSource, latestBucket, sealBucket } from "./bucket";
import { sealSalvage, salvageSource } from "./salvage";
import { dryCrewSource, sealCrew, checkContinuation } from "./continue-crew";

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

function sourceSave(drill: Drill) {
  const fixture = join(input, "forest.timber");
  const expected = "47721b5c6f9ab31db62d9491ab8ee10b90360d56ce15a4b995047c788b7b9842";
  if (checksum(fixture) !== expected) throw new Error("Only the isolated forest fixture is supported");
  if (drill.mode === "runner" && drill.resume !== undefined) {
    markers(drill, false);
    return { file: bucketSource(join(layout.runs, drill.resume), drill.resume,
      drill.challenge === "shift" || drill.challenge === "backup" ? drill.challenge : drill.challenge === "save-return" ? "return" : "bucket"), start: 240, crew: false };
  }
  if (drill.mode !== "follow" && drill.mode !== "recover") {
    return { file: fixture, start: freshStart(drill), crew: false };
  }
  if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(drill.source)) throw new Error("Invalid source drill name");
  const dir = join(layout.runs, drill.source);
  if (drill.mode === "recover") return { file: salvageSource(dir, drill.source), start: 240, crew: false };
  if (existsSync(join(dir, "crew.csv"))) {
    const start = dryCrewSource(dir, drill.source, join(root, "docs/research/grove/wind.csv"));
    return { file: join(dir, "incident.timber"), start, crew: true };
  }
  const log = readFileSync(join(dir, "game.log"), "utf8");
  if (!existsSync(join(dir, "plan-ignition")) || !existsSync(join(dir, "completed-lock/lock.json")) ||
      !log.includes("GROVE incident captured in Save at 3400") || !log.includes("STAND done") ||
      /Exception:|Shader error/.test(log) || checksum(join(dir, "copy", drill.source + ".timber")) !== expected) {
    throw new Error("Expected a completed local drill with an active late burn");
  }
  return { file: join(dir, "incident.timber"), start: 210, crew: false };
}

function prepare(name: string, drill: Drill) {
  const path = join(layout.runs, name);
  const manifest = join(layout.mod, "manifest.json");
  if (JSON.parse(readFileSync(manifest, "utf8")).Id !== "JasonKleinberg.Wildfire") {
    throw new Error("Expected the Wildfire development installation");
  }
  const { file: original, start, crew: followCrew } = sourceSave(drill);
  mkdirSync(path);
  console.log("Trial", path);
  const build = Bun.spawnSync(["dotnet", "build", join(root, "scripts/qa/field/FieldProbe.csproj"),
    "--nologo", "-p:ForestDrill=" + path, "-p:RunnerDrill=" + (drill.mode === "runner"),
    "-p:StandingSalvage=" + (drill.mode === "salvage" || drill.mode === "recover"),
    "-o", join(path, "build")], { stdout: "inherit", stderr: "inherit" });
  if (!build.success) throw new Error("Probe build failed");
  mkdirSync(join(path, "probe/Scripts"), { recursive: true });
  copyFileSync(manifest, join(path, "probe/manifest.json"));
  copyFileSync(join(path, "build/FieldProbe.dll"), join(path, "probe/Scripts/FieldProbe.dll"));
  copyFileSync(join(input, "field"), join(path, "field"));
  copyFileSync(join(root, "docs/research/grove/wind.csv"), join(path, "wind.csv"));
  const flags = markers(drill, followCrew);
  if (drill.mode === "salvage") writeFileSync(join(path, "tank-reserve"), "120");
  if (drill.mode === "pond") {
    writeFileSync(join(path, "tank-reserve"), "160");
    if (drill.crew) copyFileSync(join(root, "scripts/qa/field/crew.csv"), join(path, "crew.csv"));
  }
  for (const flag of ["forest", "ridge-pines", "terrain", "export-scars", "export-aftermath",
    "trace-pines", "native-wind", "paced", "living-patch", "apply-mortality", ...flags]) {
    writeFileSync(join(path, flag), "");
  }
  writeFileSync(join(path, "weather-start"), String(start));
  writeFileSync(join(path, "ash-source"), "spark");
  writeFileSync(join(path, "spark-tile"), "22");
  mkdirSync(join(path, "copy"));
  const copy = join(path, "copy", name + ".timber");
  if (drill.mode === "pond" || drill.mode === "salvage" || (drill.mode === "runner" && !drill.resume)) {
    const dry = Bun.spawnSync(["python3", "-B", join(root, "scripts/qa/field/dry_forest.py"), original, copy, drill.mode === "pond" ? drill.water :
      twoFlags(drill) ? "pair" : "isolated"],
      { stdout: "inherit", stderr: "inherit" });
    if (!dry.success) throw new Error("Could not create the empty riverbed");
  } else {
    copyFileSync(original, copy);
    if (checksum(copy) !== checksum(original)) throw new Error("Save copy differs");
  }
  return { path, followCrew, start };
}

async function play(drill: Drill) {
  if (existsSync(layout.lock)) throw new Error("Shared QA lock is held");
  if (!running("steam_osx")) throw new Error("Start Steam first");
  const name = "QA-Wildfire-" + crypto.randomUUID().replaceAll("-", "");
  const { path, followCrew, start } = prepare(name, drill);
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
    console.log(instructions(drill));
    while (running("Timberborn")) await Bun.sleep(1000);
    copyFileSync(log, join(path, "game.log"));
  } finally {
    while (running("Timberborn")) await Bun.sleep(1000);
    restore(layout, name);
    console.log("Original mod verified. The disposable save is back in the trial folder.");
  }
  const result = readFileSync(join(path, "game.log"), "utf8");
  if (drill.mode === "recover") {
    if (!result.includes("GROVE recovered 110 carried=1 flag=1") || !result.includes("STAND done") ||
        !result.includes("GROVE starting forest drill") || /Exception:|Shader error/.test(result))
      throw new Error("Missing harvest receipt");
    console.log("One log recovered at the flag.");
    return;
  }
  const active = existsSync(join(path, "incident.timber"));
  const cold = existsSync(join(path, "aftermath.timber"));
  if (active === cold || (active && !result.includes("GROVE incident captured in Save")) || !result.includes("STAND done") ||
      !result.includes("GROVE starting forest drill") || /Exception:|Shader error/.test(result)) {
    throw new Error("Drill ended without a verified completion. See the trial log.");
  }
  if (drill.mode === "salvage") {
    sealSalvage(path, name);
    console.log("To harvest, run bun scripts/qa/forest/play.ts recover " + name);
  }
  if (drill.mode === "runner" && drill.challenge === "shift") {
    const control = drill.resume ? join(layout.runs, drill.resume) : path;
    const audit = Bun.spawnSync(["python3", "-B", join(root, "scripts/qa/field/check_full_shift.py"), control,
      ...(drill.resume ? [path] : [])], { stdout: "inherit", stderr: "inherit" });
    if (!audit.success) throw new Error("Could not verify the shift");
    if (!drill.resume) sealBucket(path, name, "shift");
    return;
  }
  if (drill.mode === "runner" && drill.resume) {
    const reviews = result.split(/\r?\n/).filter(row => row.startsWith("WATCH "));
    if (drill.watch ? reviews.length !== 1 || reviews[0] !== "WATCH resumed 220" : reviews.length !== 0)
      throw new Error("Unexpected resume policy");
    const audit = Bun.spawnSync(["python3", "-B", join(root, "scripts/qa/field", drill.challenge === "backup" ? "check_backup_resume.py" : drill.challenge === "save-return" ? "check_return.py" : "check_bucket.py"),
      join(layout.runs, drill.resume), path], { stdout: "inherit", stderr: "inherit" });
    if (!audit.success) throw new Error("Could not verify resumed delivery");
    return;
  }
  if (drill.mode === "runner") {
    checkWind(result, readFileSync(join(path, "wind.csv"), "utf8"), 240);
    for (const line of result.split("\n")) {
      if (line.startsWith("RUNNER ") && !line.startsWith("RUNNER position ")) console.log(line);
    }
    if (drill.challenge === "backup" || dispatched(result, drill.watch)) {
      const audit = Bun.spawnSync(["python3", "-B", join(root, "scripts/qa/field/worker_paths.py"), path,
        drill.challenge === "backup" ? backupAudit(result, drill.watch) :
        drill.challenge === "save-return" ? "--interrupt" :
        "--" + (drill.challenge === "save-bucket" ? "dispatch" : drill.challenge ?? "dispatch")],
        { stdout: "inherit", stderr: "inherit" });
      if (!audit.success) throw new Error("Could not verify the bucket and return to logging");
      if (drill.challenge === "save-bucket" || drill.challenge === "save-return")
        sealBucket(path, name, drill.challenge === "save-return" ? "return" : "bucket");
      if (drill.challenge === "backup" && drill.watch) sealBucket(path, name, "backup");
    }
  }
  if (followCrew) checkContinuation(result, readFileSync(join(path, "wind.csv"), "utf8"), start, active);
  let canFollow = drill.mode === "burn" && result.includes("GROVE incident captured in Save at 3400 ");
  if (drill.mode === "pond" && drill.crew) {
    checkWind(result, readFileSync(join(path, "wind.csv"), "utf8"), drill.crew.start);
    console.log("Crew replay verified", checkCrew(result, readFileSync(join(path, "crew.csv"), "utf8"), active));
    if (active && result.includes("GROVE crew finished on dry ground")) {
      sealCrew(path, name);
      canFollow = true;
    }
  }
  if (active) console.log("The last trees were still burning. Saved full state in incident.timber.");
  if (active && canFollow) console.log("To continue, run bun scripts/qa/forest/play.ts follow " + name);
  for (const line of result.split("\n")) {
    if (/^GROVE (selected|tank|cleared|outcome|scars saved)/.test(line)) console.log(line);
  }
}

if (process.platform !== "darwin") throw new Error("This fixture currently requires the Mac development setup");
requireIdle();
const [command = "240", id, ...extra] = Bun.argv.slice(2);
if (command === "restore" && id && !extra.length) restore(layout, id);
else if (command === "resume-return" && id && !extra.length)
  await play({ mode: "runner", watch: false, film: false, challenge: "save-return", resume: id });
else if (command === "resume-bucket" && id && !extra.length) await play({ mode: "runner", watch: false, film: false, resume: id });
else if (isChallenge(command) && id === undefined)
  await play({ mode: "runner", watch: false, film: false, challenge: command });
else if (command === "runner" && id === undefined) await play({ mode: "runner", watch: false, film: false });
else if (command === "watch" && !extra.length && interactive(id))
  await play({ mode: "runner", watch: true, film: false, challenge: id });
else if (command === "watch" && !extra.length && id === "resume-shift")
  await play({ mode: "runner", watch: true, film: false, challenge: "shift", resume: latestBucket(layout.runs, "shift") });
else if (command === "watch" && !extra.length && id === "resume-backup")
  await play({ mode: "runner", watch: true, film: false, challenge: "backup", resume: latestBucket(layout.runs, "backup") });
else if (command === "watch" && !extra.length && id === "resume")
  await play({ mode: "runner", watch: true, film: false, resume: latestBucket(layout.runs) });
else if (command === "watch" && !extra.length && (id === undefined || id === "film"))
  await play({ mode: "runner", watch: true, film: id === "film" });
else if (command === "salvage" && id === undefined) await play({ mode: "salvage" });
else if (command === "recover" && id && !extra.length) await play({ mode: "recover", source: id });
else if (command === "follow" && id && !extra.length) await play({ mode: "follow", source: id });
else if (command === "pond" && (id === undefined || id === "river" || id === "isolated") &&
  (!extra.length || (extra.length === 1 && extra[0] === "film"))) {
  await play({ mode: "pond", water: id ?? "river", film: extra.length > 0 });
}
else if (command === "crew" && !extra.length) {
  await play({ mode: "pond", water: "isolated", film: false, crew: { start: windOffset(id) } });
}
else if (command === "burn" && id === undefined) await play({ mode: "burn" });
else if (id === undefined) await play({ mode: "cut", start: windOffset(command) });
else throw new Error("Expected watch [film|resume|resume-backup|shift|resume-shift|busy|backup|front|detour|reserve|demolition|outage|outage-delivery], runner, save-return, resume-return QA-Wildfire-…, save-bucket, resume-bucket QA-Wildfire-…, reserve, demolition, outage, outage-delivery, recall, front, detour, pair, busy, interrupt, backup, salvage, pond [river|isolated] [film], crew [offset], burn, a wind offset (0–240, every 30) or follow/recover/restore QA-Wildfire-…");
