import { tmpdir } from "node:os";
import { checkContinuation, dryCrewSource, sealCrew } from "../scripts/qa/forest/continue-crew";
import { expect, test } from "bun:test";
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { checkCrew, checkWind, windOffset } from "../scripts/qa/forest/crew";

const routes = readFileSync(join(import.meta.dir, "../scripts/qa/field/crew.csv"), "utf8");

function sample(pass = false, blocked = false, limit = 2) {
  const lines = [`GROVE selected crew route=${pass ? "pass" : "run"} units=${limit} delay=0 floor=160 outlet=0`];
  for (let t = 1; t <= 800; t++) {
    lines.push(`STAND data False ${4*t} 0 ${t === 11 || (blocked && t === 800) ? 1 : 0} 0 0 0`);
    if (limit && t === 27) lines.push("GROVE tank stock=177 free=161 floor=160 after=176 volume=0.2",
      "GROVE pond delivery tick=27 delivered=1 denied=False tile=299");
    if (limit && t === (pass ? 37 : 28)) lines.push(blocked
      ? "GROVE tank stock=176 free=160 floor=160 after=176 volume=0"
      : "GROVE tank stock=176 free=164 floor=160 after=175 volume=0.2",
    `GROVE pond delivery tick=${t} delivered=${blocked ? "1 denied=True" : "2 denied=False"} tile=299`);
  }
  return lines.join("\n");
}

test("crew delivery accounts for independent tank traffic, reservation refusal and no dispatch", () => {
  expect(checkCrew(sample(), routes, false).delivered).toBe(2);
  expect(checkCrew(sample(true, true), routes, true)).toMatchObject({ delivered: 1, denied: true, burning: 1 });
  expect(checkCrew(sample(false, false, 0), routes, false).delivered).toBe(0);
});

test("every receipt targets the outlet selected at dispatch", () => {
  const direct = sample().replace("outlet=0", "outlet=spark").replaceAll("tile=299", "tile=110");
  expect(checkCrew(direct, routes, false).outlet).toBe("spark");
  expect(() => checkCrew(direct.replace("tile=110", "tile=299"), routes, false)).toThrow();
  for (const [outlet, tile] of [299, 300, 301, 331, 332, 333].entries()) {
    const log = sample().replace("outlet=0", `outlet=${outlet}`).replaceAll("tile=299", `tile=${tile}`);
    expect(checkCrew(log, routes, false).outlet).toBe(outlet);
  }
});

test("crew result rejects premature, unpaid, repeated, missing or incorrectly archived water", () => {
  for (const bad of [
    sample().replace("outlet=0", "outlet=6"),
    sample().replace("outlet=0", "outlet=1"),
    sample().replace("tile=299", "tile=300"),
    sample().replace("route=run", "route=pass"),
    sample().replace("free=161", "free=160"),
    sample().replace("after=176", "after=177"),
    sample().replace("volume=0.2", "volume=0"),
    sample().replace(/GROVE pond delivery .+/, "$&\n$&"),
    sample().replace(/GROVE pond delivery .+/, ""),
    sample().replace("STAND data False 3200", "STAND data False 3196"),
    sample(true, true),
  ]) expect(() => checkCrew(bad, routes, false)).toThrow();
});

test("wind windows preserve all 800 observed vectors and their tick boundaries", () => {
  const file = readFileSync(join(import.meta.dir, "../docs/research/grove/wind.csv"), "utf8");
  const samples = file.trim().split("\n").slice(1);
  expect(windOffset()).toBe(240);
  for (let offset = 0; offset <= 400; offset += 50) {
    const log = samples.slice(offset, offset + 800).map((row, t) =>
      "GROVE wind " + 4*t + " " + row.split(",").slice(1, 6).join(" ")).join("\n");
    checkWind(log, file, offset * .6);
    expect(() => checkWind(log, file, offset === 400 ? 210 : 240)).toThrow();
    expect(() => checkWind(log.replace("wind 20 ", "wind 16 "), file, offset * .6)).toThrow();
    expect(() => checkWind(log.replace(/^GROVE wind 0 [^ ]+/, "GROVE wind 0 NaN"), file, offset * .6)).toThrow();
    expect(() => checkWind(log.slice(log.indexOf("\n")), file, offset * .6)).toThrow();
  }
  for (const value of ["-1", "1", "270", "", "30.0", " 0"])
    expect(() => windOffset(value)).toThrow();
});

const windFile = join(import.meta.dir, "../docs/research/grove/wind.csv");
const wind = readFileSync(windFile, "utf8");
function recordedWind(resume: boolean) {
  const rows = wind.trim().split("\n").slice(401);
  return rows.map((row, t) =>
    "GROVE wind " + ((resume ? 3200 : 0) + 4*t) + " " +
      (resume ? rows[799] : row).split(",").slice(1, 6).join(" ")).join("\n");
}

test("only an unmodified active crew trial with a completed order can be followed", () => {
  const path = mkdtempSync(join(tmpdir(), "dry-crew-"));
  const name = "QA-Wildfire-" + "f".repeat(32);
  const write = (key: string, text = "") => writeFileSync(join(path, key), text);
  try {
    mkdirSync(join(path, "completed-lock"));
    mkdirSync(join(path, "copy"));
    write("copy/" + name + ".timber", "isolated forest");
    write("completed-lock/lock.json");
    write("plan-pond");
    write("incident.timber", "active");
    write("weather-start", "240");
    write("wind.csv", wind);
    write("crew.csv", routes);
    const log = ["GROVE starting forest drill", sample(true, true), recordedWind(false),
      "GROVE incident captured in Save at 3200 ms=5.000", "STAND done"].join("\n");
    write("game.log", log);
    expect(() => sealCrew(path, name)).toThrow();
    write("game.log", log + "\nGROVE crew finished on dry ground");
    expect(() => dryCrewSource(path, name, windFile)).toThrow();
    sealCrew(path, name);
    expect(dryCrewSource(path, name, windFile)).toBe(240);
    expect(() => sealCrew(path, name)).toThrow();
    expect(() => dryCrewSource(path, name, join(path, "crew.csv"))).toThrow();
    write("incident.timber", "other");
    expect(() => dryCrewSource(path, name, windFile)).toThrow();
    write("incident.timber", "active");
    write("copy/" + name + ".timber", "other");
    expect(() => dryCrewSource(path, name, windFile)).toThrow();
  } finally {
    rmSync(path, { recursive: true, force: true });
  }
});

test("continuation uses only the final sample and never spends water again", () => {
  const rows = Array.from({length: 800}, (_, t) => "STAND data False " + (3204 + 4*t) + " 0.000000 0 0 0 0");
  const log = ["GROVE incident resumed at 3200", recordedWind(true), ...rows, "GROVE exported at 6400"].join("\n");
  checkContinuation(log, wind, 240, false);
  for (const bad of [
    log.replace("data False 3204", "data False 3200"),
    log.replace("data False 3204 0.000000", "data False 3204 0.2"),
    log.replace("wind 3216", "wind 3212"),
    log.replace(/wind 3216 [^ ]+/, "wind 3216 1"),
    log + "\nGROVE tank stock=150",
    log + "\nGROVE pond delivery tick=802",
    log.replace("GROVE exported at 6400", ""),
  ]) expect(() => checkContinuation(bad, wind, 240, false)).toThrow();
  expect(() => checkContinuation(log, wind, 240, true)).toThrow();
});
