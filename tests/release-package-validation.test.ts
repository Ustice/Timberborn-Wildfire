import { afterEach, expect, test } from "bun:test";
import { cpSync, mkdtempSync, mkdirSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { releaseManifestIdentity } from "../scripts/release-manifest.ts";
import { validateTimberbornModArtifact } from "../scripts/release-package-validation.ts";

const temporaryDirectories: string[] = [];
const stationModel = "Buildings/FireResponse/WardenStation.IronTeeth.timbermesh";

afterEach(() => {
  for (const directory of temporaryDirectories.splice(0)) rmSync(directory, { recursive: true, force: true });
});

function stagePackage() {
  const root = mkdtempSync(join(tmpdir(), "wildfire-release-validation-"));
  temporaryDirectories.push(root);
  const artifact = join(root, "Wildfire");
  cpSync(resolve(import.meta.dir, "../src/Wildfire.Timberborn/Data"), artifact, { recursive: true });
  writeFileSync(join(artifact, "manifest.json"), JSON.stringify(releaseManifestIdentity));
  mkdirSync(join(artifact, "Scripts"));
  for (const assembly of ["Wildfire.Timberborn.dll", "Wildfire.Core.dll"]) {
    writeFileSync(join(artifact, "Scripts", assembly), "fixture");
  }
  mkdirSync(join(artifact, "ComputeShaders"));
  for (const kind of ["compute", "diagnostic", "effects", "visual"]) {
    const bundle = join(artifact, "ComputeShaders", `wildfire_${kind}_mac`);
    writeFileSync(bundle, "fixture");
    writeFileSync(`${bundle}.manifest`, "Assets/WildfireGenerated/fixture");
  }
  return { root, artifact };
}

test("a complete staged payload includes the source station model", () => {
  const { artifact } = stagePackage();
  expect(validateTimberbornModArtifact(artifact, "Wildfire").files).toContain(stationModel);
});

test("a parent data folder cannot hide a missing nested model", () => {
  const { artifact } = stagePackage();
  rmSync(join(artifact, stationModel));
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire")).toThrow(stationModel);
});

test("a stale or truncated source asset cannot pass package validation", () => {
  const { artifact } = stagePackage();
  writeFileSync(join(artifact, stationModel), "truncated");
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire")).toThrow("differs from source");
});

test("the ZIP must retain every validated data file", () => {
  const { root, artifact } = stagePackage();
  const zipPath = join(root, "incomplete.zip");
  const result = Bun.spawnSync(["zip", "-qr", zipPath, "Wildfire", "-x", `Wildfire/${stationModel}`], {
    cwd: root,
    stdout: "pipe",
    stderr: "pipe",
  });
  expect(result.exitCode).toBe(0);
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire", zipPath)).toThrow(`missing Wildfire/${stationModel}`);
});

// Byte-for-byte copying alone cannot catch a missing registration or a
// blueprint that still points to another faction's model after an art export.
for (const faction of ["Folktails", "IronTeeth"]) {
  test(`the staged ${faction} Automation group has both playable instruments`, async () => {
    const { artifact } = stagePackage();
    const { files } = validateTimberbornModArtifact(artifact, "Wildfire");
    const data = (path: string) => Bun.file(join(artifact, path));
    const collection = `Buildings.${faction}`;
    const templates = await data(`TemplateCollections/TemplateCollection.${collection}.blueprint.json`).json();
    const { CollectionId, "Blueprints#append": paths } = templates.TemplateCollectionSpec;
    expect(CollectionId).toBe(collection);
    expect(Array.isArray(paths)).toBe(true);
    const labels = (await data("Localizations/enUS.csv").text()).split(/\r?\n/u);
    const hasLabel = (key: string) => expect(labels.filter(line => line.startsWith(key + ","))).toHaveLength(1);
    for (const name of ["HeatSensor", "AirQualitySensor"]) {
      const model = `Buildings/FireResponse/${name}.${faction}`;
      const icon = `Sprites/FireResponse/${name}`;
      expect(paths.filter((path: string) => path === model + ".blueprint")).toHaveLength(1);
      expect(await data(model + ".blueprint.json").json()).toMatchObject({
        TemplateSpec: { TemplateName: `Wildfire.${name}.${faction}` },
        PlaceableBlockObjectSpec: { ToolGroupId: "Automation", DevModeTool: false },
        LabeledEntitySpec: {
          Icon: icon,
          DisplayNameLocKey: `Wildfire.${name}.Name`,
          DescriptionLocKey: `Wildfire.${name}.Description`,
        },
        Children: { "#Finished": { TimbermeshSpec: { Model: model } } },
        [`Wildfire${name}Spec`]: {},
        DefaultIlluminatorColorSpec: { ColorId: "Automator" },
      });
      expect(files).toContain(model + ".timbermesh");
      expect(files).toContain(icon + ".png");
      expect(await data(icon + ".png.meta.json").json()).toMatchObject({ isSprite: true });
      hasLabel(`Wildfire.${name}.Name`);
      hasLabel(`Wildfire.${name}.Description`);
    }
    for (const key of ["Smoke", "Contamination", "Readings"]) hasLabel("Wildfire.AirQualitySensor." + key);
    hasLabel("Wildfire.HeatSensor.Offline");
  });
}
