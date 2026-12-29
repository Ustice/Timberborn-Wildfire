import { expect, test } from "bun:test";
import { checkContinuedFire, comparePausedFire } from "../scripts/qa/packaged/fire";

// Two cells, with the five length-prefixed planes from TimberbornOwnedMaterialCodec.
// The packaged assembly check covers the rest of the payload.
function settlement({ cell = 0x2001, tick = 39, elapsed = 0, transport = 0, neighbor = 0,
  target = 1, slot = 1, envelope = 4 } = {}) {
  const data = Buffer.alloc(156);
  for (const [index, value] of [envelope, 1, 2, 1, 1, tick].entries()) data.writeUInt32LE(value, index * 4);
  let offset = data.writeUInt32LE(2, 100);
  offset = data.writeUInt16LE(cell, offset);
  offset = data.writeUInt16LE(neighbor, offset);
  for (const [first, second] of [[transport, 0], [0, 0], [target, 2], [slot, 1]]) {
    offset = data.writeUInt32LE(2, offset);
    offset = data.writeUInt32LE(first, offset);
    offset = data.writeUInt32LE(second, offset);
  }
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
  const before = settlement({ elapsed: 192 });
  expect(comparePausedFire(before, settlement({ elapsed: 191 })).flames).toBe(1);
  for (const tick of [190, 193, 384])
    expect(() => comparePausedFire(before, settlement({ elapsed: tick }))).toThrow("native clock");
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
  expect(() => comparePausedFire(settlement({ cell: 0x10 }), settlement({ cell: 0x10 }))).toThrow("no active fire");
});

test("unchanged flame counts cannot hide lost fuel, phase or beaver state", () => {
  const phase = settlement();
  phase.Singletons.WildfireRuntime.FirePhaseTicks = 0;
  const worker = settlement();
  worker.Entities[1].Id = "replacement";
  for (const copy of [phase, worker, settlement({ cell: 0x2002 })])
    expect(() => comparePausedFire(settlement(), copy)).toThrow("state changed");
});

test("a final flash on spent material is insufficient evidence of a live fire", () => {
  expect(() => comparePausedFire(settlement({ cell: 0x2000 }), settlement({ cell: 0x2000 }))).toThrow("no active fire");
});

const continued = { cell: 0x2002, tick: 42, elapsed: 5, transport: 8 };

test("a continued fire consumes fuel, produces smoke and keeps its fractional phase", () => {
  const before = settlement({ cell: 0x2004 });
  const after = settlement(continued);
  expect(checkContinuedFire(before, after)).toEqual({ nativeTicks: 5, steps: 3, fuelDecrease: 2, smokeCells: 1 });
  expect(() => checkContinuedFire(before, before)).toThrow("native clock");
  expect(() => checkContinuedFire(before, settlement({ ...continued, elapsed: 6 }))).toThrow("native clock");
  expect(() => checkContinuedFire(before, settlement({ ...continued, cell: 0x2004 }))).toThrow("fuel");
  expect(() => checkContinuedFire(before, settlement({ ...continued, transport: 7 }))).toThrow("smoke");
  after.Singletons.WildfireRuntime.FirePhaseTicks++;
  expect(() => checkContinuedFire(before, after)).toThrow("native clock");
});

test("a distant harvest cannot prove that the original fire consumed fuel", () => {
  const before = settlement({ cell: 0x2002, neighbor: 12 });
  expect(() => checkContinuedFire(before, settlement({ ...continued, neighbor: 1 }))).toThrow("local");
});

test("loss at a replaced or unowned burning slot cannot prove consumption", () => {
  const before = settlement({ cell: 0x2004 });
  for (const identity of [{ target: 3 }, { slot: 2 }, { target: 0, slot: 0 }])
    expect(() => checkContinuedFire(before, settlement({ ...continued, ...identity }))).toThrow("local");
  const unowned = { target: 0, slot: 0 };
  expect(() => checkContinuedFire(settlement({ cell: 0x2004, ...unowned }), settlement({ ...continued, ...unowned })))
    .toThrow("local");
});

test("a growth offset still needs a longer observation of the fire", () => {
  expect(() => checkContinuedFire(settlement({ cell: 0x2004 }), settlement({ ...continued, neighbor: 3 })))
    .toThrow("total");
});

test("pending ignition extends the commands without changing the five field planes", () => {
  const before = settlement({ cell: 0x2004, envelope: 4 | 256 });
  expect(comparePausedFire(before, before).flames).toBe(1);
  expect(checkContinuedFire(before, settlement(continued)).fuelDecrease).toBe(2);
  for (const envelope of [3, 5, 257, 516]) {
    const other = settlement({ envelope });
    expect(() => comparePausedFire(other, other)).toThrow("format");
  }
});

test("all five field planes must fit and agree on cell count", () => {
  for (const change of [100, 108, 120, 132, 144, "truncate"] as const) {
    const save = settlement();
    const runtime = save.Singletons.WildfireRuntime;
    const data = Buffer.from(runtime.Snapshot.split("OWNED\t")[1], "base64");
    if (change !== "truncate") data.writeUInt32LE(1, change);
    const changed = change === "truncate" ? data.subarray(0, -1) : data;
    runtime.Snapshot = "WF\t2\nOWNED\t" + changed.toString("base64");
    expect(() => comparePausedFire(save, save)).toThrow("field");
  }
});
