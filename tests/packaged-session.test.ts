import { expect, test } from "bun:test";
import { releaseManifestIdentity as manifest } from "../scripts/release-manifest";
import { checkPackageSession } from "../scripts/qa/packaged/audit";

const copy = "/ExperimentalSaves/QA-disposable/QA-disposable.timber";
const artifact = { manifest, requiredBundles: ["wildfire_compute_mac"] };
const ready = "wildfire_timberborn_runtime_initialize_completed status=ready width=128 height=128 depth=33";
const success = `Modded: true, official
- Wildfire (v${manifest.Version})
Opening file: ${copy}
wildfire_timberborn_compute_asset_loaded bundle=wildfire_compute_mac asset=fixture
${ready}
wildfire_tool_buttons_installed mode=deferred_update
Saving game to QA-disposable - package at 00:00
wildfire_timberborn_persistence_saved initialization_state=Ready preserved_original=false
Saved game in 0.3s
`;
const check = (log: string) => checkPackageSession(log, artifact, copy);

test("the player package loaded alone, initialized and saved in the intended colony", () => {
  expect(check(success.replaceAll("\n", "\r\n"))).toBe(ready);
});

test("a different installation or unrelated load cannot satisfy the trial", () => {
  expect(() => check(success.replace(manifest.Version, "0.0.1"))).toThrow("mod alone");
  expect(() => check(success.replace("Opening file:", "- Probe\nOpening file:"))).toThrow("mod alone");
  expect(() => check(success.replace(copy, "/another.timber"))).toThrow("single load");
  expect(() => check(success + "Opening file: " + copy)).toThrow("single load");
  expect(() => check(ready + "\n" + success.replace(ready, ""))).toThrow("report ready");
});

test("missing assets, tools or a late exception invalidate a ready session", () => {
  expect(() => check(success.replace("compute_mac", "compute_mac_old"))).toThrow("load wildfire_compute_mac");
  expect(() => check(success.replace("buttons_installed", "buttons_pending"))).toThrow("tools");
  expect(() => check(success + "InvalidOperationException: unloading")).toThrow("native errors");
});

test("a successful exit autosave cannot mask an incomplete or stale manual save", () => {
  const autosave = success.slice(success.indexOf("Saving game")).replace("package", "exit.autosave");
  expect(() => check(success.replace("Saved game in", "Waiting") + autosave)).toThrow("manual save");
  expect(() => check(success.replace("original=false", "original=true") + autosave)).toThrow("manual save");
});

test("New Game must start at zero, use the reserved name and never load a checkpoint", () => {
  const name = "QA-Wildfire-" + "a".repeat(32);
  const log = success.replace("Opening file: " + copy, "Starting new game at 00:00")
    .replace(ready, "wildfire_owned_runtime_initialized origin=new_world tick=0 width=256\n" + ready)
    .replace("Saving game to QA-disposable", "Initialized SettlementReference to " + name + "\nSaving game to " + name);
  const fresh = (text: string) => checkPackageSession(text, artifact, name);
  expect(fresh(log)).toBe(ready);
  expect(() => fresh(log.replace("tick=0", "tick=1"))).toThrow("fresh disposable");
  expect(() => fresh(log.replace(name, name + "1"))).toThrow("fresh disposable");
  expect(() => fresh(log + "Opening file: " + copy)).toThrow("single New Game");
});

test("continuation requires a second completed manual save after the paused save", () => {
  const later = success.slice(success.indexOf("Saving game to ")).replace(" - package at ", " - later at ");
  const verify = (log: string) => checkPackageSession(log, artifact, copy, true);
  expect(verify(success + later)).toBe(ready);
  expect(() => verify(success)).toThrow("later");
  expect(() => verify(success + later.replace("Saved game in ", "Interrupted "))).toThrow("later");
  expect(() => verify(success.replace("Saving game to ", later + "Saving game to "))).toThrow("later");
});

test("overwrites must leave completed package and later saves in order", () => {
  const paused = success.slice(success.indexOf("Saving game to "));
  const later = paused.replace(" - package at ", " - later at ");
  const incomplete = later.replace("Saved game in ", "Interrupted ");
  const verify = (log: string) => checkPackageSession(log, artifact, copy, true);
  expect(verify(success + later + later)).toBe(ready);
  expect(() => verify(success + later + incomplete)).toThrow("later");
  expect(() => verify(success + later + paused)).toThrow("later");
  expect(() => check(success + paused.replace("original=false", "original=true"))).toThrow("package");
});
