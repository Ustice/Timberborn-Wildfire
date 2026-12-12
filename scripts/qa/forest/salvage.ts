import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { checksum } from "./session";
import { checkWind } from "./crew";

// Only accept a completed one-tree burn from the isolated pond fixture.
function inspect(path: string, name: string) {
  const log = readFileSync(join(path, "game.log"), "utf8");
  checkWind(log, readFileSync(join(path, "wind.csv"), "utf8"), 240);
  const lines = log.split(/\r?\n/);
  if (!existsSync(join(path, "completed-lock/lock.json")) ||
      !existsSync(join(path, "irrigation")) || !lines.includes("STAND done") ||
      !lines.includes("GROVE starting forest drill") || !lines.includes("GROVE exported at 3200") ||
      !/^GROVE death [1-9]\d* 110 1$/.test(lines.filter(line => line.startsWith("GROVE death ")).join()) ||
      lines.filter(line => line.startsWith("GROVE standing ")).join() !== "GROVE standing 110 logs=1 events=0 loose=0" ||
      /Exception:|Shader error/.test(log)) throw new Error("Expected one standing burned pine");
  return [join("copy", name + ".timber"), "aftermath.timber", "game.log", "wind.csv"]
    .map(file => checksum(join(path, file))).join("\n");
}

export function sealSalvage(path: string, name: string) {
  writeFileSync(join(path, "salvage.sha256"), inspect(path, name), { flag: "wx" });
}

export function salvageSource(path: string, name: string) {
  if (readFileSync(join(path, "salvage.sha256"), "utf8") !== inspect(path, name))
    throw new Error("Standing salvage source changed");
  return join(path, "aftermath.timber");
}
