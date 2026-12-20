import { expect, test } from "bun:test";
import { hasSteamApp } from "../scripts/qa/forest/mac-session";
import { checkRecorderStartup, checkStartup, installedBuild } from "../scripts/qa/forest/steam";

const stable = `"AppState"
{
  "appid" "1062090"
  "StateFlags" "4"
  "buildid" "11"
  "UpdateResult" "0"
  "InstalledDepots" {
    "1062092" {
      "manifest" "9999999999999999999"
    }
  }
  "UserConfig" {}
  "MountedConfig" {}
}`;
const beta = '{\n "BetaKey" "experimental"\n}';
const name = "QA-Wildfire-" + "c".repeat(32);
const target = `/test/Saves/${name}/${name}.timber`;
const results = [
  "map_size_terrain_size", "map_size_terrain_size_2d", "terrain_heights_in_cell",
  "unity_compute_shader_support", "compute_shader_bundle", "block_service_component_lookup",
  "pausable_building_paused", "pausable_building_pause", "quick_notification_warning", "diagnostic_asset_bundle",
].map((name, i) => "wildfire_timberborn_compatibility_probe_result probe=" + name +
  " required=" + (i < 5) + " status=passed degraded=false feature=example message=ok");
const opening = `Starting game version 1.1.2.9
- Wildfire (v0.1.0.1)
Opening file: ${target}
wildfire_timberborn_compatibility_probe_summary status=compatible degraded=false required_passed=5/5 optional_passed=5/5 degraded_features=none
${results.join("\n")}
wildfire_timberborn_runtime_ready cadence_interval_ms=1000 compatibility_probe_status=compatible degraded_features=none
wildfire_timberborn_runtime_initialize_completed status=ready width=128 height=128 depth=33`;

test("build evidence records the selected and mounted Mac depot without rounding IDs", () => {
  expect(installedBuild(stable, "public")).toEqual({ branch: "public", build: "11", manifest: "9999999999999999999" });
  expect(installedBuild(stable.replaceAll("{}", beta), "experimental").branch).toBe("experimental");
  for (const invalid of [stable.replace("{}", beta), stable.replaceAll("{}", beta),
    stable.replace('"4"', '"1026"'), stable.replace("1062092", "1062091"), stable.replace("MountedConfig", "Missing")])
    expect(() => installedBuild(invalid, "public")).toThrow();
});

test("the same game version cannot prove a branch, a successful startup or a working probe", () => {
  expect(checkStartup(opening, target)).toEqual({ version: "1.1.2.9", mod: "0.1.0.1", probes: 10 });
  expect(() => checkStartup(opening, target.replace("Saves", "ExperimentalSaves"))).toThrow("load");
  expect(() => checkStartup(opening, "wrong")).toThrow("load");
  expect(() => checkStartup(opening.replace("status=passed", "status=failed"), target)).toThrow("degraded");
  expect(() => checkStartup(opening.replace("status=ready", "status=unsupported"), target)).toThrow("runtime");
  expect(() => checkStartup(opening + "\nOpening file: unrelated", target)).toThrow("load");
  expect(() => checkStartup("Loading assembly failed: test\n" + opening, target)).toThrow("assembly");
});

test("a complete Mac startup needs all ten distinct passing checks with the correct roles", () => {
  expect(checkStartup(opening.replaceAll("\n", "\r\n"), target).probes).toBe(10);
  for (const invalid of [
    opening.replace(results[9], ""),
    opening.replace(results[1], results[0]),
    opening.replace("compute_shader_bundle", "different_probe"),
    opening.replace("required=false", "required=true"),
    opening.replace("optional_passed=5/5", "optional_passed=4/5"),
    opening.replace(/^wildfire_timberborn_compatibility_probe_summary.*$/m, ""),
    opening + "\n" + results[0],
  ]) expect(() => checkStartup(invalid, target)).toThrow("compatibility");
});

test("Mac trials defer to Steam applications without mistaking the client for a game", () => {
  const client = "/Applications/Steam.app/Contents/MacOS/steam_osx";
  const host = "/Users/test/Library/Application Support/Steam/steamapps/common";
  expect(hasSteamApp(client + "\n" + host + "/Some game/Readme.txt")).toBe(false);
  expect(hasSteamApp(client + "\n" + host + "/Some game/Game.app/Contents/MacOS/Game")).toBe(true);
  expect(hasSteamApp("/Volumes/Games/SteamApps/Common/Title/Title.app/Contents/MacOS/Title")).toBe(true);
});

test("a game that exits before reporting its mods cannot count as a tested build", () => {
  expect(() => checkStartup("Starting game version 1.1.2.9", target)).toThrow("did not report a Wildfire version");
  expect(() => checkStartup("", target)).toThrow("game version");
});

test("report distinct managed assembly failures without repeating player paths or assuming a mod cause", () => {
  const failures = [
    'Loading assembly failed: "Managed/A.dll"',
    "Failed loading assembly Managed/A.dll reason: File does not contain a valid CIL image",
    'Loading assembly failed: "Managed/B.dll"',
    'Loading assembly failed: "/Users/private/Managed/B.dll"',
    "Starting game version 1.1.2.9",
  ].join("\r\n");
  expect(() => checkStartup(failures, target)).toThrow(
    /^Game assembly load failed \(2 distinct managed DLLs, 1 invalid CIL image\)\. No Wildfire version reported\.$/);
  expect(() => checkStartup(failures.split("\r\n")[1] + "\n" + opening, target))
    .toThrow(/^Game assembly load failed \(1 distinct managed DLL, 1 invalid CIL image\)\.$/);
});

test("multiple game or mod version entries are ambiguous even when the versions match", () => {
  for (const repeat of opening.split("\n").slice(0, 2))
    expect(() => checkStartup(repeat + "\n" + opening, target)).toThrow("Multiple");
});

test("the recorder control needs an isolated capture on the expected colony", () => {
  const control = [
    "Starting game version 1.1.2.9",
    "Modded: true, official",
    "- Frame Recorder (v0.1.0.0)",
    "Opening file: " + target,
    "BASELINE start 1920x1080 vsync=1",
    "BASELINE complete ticks=288 frames=6701",
  ].join("\n");
  expect(checkRecorderStartup(control.replaceAll("\n", "\r\n"), target))
    .toEqual({ version: "1.1.2.9", recorder: "0.1.0.0" });
  expect(() => checkStartup(control, target)).toThrow("Wildfire version");
  for (const invalid of [
    control.replace("Frame Recorder", "Wildfire"),
    control.replace("0.1.0.0", "0..0"),
    control.replace("Opening file:", "- Another mod (v1)\nOpening file:"),
    control.replace(target, "unrelated"),
    control.replace("BASELINE complete", "BASELINE failed"),
    control + "\nwildfire_timberborn_runtime_ready",
    control + "\nLoading assembly failed: test",
    control + "\nStarting game version 1.1.2.9",
    control + "\nBASELINE complete ticks=288 frames=6701",
  ]) expect(() => checkRecorderStartup(invalid, target)).toThrow();
});
