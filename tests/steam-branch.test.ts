import { expect, test } from "bun:test";
import { checkStartup, installedBuild } from "../scripts/qa/forest/steam";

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
const opening = `Starting game version 1.1.2.9
- Wildfire (v0.1.0.1)
Opening file: ${target}
wildfire_timberborn_compatibility_probe_result probe=terrain required=true status=passed degraded=false feature=terrain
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
  expect(checkStartup(opening, target)).toEqual({ version: "1.1.2.9", mod: "0.1.0.1", probes: 1 });
  expect(() => checkStartup(opening, target.replace("Saves", "ExperimentalSaves"))).toThrow("load");
  expect(() => checkStartup(opening, "wrong")).toThrow("load");
  expect(() => checkStartup(opening.replace("passed", "failed"), target)).toThrow("degraded");
  expect(() => checkStartup(opening.replace("status=ready", "status=unsupported"), target)).toThrow("runtime");
  expect(() => checkStartup(opening + "\nOpening file: unrelated", target)).toThrow("load");
  expect(() => checkStartup("Loading assembly failed: test\n" + opening, target)).toThrow("assembly");
});
