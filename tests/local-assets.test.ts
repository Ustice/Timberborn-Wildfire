import { afterEach, expect, test } from "bun:test";
import { mkdirSync, mkdtempSync, readFileSync, rmSync, unlinkSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { requirePackagedShaders, stageLocalAssets } from "../scripts/qa/field/local";
import { playtestSeries } from "../scripts/release-manifest";

const dirs: string[] = [];
afterEach(() => {
  for (const dir of dirs.splice(0)) rmSync(dir, { recursive: true, force: true });
});

const kinds = ["compute", "diagnostic", "effects", "visual"];
function setup() {
  const dir = mkdtempSync(join(tmpdir(), "local-assets-"));
  dirs.push(dir);
  const installed = join(dir, "installed");
  const probe = join(dir, "probe");
  const kit = join(dir, "kit");
  const manifest = { Name: "Wildfire", Version: "0.1.0.332", Id: "JasonKleinberg.Wildfire", RequiredMods: [] };
  for (const folder of [join(installed, "ComputeShaders"), kit]) {
    mkdirSync(folder, { recursive: true });
    for (const kind of kinds)
      for (const suffix of ["", ".manifest"]) writeFileSync(join(folder, "wildfire_" + kind + "_mac" + suffix), folder);
  }
  writeFileSync(join(installed, "manifest.json"), JSON.stringify(manifest));
  return { installed, probe, kit, manifest };
}

test("local assemblies cannot impersonate an installed numbered release", () => {
  const { installed, probe, kit, manifest } = setup();
  stageLocalAssets(installed, probe, "1234567890-dirty", { WILDFIRE_QA_BUNDLES: kit });
  const read = (dir: string) => JSON.parse(readFileSync(join(dir, "manifest.json"), "utf8"));
  expect(read(installed)).toEqual(manifest);
  expect(read(probe)).toMatchObject({ ...manifest, Version: playtestSeries + ".0" });
  expect(read(probe).Description).toContain("Local QA from 1234567890-dirty");
  for (const kind of kinds)
    for (const suffix of ["", ".manifest"])
      expect(readFileSync(join(probe, "ComputeShaders", "wildfire_" + kind + "_mac" + suffix), "utf8")).toBe(kit);
});

test("a missing bundle manifest cannot silently fall back to the installation", () => {
  const { installed, probe, kit } = setup();
  unlinkSync(join(kit, "wildfire_visual_mac.manifest"));
  expect(() => stageLocalAssets(installed, probe, "dev", { WILDFIRE_QA_BUNDLES: kit })).toThrow("wildfire_visual_mac.manifest");
});

test("an isolated compute experiment still uses installed effects", () => {
  const { installed, probe, kit } = setup();
  stageLocalAssets(installed, probe, "dev", { WILDFIRE_QA_COMPUTE: kit });
  const file = (kind: string) => readFileSync(join(probe, "ComputeShaders", "wildfire_" + kind + "_mac"), "utf8");
  expect(file("compute")).toBe(kit);
  expect(file("effects")).toBe(join(installed, "ComputeShaders"));
});

test("a complete shader set cannot mix with individual overrides or a package trial", () => {
  const { installed, probe, kit } = setup();
  expect(() => stageLocalAssets(installed, probe, "dev", {
    WILDFIRE_QA_BUNDLES: kit, WILDFIRE_QA_EFFECTS: kit,
  })).toThrow("complete shader set");
  expect(() => requirePackagedShaders({ WILDFIRE_QA_BUNDLES: kit })).toThrow("packaged bundles");
});
