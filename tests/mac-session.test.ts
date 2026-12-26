import { expect, test } from "bun:test";
import { requireLaunchSpace, trackTimberborn, waitForTimberbornExit } from "../scripts/qa/forest/mac-session";

test("Mac QA defers at low available space even if the volume reports more free blocks", () => {
  const bsize = 4096;
  const reserve = 16 * 1024 ** 3 / bsize;
  const volume = { bsize, bfree: reserve * 2, bavail: 2702 * 1024 ** 2 / bsize };
  expect(() => requireLaunchSpace(volume)).toThrow("2702 MiB");
  expect(() => requireLaunchSpace({ bsize, bavail: reserve - 1 })).toThrow("16 GiB");
  requireLaunchSpace({ bsize, bavail: reserve });
  requireLaunchSpace({ bsize: 512, bavail: reserve * 8 });
});

test("unusable free space readings cannot clear a Mac QA launch", () => {
  for (const bavail of [0, -1, NaN, Infinity, 2 ** 28 + 0.5])
    expect(() => requireLaunchSpace({ bsize: 4096, bavail })).toThrow();
  expect(() => requireLaunchSpace({ bsize: 0, bavail: 2 ** 40 })).toThrow();
});

test("a live game needs no repeated process scans, and a restart keeps the wait active", async () => {
  const discoveries = [31, 42, undefined];
  const alive = new Set([31, 42]);
  const game = trackTimberborn(app => {
    expect(app).toBe("Timberborn");
    return discoveries.shift();
  }, pid => alive.has(pid));
  expect(game()).toBe(true);
  let polls = 0;
  await waitForTimberbornExit(game, async () => {
    if (++polls === 3) alive.delete(31);
    if (polls === 5) alive.delete(42);
    if (polls > 5) throw new Error("Unexpected poll");
  });
  expect(polls).toBe(5);
  expect(discoveries).toEqual([]);
});

test("losing the original game process still needs a fresh successful lookup", () => {
  let scans = 0;
  const game = trackTimberborn(() => {
    if (++scans === 2) throw new Error("Process list unavailable");
    return scans === 1 ? 31 : undefined;
  }, () => false);
  expect(game()).toBe(true);
  expect(game).toThrow("Process list unavailable");
  expect(game()).toBe(false);
});

test("a failed process query during a trial cannot count as game exit", async () => {
  let polls = 0;
  let waits = 0;
  await waitForTimberbornExit(() => {
    polls++;
    if (polls === 2) throw new Error("Transient query failure");
    return polls < 4;
  }, async () => { waits++; });
  expect(polls).toBe(4);
  expect(waits).toBe(3);
});

test("the exit wait survives two timeouts and resets its retry budget on a live reading", async () => {
  const readings = [true, null, null, true, null, false];
  let waits = 0;
  await waitForTimberbornExit(() => {
    const value = readings.shift();
    if (value === null) throw new Error("pgrep SIGKILL");
    if (value === undefined) throw new Error("Polled past exit");
    return value;
  }, async () => { waits++; });
  expect(readings).toEqual([]);
  expect(waits).toBe(5);
});

test("persistent process query failure stops the exit wait without approving restoration", async () => {
  let polls = 0;
  const result = waitForTimberbornExit(() => {
    polls++;
    throw new Error("No process reading " + polls);
  }, async () => {});
  await expect(result).rejects.toThrow("No process reading 3");
  expect(polls).toBe(3);
});
