import { mkdirSync, readdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";

// Documents can recreate nested folders in the plain or numbered tree.
// Give the recorder the same directory structure, without any content.
export function stageRecorderDirectories(source: string, target: string) {
  for (const entry of readdirSync(source, { withFileTypes: true })) {
    if (!entry.isDirectory()) continue;
    const directory = join(target, entry.name);
    mkdirSync(directory);
    stageRecorderDirectories(join(source, entry.name), directory);
  }
}

const keys = [
  "ModEnabled.Steam Workshop.3482868732.Hats",
  "ModEnabled.Steam Workshop.3541010933.CameraBookmarks",
  "ModEnabled.Local.WildfireAssetPreview.JasonKleinberg.Wildfire.AssetPreview",
] as const;

type ModKey = typeof keys[number];
type Flag = "0" | "1";

function defaults(key: ModKey, value?: Flag) {
  const result = Bun.spawnSync(["/usr/bin/defaults", value === undefined ? "read" : "write",
    "com.mechanistry.timberborn", key, ...(value === undefined ? [] : ["-int", value])]);
  if (!result.success) throw new Error("Cannot access " + key);
  return result.stdout.toString().trim();
}

// Called under the launcher lock, only when Timberborn is closed.
export function isolateRecorder(folder: string, pref = defaults) {
  const original = keys.map(key => {
    const value = pref(key);
    if (value !== "0" && value !== "1") throw new Error("Unexpected mod setting for " + key);
    return [key, value] as const;
  });
  writeFileSync(join(folder, "optional-mods.json"), JSON.stringify(Object.fromEntries(original)), { flag: "wx" });

  function set(key: ModKey, value: Flag) {
    if (pref(key) !== value) pref(key, value);
    if (pref(key) !== value) throw new Error("Could not verify " + key);
  }
  function restore() {
    const failures = [];
    for (const [key, value] of original) {
      try { set(key, value); }
      catch (error) { failures.push(error); }
    }
    if (failures.length) throw new AggregateError(failures, "Failed to restore optional mod flags");
  }
  try {
    for (const key of keys) set(key, "0");
    return restore;
  } catch (error) {
    restore();
    throw error;
  }
}
