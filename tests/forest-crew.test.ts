import { expect, test } from "bun:test";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { checkCrew } from "../scripts/qa/forest/crew";

const routes = readFileSync(join(import.meta.dir, "../scripts/qa/field/crew.csv"), "utf8");

function sample(pass = false, blocked = false, limit = 2) {
  const lines = [`GROVE selected crew route=${pass ? "pass" : "run"} units=${limit} delay=0 floor=160`];
  for (let t = 1; t <= 800; t++) {
    lines.push(`STAND data False ${4*t} 0 ${t === 11 || (blocked && t === 800) ? 1 : 0} 0 0 0`);
    if (limit && t === 27) lines.push("GROVE tank stock=177 free=161 floor=160 after=176 volume=0.2",
      "GROVE pond delivery tick=27 delivered=1 denied=False");
    if (limit && t === (pass ? 37 : 28)) lines.push(blocked
      ? "GROVE tank stock=176 free=160 floor=160 after=176 volume=0"
      : "GROVE tank stock=176 free=164 floor=160 after=175 volume=0.2",
    `GROVE pond delivery tick=${t} delivered=${blocked ? "1 denied=True" : "2 denied=False"}`);
  }
  return lines.join("\n");
}

test("crew delivery accounts for independent tank traffic, reservation refusal and no dispatch", () => {
  expect(checkCrew(sample(), routes, false).delivered).toBe(2);
  expect(checkCrew(sample(true, true), routes, true)).toMatchObject({ delivered: 1, denied: true, burning: 1 });
  expect(checkCrew(sample(false, false, 0), routes, false).delivered).toBe(0);
});

test("crew result rejects premature, unpaid, repeated, missing or incorrectly archived water", () => {
  for (const bad of [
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
