import { expect, test } from "bun:test";
import { backupAudit, dispatched, freshStart, markers, twoFlags } from "../scripts/qa/forest/drill";

test("the same weather and forest are used for both worker variants", () => {
  for (const watch of [true, false]) {
    const trial = { mode: "runner", watch, film: false } as const;
    expect(freshStart(trial)).toBe(240);
    const files = markers(trial, false);
    expect(files.includes("watch")).toBe(watch);
    expect(files.filter(f => f !== "watch")).toEqual(["runner", "root-water", "trace-traffic"]);
  }
  expect(markers({ mode: "runner", watch: true, film: true }, false)).toContain("watch-film");
  expect(() => markers({ mode: "runner", watch: false, film: true }, false)).toThrow();
  expect(freshStart({ mode: "salvage" })).toBe(240);
  expect(freshStart({ mode: "burn" })).toBe(210);
  expect(freshStart({ mode: "pond", water: "isolated", film: false, crew: { start: 0 } })).toBe(0);
  expect(markers({ mode: "recover", source: "private" }, false)).toEqual(["verify-scars", "recover-log"]);
});

test("a protected tank has a single unambiguous refusal and no work", () => {
  const hold = "WATCH selected allow=False\r\nRUNNER held 44";
  const order = "WATCH selected allow=True\nRUNNER alarm 44";
  expect(dispatched(hold, true)).toBe(false);
  expect(dispatched(order, true)).toBe(true);
  expect(dispatched("RUNNER alarm 44", false)).toBe(true);
  for (const invalid of [hold.replace("44", "40"), hold + "\nRUNNER pickup 180",
    hold + "\nRUNNER alarm 44", hold + "\n" + hold, order + "\n" + hold,
    order.replace("True", "false"), "RUNNER alarm 44", "WATCH selected allow=True", ""]) {
    expect(() => dispatched(invalid, true)).toThrow();
  }
  expect(() => dispatched(hold, false)).toThrow();
  expect(() => dispatched(order, false)).toThrow();
});

test("Forest Watch can follow both flame retreats with the normal water policy", () => {
  for (const challenge of ["front", "detour"] as const) {
    const trial = { mode: "runner", watch: true, film: false, challenge } as const;
    expect(markers(trial, false)).toEqual(["runner", "root-water", "trace-traffic", challenge, "watch"]);
    expect(twoFlags(trial)).toBe(false);
    expect(() => markers({ ...trial, film: true }, false)).toThrow();
    expect(() => markers({ ...trial, resume: "QA-Wildfire-" + "a".repeat(32) }, false)).toThrow();
  }
});

test("recall and advancing flame are separate automatic fixtures", () => {
  const recall = { mode: "runner", watch: false, film: false, challenge: "recall" } as const;
  expect(markers(recall, false)).toEqual(["runner", "root-water", "trace-traffic", "recall"]);
  expect(markers({ ...recall, challenge: "front" }, false)).toEqual(["runner", "root-water", "trace-traffic", "front"]);
  expect(markers({ ...recall, challenge: "detour" }, false)).toEqual(["runner", "root-water", "trace-traffic", "detour"]);
  expect(() => markers({ ...recall, watch: true }, false)).toThrow();
  expect(() => dispatched("WATCH selected allow=False\nRUNNER held 44\nRUNNER refund 188", true)).toThrow();
});

test("the competing order starts a fresh single-flag reserve trial", () => {
  const trial = { mode: "runner", watch: true, film: false, challenge: "reserve" } as const;
  expect(twoFlags(trial)).toBe(false);
  expect(markers(trial, false)).toEqual(["runner", "root-water", "trace-traffic", "reserve", "watch"]);
  expect(() => markers({ ...trial, film: true }, false)).toThrow();
  expect(() => markers({ ...trial, resume: "QA-Wildfire-" + "a".repeat(32) }, false)).toThrow();
});

test("the storage drill keeps one worker and a fresh map", () => {
  const trial = { mode: "runner", watch: true, film: false, challenge: "outage" } as const;
  expect(twoFlags(trial)).toBe(false);
  expect(markers(trial, false)).toEqual(["runner", "root-water", "trace-traffic", "outage", "watch"]);
  const removal = { ...trial, challenge: "demolition" } as const;
  expect(markers(removal, false)).toEqual(["runner", "root-water", "trace-traffic", "demolition", "watch"]);
  expect(() => markers({ ...removal, resume: "QA-Wildfire-" + "a".repeat(32) }, false)).toThrow();
  expect(twoFlags(removal)).toBe(false);
  const delivery = { ...trial, challenge: "outage-delivery" } as const;
  expect(markers(delivery, false)).toEqual(["runner", "root-water", "trace-traffic", "outage-delivery", "watch"]);
  expect(markers({ ...trial, watch: false }, false)).not.toContain("watch");
  expect(() => markers({ ...trial, film: true }, false)).toThrow();
  expect(() => markers({ ...trial, resume: "QA-Wildfire-" + "a".repeat(32) }, false)).toThrow();
});

test("two staffed flags use the same wind and keep checkpoint trials separate", () => {
  for (const challenge of ["pair", "busy"] as const) {
    const trial = { mode: "runner", watch: false, film: false, challenge } as const;
    expect(freshStart(trial)).toBe(240);
    expect(markers(trial, false)).toEqual(["runner", "root-water", "trace-traffic", challenge]);
    expect(() => markers({ ...trial, resume: "QA-Wildfire-" + "a".repeat(32) }, false)).toThrow();
  }
});

test("the overlapping timber haul can be watched without changing the job or filming a different trial", () => {
  const trial = { mode: "runner", watch: true, film: false, challenge: "busy" } as const;
  expect(markers(trial, false)).toEqual(["runner", "root-water", "trace-traffic", "busy", "watch"]);
  expect(() => markers({ ...trial, challenge: "pair" }, false)).toThrow();
  expect(() => markers({ ...trial, film: true }, false)).toThrow();
});

test("a paused workplace uses the single flag fixture with no saved job or extra ignition", () => {
  const trial = { mode: "runner", challenge: "interrupt", watch: false, film: false } as const;
  expect(markers(trial, false)).toEqual(["runner", "root-water", "trace-traffic", "interrupt"]);
  expect(() => markers({ ...trial, resume: "QA-Wildfire-" + "a".repeat(32) }, false)).toThrow();
});

test("a backup alarm respects the settlement policy and uses the same two-flag start", () => {
  const trial = { mode: "runner", watch: true, film: false, challenge: "backup" } as const;
  expect(twoFlags(trial)).toBe(true);
  expect(twoFlags({ ...trial, challenge: "interrupt" })).toBe(false);
  expect(markers(trial, false)).toEqual(["runner", "root-water", "trace-traffic", "save-bucket", "backup", "watch"]);
  expect(() => markers({ ...trial, film: true }, false)).toThrow();
  const reopen = "RUNNER reopened 308";
  const yes = "WATCH backup allow=True";
  const no = "WATCH backup allow=False";
  expect(backupAudit(reopen, false)).toBe("--backup");
  expect(backupAudit(yes + "\r\n" + reopen, true)).toBe("--backup");
  expect(backupAudit(no, true)).toBe("--stand-down");
  expect(() => backupAudit(no, false)).toThrow();
  for (const bad of [yes, reopen, yes + "\n" + no, no + "\n" + reopen,
    yes + "\n" + reopen + "\n" + reopen, "WATCH selected allow=True"]) {
    expect(() => backupAudit(bad, true)).toThrow();
  }
});
