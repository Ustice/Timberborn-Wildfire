import { existsSync, readFileSync, readdirSync, statSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { checksum } from "./session";
import { checkWind } from "./crew";

function inspect(path: string, name: string) {
  const log = readFileSync(join(path, "game.log"), "utf8");
  checkWind(log, readFileSync(join(path, "wind.csv"), "utf8"), 240);
  if (!existsSync(join(path, "completed-lock/lock.json")) || !existsSync(join(path, "save-bucket")) ||
      /Exception:|Shader error/.test(log) || !log.includes("STAND done") ||
      !log.includes("GROVE incident captured in Save at 220 ") ||
      !/^RUNNER saved 220 pickup=\d+ tile=\d+$/m.test(log))
    throw new Error("Expected a completed delivery with a loaded checkpoint");
  return [join("copy", name + ".timber"), "bucket.timber", "game.log", "wind.csv", "traffic.csv", "trees.csv"]
    .map(file => checksum(join(path, file))).join("\n");
}

export function sealBucket(path: string, name: string) {
  writeFileSync(join(path, "bucket.sha256"), inspect(path, name), { flag: "wx" });
}

export function bucketSource(path: string, name: string) {
  if (readFileSync(join(path, "bucket.sha256"), "utf8") !== inspect(path, name))
    throw new Error("Bucket checkpoint or control changed");
  return join(path, "bucket.timber");
}

// Only look inside the private drill directory. Source validation and
// checksums still run in bucketSource before any save is staged.
export function latestBucket(runs: string) {
  const [recent] = readdirSync(runs, { withFileTypes: true })
    .filter(entry => entry.isDirectory() && /^QA-Wildfire-[a-f0-9]{32}$/.test(entry.name))
    .map(entry => ({ name: entry.name, seal: join(runs, entry.name, "bucket.sha256") }))
    .filter(entry => existsSync(entry.seal))
    .map(({ name, seal }) => ({ name, time: statSync(seal).mtimeMs }))
    .sort((a, b) => b.time - a.time);
  if (!recent) throw new Error("First run bun scripts/qa/forest/play.ts save-bucket");
  return recent.name;
}
