import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { checkCrew, checkWind, windOffset } from "./crew";
import { checksum } from "./session";

// This receipt detects edits or swapped files between local trials. Only
// a completed drill may produce one, after restoring the normal mod.
function verify(path: string, name: string) {
  const read = (file: string) => readFileSync(join(path, file), "utf8");
  const log = read("game.log");
  const start = windOffset(read("weather-start"));
  if (!existsSync(join(path, "plan-pond")) || !existsSync(join(path, "completed-lock/lock.json")) ||
    !log.includes("GROVE crew finished on dry ground") || !log.includes("GROVE incident captured in Save at 3200 ") ||
    !log.includes("STAND done") || !log.includes("GROVE starting forest drill") ||
    existsSync(join(path, "aftermath.timber")) || /Exception:|Shader error/.test(log))
    throw new Error("Expected an active crew archive with a finished order and dry pond");
  checkCrew(log, read("crew.csv"), true);
  checkWind(log, read("wind.csv"), start);
  const files = [join("copy", name + ".timber"), "incident.timber", "game.log", "wind.csv", "crew.csv", "weather-start"];
  return { start, receipt: files.map(file => checksum(join(path, file))).join("\n") };
}

export function sealCrew(path: string, name: string) {
  const { receipt } = verify(path, name);
  writeFileSync(join(path, "dry-crew.sha256"), receipt, { flag: "wx" });
}

export function dryCrewSource(path: string, name: string, wind: string) {
  const { start, receipt } = verify(path, name);
  if (readFileSync(join(path, "dry-crew.sha256"), "utf8") !== receipt || checksum(join(path, "wind.csv")) !== checksum(wind))
    throw new Error("Crew drill files changed since the original trial");
  return start;
}

export function checkContinuation(log: string, recording: string, start: number, active: boolean) {
  checkWind(log, recording, start, true);
  if (!log.includes("GROVE incident resumed at 3200") || !log.includes("GROVE exported at 6400") ||
    /^GROVE (tank|selected|pond delivery|irrigation) /m.test(log))
    throw new Error("Unexpected order or time range during dry continuation");
  const rows = log.split(/\r?\n/).filter(line => line.startsWith("STAND data "));
  if (rows.length !== 800) throw new Error("Incomplete dry continuation");
  for (const [i, line] of rows.entries()) {
    const fields = line.split(" ");
    const fires = Number(fields[5]);
    if (fields[3] !== String(3204 + 4*i) || Number(fields[4]) !== 0 ||
      !Number.isInteger(fires) || fires < 0 || (i === 799 && (fires > 0) !== active))
      throw new Error("Unexpected dry continuation sample at " + i);
  }
}
