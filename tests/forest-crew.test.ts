import { expect, test } from "bun:test";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { checkCrew } from "../scripts/qa/forest/crew";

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
