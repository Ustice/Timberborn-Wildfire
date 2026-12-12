import { expect, test } from "bun:test";
import { tmpdir } from "node:os";
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { salvageSource, sealSalvage } from "../scripts/qa/forest/salvage";

const wind = readFileSync(join(import.meta.dir, "../docs/research/grove/wind.csv"), "utf8");
const log = [
  "GROVE starting forest drill",
  ...wind.trim().split("\n").slice(401).map((line, i) => "GROVE wind " + i * 4 + " " + line.split(",").slice(1, 6).join(" ")),
  "GROVE death 712 110 1", "GROVE standing 110 logs=1 events=0 loose=0",
  "GROVE exported at 3200", "STAND done",
].join("\n");

test("a harvest can only reload the verified single-loss archive from a restored trial", () => {
  const dir = mkdtempSync(join(tmpdir(), "wildfire-recovery-"));
  const put = (file: string, data = "") => writeFileSync(join(dir, file), data);
  try {
    mkdirSync(join(dir, "completed-lock"));
    mkdirSync(join(dir, "copy"));
    put("copy/burn.timber", "start");
    put("aftermath.timber", "end");
    put("wind.csv", wind);
    put("irrigation");
    put("game.log", log);
    const seal = () => sealSalvage(dir, "burn");
    expect(seal).toThrow();
    put("completed-lock/lock.json");
    for (const invalid of [log.replace("logs=1", "logs=2"), log.replace("events=0", "events=1"),
      log.replace("110 1", "111 1"), log + "\nGROVE death 800 111 2", log.replace("STAND done", "")]) {
      put("game.log", invalid);
      expect(seal).toThrow();
    }
    put("game.log", log);
    seal();
    expect(salvageSource(dir, "burn")).toBe(join(dir, "aftermath.timber"));
    put("aftermath.timber", "different");
    expect(() => salvageSource(dir, "burn")).toThrow();
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
