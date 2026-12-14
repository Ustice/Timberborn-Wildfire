import { afterEach, expect, test } from "bun:test";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { isolateRecorder } from "../scripts/qa/baseline/isolate";

const dirs: string[] = [];
function setup(failAt = 0) {
  const folder = mkdtempSync(join(tmpdir(), "frame-test-"));
  dirs.push(folder);
  const flags = new Map<string, string>();
  let writes = 0;
  function prefs(key: string, value?: string) {
    if (!flags.has(key)) flags.set(key, key.endsWith(".Hats") ? "0" : "1");
    if (value !== undefined) {
      if (++writes === failAt) throw new Error("Write failed");
      flags.set(key, value);
    }
    return flags.get(key)!;
  }
  const original = () => JSON.parse(readFileSync(join(folder, "optional-mods.json"), "utf8"));
  return { folder, flags, original, prefs };
}

afterEach(() => {
  for (const dir of dirs.splice(0)) rmSync(dir, { recursive: true });
});

test("recorder isolates and restores the initial mix of enabled and disabled mods", () => {
  const { folder, flags, original, prefs } = setup();
  const restore = isolateRecorder(folder, prefs);
  expect([...flags.values()]).toEqual(["0", "0", "0"]);
  restore();
  expect(Object.fromEntries(flags)).toEqual(original());
  expect([...flags.values()]).toEqual(["0", "1", "1"]);
});

test("setup failure rolls back previous changes", () => {
  const { folder, flags, original, prefs } = setup(2);
  expect(() => isolateRecorder(folder, prefs)).toThrow("Write failed");
  expect(Object.fromEntries(flags)).toEqual(original());
});

test("restore attempts each remaining flag even if a write failed", () => {
  const { folder, flags, original, prefs } = setup(3);
  const restore = isolateRecorder(folder, prefs);
  expect(restore).toThrow(AggregateError);
  expect([...flags.values()]).toEqual(["0", "0", "1"]);
  restore();
  expect(Object.fromEntries(flags)).toEqual(original());
});
