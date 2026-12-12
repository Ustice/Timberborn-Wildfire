import { expect, test } from "bun:test";
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { bucketSource, latestBucket, sealBucket } from "../scripts/qa/forest/bucket";
import { markers, twoFlags } from "../scripts/qa/forest/drill";

const base = { mode: "runner", film: false, watch: false } as const;
const resume = "QA-Wildfire-" + "a".repeat(32);

test("a loaded continuation takes exactly one approved source", () => {
  expect(markers({ ...base, resume }, false)).toEqual(["runner", "root-water", "trace-traffic", "resume-bucket"]);
  expect(markers({ ...base, challenge: "save-bucket" }, false)).toContain("save-bucket");
  for (const bad of ["", "../" + resume, "archive", resume + "/copy"]) {
    expect(() => markers({ ...base, resume: bad }, false)).toThrow();
  }
  expect(markers({ ...base, resume, watch: true }, false)).toContain("watch");
  expect(() => markers({ ...base, resume, watch: true, film: true }, false)).toThrow();
  expect(() => markers({ ...base, resume, challenge: "front" }, false)).toThrow();
});

test("a checkpoint requires its recorded control and restored installation", () => {
  const dir = mkdtempSync(join(tmpdir(), "wildfire-checkpoint-"));
  const put = (name: string, text = "") => writeFileSync(join(dir, name), text);
  try {
    const wind = readFileSync(join(import.meta.dir, "../docs/research/grove/wind.csv"), "utf8");
    const log = [
      ...wind.trim().split("\n").slice(401).map((line, i) =>
        "GROVE wind " + i*4 + " " + line.split(",").slice(1, 6).join(" ")),
      "RUNNER saved 220 pickup=172 tile=142", "GROVE incident captured in Save at 220 ms=10", "STAND done",
    ].join("\n");
    mkdirSync(join(dir, "completed-lock"));
    mkdirSync(join(dir, "copy"));
    put("wind.csv", wind);
    put("save-bucket");
    const files = ["copy/" + resume + ".timber", "bucket.timber", "traffic.csv", "trees.csv"];
    for (const name of files) put(name, "recorded");
    put("game.log", log);
    expect(() => sealBucket(dir, resume)).toThrow();
    put("completed-lock/lock.json");
    for (const bad of [log.replace("saved 220", "saved 240"), log.replace("STAND done", ""), log + "\nException:"]) {
      put("game.log", bad);
      expect(() => sealBucket(dir, resume)).toThrow();
    }
    put("game.log", log);
    expect(() => sealBucket(dir, resume, "return")).toThrow();
    sealBucket(dir, resume);
    expect(bucketSource(dir, resume)).toBe(join(dir, "bucket.timber"));
    for (const name of files) {
      put(name, "different");
      expect(() => bucketSource(dir, resume)).toThrow();
      put(name, "recorded");
    }
    put("interrupt");
    expect(() => bucketSource(dir, resume)).toThrow();
    expect(() => sealBucket(dir, resume, "return")).toThrow();
    put("game.log", log + "\nRUNNER detached 220 loaded=True");
    sealBucket(dir, resume, "return");
    expect(bucketSource(dir, resume, "return")).toBe(join(dir, "bucket.timber"));
    put("backup");
    expect(() => sealBucket(dir, resume, "backup")).toThrow();
    rmSync(join(dir, "interrupt"));
    expect(() => sealBucket(dir, resume, "backup")).toThrow();
    const control = log + "\nRUNNER detached 220 loaded=True\nWATCH backup allow=False";
    put("game.log", control);
    sealBucket(dir, resume, "backup");
    expect(bucketSource(dir, resume, "backup")).toBe(join(dir, "bucket.timber"));
    expect(() => bucketSource(dir, resume, "return")).toThrow();
    put("game.log", control.replace("allow=False", "allow=True"));
    expect(() => bucketSource(dir, resume, "backup")).toThrow();
    expect(() => bucketSource(dir, resume)).toThrow();
    put("shift");
    put("deposits.csv", "ash");
    put("aftermath.timber", "verified");
    expect(() => sealBucket(dir, resume, "shift")).toThrow();
    const shift = control.replace("allow=False", "allow=True") + "\nGROVE watch stay=False";
    put("game.log", shift + "\nGROVE shift v2\nGROVE watch stay=True");
    expect(() => sealBucket(dir, resume, "shift")).toThrow();
    put("game.log", shift);
    expect(() => sealBucket(dir, resume, "shift")).toThrow();
    put("game.log", shift + "\nGROVE shift v2");
    sealBucket(dir, resume, "shift");
    expect(bucketSource(dir, resume, "shift")).toBe(join(dir, "bucket.timber"));
    expect(() => bucketSource(dir, resume, "backup")).toThrow();
    put("deposits.csv", "changed");
    expect(() => bucketSource(dir, resume, "shift")).toThrow();
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test("resume only selects sealed test copies", () => {
  const root = mkdtempSync(join(tmpdir(), "wildfire-resume-"));
  try {
    mkdirSync(join(root, "unrelated"));
    writeFileSync(join(root, "unrelated", "bucket.sha256"), "unrelated");
    mkdirSync(join(root, resume));
    expect(() => latestBucket(root)).toThrow();
    writeFileSync(join(root, resume, "return.sha256"), "return only");
    expect(() => latestBucket(root)).toThrow();
    writeFileSync(join(root, resume, "bucket.sha256"), "sealed");
    expect(latestBucket(root)).toBe(resume);
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});

test("a return after dismissal restores the interruption without another outbound order", () => {
  const trial = { ...base, challenge: "save-return" } as const;
  expect(markers(trial, false)).toEqual(["runner","root-water","trace-traffic","save-bucket","interrupt"]);
  expect(markers({ ...trial, resume }, false)).toEqual(["runner","root-water","trace-traffic","resume-bucket","interrupt"]);
  expect(() => markers({ ...trial, resume, watch: true }, false)).toThrow();
  expect(() => markers({ ...trial, resume: "../" + resume }, false)).toThrow();
});

test("restarting a two-flag backup never restages the original alarm", () => {
  const trial = { ...base, watch: true, challenge: "backup", resume } as const;
  expect(() => markers({ ...trial, watch: false }, false)).toThrow();
  expect(markers(trial, false)).toEqual(["runner","root-water","trace-traffic","resume-bucket","backup","watch"]);
  expect(() => markers({ ...trial, resume: "../" + resume }, false)).toThrow();
  expect(() => markers({ ...trial, film: true }, false)).toThrow();
});

test("a full shift uses two flags and carries a separate policy across the restart", () => {
  const trial = { ...base, watch: true, challenge: "shift" } as const;
  expect(twoFlags(trial)).toBe(true);
  expect(markers(trial, false)).toEqual(["runner","root-water","trace-traffic","save-bucket","backup","shift","watch"]);
  expect(markers({ ...trial, resume }, false)).toEqual(["runner","root-water","trace-traffic","resume-bucket","backup","shift","watch"]);
  expect(() => markers({ ...trial, watch: false }, false)).toThrow();
  expect(() => markers({ ...trial, film: true }, false)).toThrow();
});
