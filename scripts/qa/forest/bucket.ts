import { existsSync, readFileSync, readdirSync, statSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { checksum } from "./session";
import { checkWind } from "./crew";

type Trip = "bucket" | "return" | "backup" | "shift";

function inspect(path: string, name: string, trip: Trip) {
  const log = readFileSync(join(path, "game.log"), "utf8");
  const backup = trip === "backup" || trip === "shift";
  if ((trip === "shift") !== existsSync(join(path, "shift")) ||
      (trip === "return") !== existsSync(join(path, "interrupt")) ||
      backup !== existsSync(join(path, "backup")) ||
      (trip !== "bucket") !== log.includes("RUNNER detached 220 loaded=True"))
    throw new Error("Checkpoint does not match the requested trip");
  if (trip === "shift" && (!/^GROVE shift v2\r?$/m.test(log) || !/^WATCH backup allow=True\r?$/m.test(log) ||
      (log.match(/^GROVE watch stay=(True|False)\r?$/gm) ?? []).length !== 1))
    throw new Error("Missing or ambiguous shift policy");
  if (backup && (log.match(/^WATCH backup allow=(True|False)\r?$/gm) ?? []).length !== 1)
    throw new Error("Missing or ambiguous saved policy");
  checkWind(log, readFileSync(join(path, "wind.csv"), "utf8"), 240);
  if (!existsSync(join(path, "completed-lock/lock.json")) || !existsSync(join(path, "save-bucket")) ||
      /Exception:|Shader error/.test(log) || !log.includes("STAND done") ||
      !log.includes("GROVE incident captured in Save at 220 ") ||
      !/^RUNNER saved 220 pickup=\d+ tile=\d+$/m.test(log))
    throw new Error("Expected a completed delivery with a loaded checkpoint");
  const files = [join("copy", name + ".timber"), "bucket.timber", "game.log", "wind.csv", "traffic.csv", "trees.csv"];
  if (trip === "shift") files.push("deposits.csv", "aftermath.timber");
  return files.map(file => checksum(join(path, file))).join("\n");
}

export function sealBucket(path: string, name: string, trip: Trip = "bucket") {
  writeFileSync(join(path, trip + ".sha256"), inspect(path, name, trip), { flag: "wx" });
}

export function bucketSource(path: string, name: string, trip: Trip = "bucket") {
  if (readFileSync(join(path, trip + ".sha256"), "utf8") !== inspect(path, name, trip))
    throw new Error("Bucket checkpoint or control changed");
  return join(path, "bucket.timber");
}

// Only look inside the private drill directory. Source validation and
// checksums still run in bucketSource before any save is staged.
export function latestBucket(runs: string, trip: Trip = "bucket") {
  const [recent] = readdirSync(runs, { withFileTypes: true })
    .filter(entry => entry.isDirectory() && /^QA-Wildfire-[a-f0-9]{32}$/.test(entry.name))
    .map(entry => ({ name: entry.name, seal: join(runs, entry.name, trip + ".sha256") }))
    .filter(entry => existsSync(entry.seal))
    .map(({ name, seal }) => ({ name, time: statSync(seal).mtimeMs }))
    .sort((a, b) => b.time - a.time);
  if (!recent) throw new Error("First run bun scripts/qa/forest/play.ts " +
    (trip === "backup" || trip === "shift" ? "watch " + trip : "save-" + trip));
  return recent.name;
}
