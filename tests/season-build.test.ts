import { expect, test } from "bun:test";
import { mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { coolingArgs } from "../scripts/qa/season/cooling";
import { needsWardenBundle, recoveryBuild } from "../scripts/qa/season/recovery-build";

const kit = { WILDFIRE_QA_PACKAGE: "player", WILDFIRE_GROVE_SHADER_SHA256: "new" };

test("player observers can compare a new bundle without changing a continuation's shader", () => {
  for (const [scenario, start, restart] of [
    ["collect-ash", "pair", "pair-outbound"],
    ["collect-ash", "ordinary-before", "ordinary-return"],
    ["collect-ash", "survey", "survey-return"],
    ["tank", "start", "resume"],
    ["thorns", "clear", "resume"],
    ["heat-sensor", "fresh", "resume"],
    ["warden-shift", "closure-before", "resume"],
  ]) {
    expect(recoveryBuild("", scenario, start, kit)).toEqual({ build: "player", allowPin: true });
    expect(recoveryBuild("", scenario, restart, kit)).toEqual({ build: "player", allowPin: false });
  }
  expect(needsWardenBundle("closure-before")).toBe(true);
  expect(needsWardenBundle("resume")).toBe(false);
});

test("the shader and the source of the observer build are separate decisions", () => {
  expect(recoveryBuild("", "crop", "plots", {})).toEqual({ build: "local", allowPin: true });
  expect(recoveryBuild("", "crop", "plots", kit)).toEqual({ build: "player", allowPin: true });
  expect(recoveryBuild("", "warehouse", "flow", kit)).toEqual({ build: "player", allowPin: false });
  expect(recoveryBuild("", "mist", "shift", {})).toEqual({ build: "player", allowPin: true });
  expect(recoveryBuild("", "demolition", "core", kit)).toEqual({ build: "local", allowPin: false });
});

test("a paid soap trip follows its parent even when a player package is available", () => {
  const folder = mkdtempSync(join(tmpdir(), "wildfire-soap-"));
  try {
    for (const origin of ["chain", "supply", "batch", "mill"]) {
      writeFileSync(join(folder, "soap"), origin);
      expect(recoveryBuild(folder, "soap", "paid", kit))
        .toEqual({ build: origin === "chain" || origin === "supply" ? "player" : "local", allowPin: false });
    }
  } finally {
    rmSync(folder, { recursive: true });
  }
});

test("opening the spark panel with a player kit requires an explicit compute pin", () => {
  const panel = { WILDFIRE_QA_PACKAGE: "player", WILDFIRE_SPARK_WATCH: "1" };
  expect(() => recoveryBuild("", "factory", "hold", panel)).toThrow("Pin the player compute bundle");
  expect(recoveryBuild("", "factory", "hold", { ...panel, ...kit }).build).toBe("player");
  expect(recoveryBuild("", "factory", "hold", kit).build).toBe("local");
});

test("Waterfalls can pin a newer kit independently of the matched station setup", () => {
  const save = "QA-Wildfire-" + "a".repeat(32);
  const kit = "QA-Wildfire-" + "b".repeat(32);
  expect(coolingArgs([save, "it-spread", "active-gap"]).post).toBe("active-gap");
  expect(coolingArgs([save, "it-spread", "active-watch"]).post).toBe("active-watch");
  expect(coolingArgs([save, "it-spread", "--upgrade", kit, "paused-watch"]).post).toBe("paused-watch");
  expect(coolingArgs([save, "it", "--upgrade", kit]).post).toBeUndefined();
  expect(coolingArgs([save, "it-spread", "--upgrade", kit, "paused"]))
    .toMatchObject({ reference: kit, post: "paused" });
  for (const args of [
    ["it-spread", "--upgrade"], ["it-spread", "--upgrade", "other", "active"],
    ["it", "--upgrade", kit, "paused"], ["ft", "--upgrade", kit],
    ["it-spread", "active-watch-gap"], ["it", "paused-watch"],
    ["it-spread", "active", "paused"], ["it-spread", "--upgrade", kit, "unknown"],
  ]) expect(() => coolingArgs([save, ...args])).toThrow();
});
