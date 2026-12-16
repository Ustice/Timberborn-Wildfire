import { expect, test } from "bun:test";
import { checkContinuedFire, comparePausedFire } from "../scripts/qa/packaged/fire";

function settlement(cell = 0x2001, tick = 39, elapsed = 0, transport = 0) {
  const data = Buffer.alloc(114);
  for (const [index, value] of [4, 1, 1, 1, 1, tick].entries()) data.writeUInt32LE(value, index * 4);
  data.writeUInt32LE(1, 100);
  data.writeUInt16LE(cell, 104);
  data.writeUInt32LE(1, 106);
  data.writeUInt32LE(transport, 110);
  return {
    Singletons: {
      DayNightCycle: { DayNumber: 1, DayProgress: elapsed / 768 },
      FactionService: { Id: "IronTeeth" },
      WildfireRuntime: { Snapshot: "WF\t2\nOWNED\t" + data.toString("base64"), FirePhaseTicks: 6_000_000 },
    },
    Entities: [
      { Template: "DistrictCenter.IronTeeth", Id: "center", Components: {} },
      { Template: "BeaverAdult", Id: "worker", Components: { "Wildfire.BorrowedReturn": { Water: 1 } } },
    ],
  };
}

test("a paused packaged reload preserves an active field regardless of native entity ordering", () => {
  const copy = settlement();
  copy.Entities.reverse();
  expect(comparePausedFire(settlement(), copy)).toEqual({ faction: "IronTeeth", population: 1, tick: 39, flames: 1 });
});

test("a paused reload permits one tick of native truncation but no elapsed play", () => {
  const before = settlement(0x2001, 39, 192);
  expect(comparePausedFire(before, settlement(0x2001, 39, 191)).flames).toBe(1);
  for (const tick of [190, 193, 384])
    expect(() => comparePausedFire(before, settlement(0x2001, 39, tick))).toThrow("native clock");
});

test("a paused reload preserves native identities even without Wildfire components", () => {
  const copy = settlement();
  copy.Entities[0].Id = "replacement";
  expect(() => comparePausedFire(settlement(), copy)).toThrow("state changed");
  copy.Entities[0].Id = "worker";
  expect(() => comparePausedFire(settlement(), copy)).toThrow("entity ID");
  copy.Entities[0].Id = "center";
  copy.Entities[1].Template = "BeaverChild";
  expect(() => comparePausedFire(settlement(), copy)).toThrow("state changed");
});

test("matching cold saves cannot prove a mid-fire reload", () => {
  expect(() => comparePausedFire(settlement(0x10), settlement(0x10))).toThrow("no active fire");
});

test("unchanged flame counts cannot hide lost fuel, phase or beaver state", () => {
  const phase = settlement();
  phase.Singletons.WildfireRuntime.FirePhaseTicks = 0;
  const worker = settlement();
  worker.Entities[1].Id = "replacement";
  for (const copy of [phase, worker, settlement(0x2002)])
    expect(() => comparePausedFire(settlement(), copy)).toThrow("state changed");
});

test("a final flash on spent material is insufficient evidence of a live fire", () => {
  expect(() => comparePausedFire(settlement(0x2000), settlement(0x2000))).toThrow("no active fire");
});

test("a continued fire consumes fuel, produces smoke and keeps its fractional phase", () => {
  const before = settlement(0x2004);
  const after = settlement(0x2002, 42, 5, 8);
  expect(checkContinuedFire(before, after)).toEqual({ nativeTicks: 5, steps: 3, fuelDecrease: 2, smokeCells: 1 });
  expect(() => checkContinuedFire(before, before)).toThrow("native clock");
  expect(() => checkContinuedFire(before, settlement(0x2002, 42, 6, 8))).toThrow("native clock");
  expect(() => checkContinuedFire(before, settlement(0x2004, 42, 5, 8))).toThrow("fuel");
  expect(() => checkContinuedFire(before, settlement(0x2002, 42, 5, 7))).toThrow("smoke");
  after.Singletons.WildfireRuntime.FirePhaseTicks++;
  expect(() => checkContinuedFire(before, after)).toThrow("native clock");
});

test("a distant harvest cannot prove that the original fire consumed fuel", () => {
  function pair(tick: number, elapsed: number, distant: number) {
    const save = settlement(0x2004, tick, elapsed);
    const runtime = save.Singletons.WildfireRuntime;
    const data = Buffer.alloc(120);
    Buffer.from(runtime.Snapshot.split("OWNED\t")[1], "base64").copy(data, 0, 0, 106);
    data.writeUInt32LE(2, 8);
    data.writeUInt32LE(2, 100);
    data.writeUInt16LE(distant, 106);
    data.writeUInt32LE(2, 108);
    data.writeUInt32LE(8, 112);
    runtime.Snapshot = "WF\t2\nOWNED\t" + data.toString("base64");
    return save;
  }
  expect(() => checkContinuedFire(pair(39, 0, 12), pair(42, 5, 1))).toThrow("local");
});
