import { afterEach, expect, test } from "bun:test";
import { execFileSync } from "node:child_process";
import { cpSync, mkdtempSync, mkdirSync, readFileSync, readdirSync, realpathSync, renameSync, rmSync, symlinkSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { checkWorkshop, stageWorkshop } from "../scripts/qa/packaged/workshop";
import { preparePlaytest } from "../scripts/package-playtest.ts";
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
  cpSync(resolve(import.meta.dir, "../LICENSE"), join(artifact, "LICENSE.txt"));
  cpSync(resolve(import.meta.dir, "../NOTICE.md"), join(artifact, "NOTICE.md"));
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

test("the staged payload contains fire response buildings for both factions", () => {
  const { artifact } = stagePackage();
  const { files } = validateTimberbornModArtifact(artifact, "Wildfire");
  expect(files).toContain(stationModel);
  expect(files).toContain("Buildings/FireResponse/MistTower.Folktails.timbermesh");
  expect(files).toContain("Buildings/FireResponse/MistTower.Folktails.blueprint.json");
  expect(files).toContain("Buildings/FireResponse/SmokeFan.IronTeeth.timbermesh");
  expect(files).toContain("Buildings/FireResponse/SmokeRotor.IronTeeth.timbermesh");
  expect(files).toContain("Buildings/FireResponse/SmokeFan.IronTeeth.blueprint.json");
});

test("player packages keep the original license and credits beside the manifest", () => {
  const { artifact } = stagePackage();
  const { files } = validateTimberbornModArtifact(artifact, "Wildfire");
  for (const name of ["LICENSE.txt", "NOTICE.md"]) {
    expect(files).toContain(name);
    const file = join(artifact, name);
    const original = readFileSync(file);
    rmSync(file);
    expect(() => validateTimberbornModArtifact(artifact, "Wildfire")).toThrow(name);
    writeFileSync(file, "stale notice");
    expect(() => validateTimberbornModArtifact(artifact, "Wildfire")).toThrow("differs from source");
    writeFileSync(file, original);
  }
});

// Keep all player bytes in the fixtures. Recompressing 74 MiB of PCM on
// every repack exhausted the test timeout before the second ZIP was checked.
const fixtureZip = ["-qr", "-n", ".wav"];

function stagePlaytest() {
  const { root, artifact } = stagePackage();
  const kits = join(root, "testers");
  const zip = join(root, `Wildfire-${releaseManifestIdentity.Version}.zip`);
  const pack = () => execFileSync("zip", [...fixtureZip, zip, "Wildfire"], { cwd: root });
  pack();
  const original = readFileSync(zip);
  const kit = preparePlaytest(root, kits);
  return { root, artifact, kits, pack, original, kit };
}

test("Workshop staging reuses the verified ZIP and catches stale Steam content", () => {
  const { root, artifact, kit } = stagePlaytest();
  const content = join(root, "content");
  const zip = join(kit.directory, kit.filename);
  expect(stageWorkshop(content, zip, artifact).manifest.Version).toBe(releaseManifestIdentity.Version);
  expect(() => stageWorkshop(content, zip, artifact)).toThrow();
  writeFileSync(join(content, "version-1.0/Scripts/Wildfire.Core.dll"), "earlier build");
  expect(() => checkWorkshop(content, zip)).toThrow("zip");
  mkdirSync(join(content, "version-1.1"));
  expect(() => checkWorkshop(content, zip)).toThrow("only the Workshop version folder");
});

test("private playtest keeps the exact tested ZIP and preserves local additions", () => {
  const { root, kits, original, kit } = stagePlaytest();
  expect(preparePlaytest(root, kits)).toEqual(kit);
  expect(readFileSync(join(kit.directory, kit.filename)).equals(original)).toBe(true);
  const hash = new Bun.CryptoHasher("sha256").update(original).digest("hex");
  expect(kit.filename).toContain(hash.slice(0, 12));
  expect(readFileSync(join(kit.directory, "SHA256.txt"), "utf8")).toBe(`${hash}  ${kit.filename}\n`);
  expect(readFileSync(join(kit.directory, "playtest.txt"), "utf8")).toContain("Fire Bell");
  const notes = join(kit.directory, "personal.txt");
  writeFileSync(notes, "private");
  expect(() => preparePlaytest(root, kits)).toThrow("Preserved");
  expect(readFileSync(notes, "utf8")).toBe("private");
});

test("repacking the same manifest version gives each build its own download", () => {
  const { root, artifact, kits, pack, original, kit } = stagePlaytest();
  writeFileSync(join(artifact, "Scripts/Wildfire.Core.dll"), "second build");
  expect(() => preparePlaytest(root, kits)).toThrow("Wildfire.Core.dll");
  expect(readdirSync(kits)).toHaveLength(1);
  pack();
  expect(preparePlaytest(root, kits).filename).not.toBe(kit.filename);
  expect(readFileSync(join(kit.directory, kit.filename)).equals(original)).toBe(true);
});

test("unlisted data files and symlinks cannot accompany the mod", () => {
  const { artifact } = stagePackage();
  const extra = join(artifact, "Buildings", "trial.png");
  writeFileSync(extra, "fixture");
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire")).toThrow("trial.png");
  rmSync(extra);
  symlinkSync(join(artifact, "manifest.json"), extra);
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire")).toThrow("trial.png");
});

test("a player package cannot include debug symbols or extra probe assemblies", () => {
  const { artifact } = stagePackage();
  for (const name of ["Wildfire.Core.pdb", "SeasonObserver.dll"]) {
    const path = join(artifact, "Scripts", name);
    writeFileSync(path, "private");
    expect(() => validateTimberbornModArtifact(artifact, "Wildfire")).toThrow(name);
    rmSync(path);
  }
});

test("a DLL cannot leak its local build directory even when its PDB was omitted", () => {
  const { artifact } = stagePackage();
  writeFileSync(join(artifact, "Scripts/Wildfire.Core.dll"), resolve(import.meta.dir, "../src/obj/Wildfire.Core.pdb"));
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire")).toThrow("build path");
});

test("a render pass cannot embed its source path in a .NET string literal", () => {
  const { artifact } = stagePackage();
  const caller = resolve(import.meta.dir, "../src/Wildfire.Timberborn/Visuals/TimberbornCloudComposite.cs");
  // Managed strings can start at an odd byte offset in the user string heap.
  writeFileSync(join(artifact, "Scripts/Wildfire.Timberborn.dll"),
    Buffer.concat([Buffer.of(1), Buffer.from(caller, "utf16le")]));
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire")).toThrow("build path");
});

test("a ZIP must not carry a stale file absent from the validated directory", () => {
  const { root, artifact } = stagePackage();
  const extra = join(artifact, "Scripts/SeasonObserver.dll");
  writeFileSync(extra, "probe");
  execFileSync("zip", [...fixtureZip, "stale.zip", "Wildfire"], { cwd: root });
  rmSync(extra);
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire", join(root, "stale.zip")))
    .toThrow("SeasonObserver.dll");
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

test("the ZIP must match the tested files even when the version, names and sizes match", () => {
  const { root, artifact } = stagePackage();
  const zip = join(root, "player.zip");
  // Binary bytes, including a NUL. The previous build has the same file length.
  const library = join(artifact, "Scripts/Wildfire.Core.dll");
  writeFileSync(library, Buffer.from([0, 128, 10, 255]));
  execFileSync("zip", [...fixtureZip, zip, "Wildfire"], { cwd: root });
  expect(validateTimberbornModArtifact(artifact, "Wildfire", zip).zipPath).toBe(zip);
  writeFileSync(library, Buffer.from([0, 129, 10, 255]));
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire", zip)).toThrow("Wildfire.Core.dll");
});

test("a matching sequence of bytes cannot stand in for a regular file in the ZIP", () => {
  const { root, artifact } = stagePackage();
  const library = join(artifact, "Scripts/Wildfire.Core.dll");
  rmSync(library);
  symlinkSync("fixture", library);
  const zip = join(root, "link.zip");
  execFileSync("zip", [...fixtureZip, "-y", zip, "Wildfire"], { cwd: root });
  rmSync(library);
  writeFileSync(library, "fixture");
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire", zip)).toThrow("Wildfire.Core.dll");
});

test("the ZIP must pass member CRC checks even when staged bytes match", () => {
  const { root, artifact } = stagePackage();
  const library = join(artifact, "Scripts/Wildfire.Core.dll");
  const marker = "wildfire-unique-stored-member";
  writeFileSync(library, marker);
  const zip = join(root, "damaged.zip");
  execFileSync("zip", ["-0qr", zip, "Wildfire"], { cwd: root });
  const bytes = readFileSync(zip);
  const offset = bytes.indexOf(marker);
  expect(offset).toBeGreaterThan(0);
  bytes[offset] ^= 1;
  writeFileSync(zip, bytes);
  writeFileSync(library, bytes.subarray(offset, offset + marker.length));
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire", zip)).toThrow("CRC");
});

test("a repeated member name fails even when both entries match", () => {
  const { root, artifact } = stagePackage();
  const zip = join(root, "duplicate.zip");
  execFileSync("zip", [...fixtureZip, zip, "Wildfire"], { cwd: root });
  execFileSync("python3", ["-I", "-Wignore", "-c",
    'from zipfile import ZipFile; ZipFile("duplicate.zip", "a").write("Wildfire/Scripts/Wildfire.Core.dll")',
  ], { cwd: root });
  expect(() => validateTimberbornModArtifact(artifact, "Wildfire", zip)).toThrow("duplicate");
});

test("the ZIP must retain every validated data file", () => {
  const { root, artifact } = stagePackage();
  const zipPath = join(root, "incomplete.zip");
  const result = Bun.spawnSync(["zip", ...fixtureZip, zipPath, "Wildfire", "-x", `Wildfire/${stationModel}`], {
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

// A missing alpha channel crashes native blueprint loading before the menu opens.
test("staged ash and wash supplies have loadable colors and sprites in each faction", async () => {
  const { artifact } = stagePackage();
  const data = (path: string) => Bun.file(join(artifact, path));
  for (const faction of ["Folktails", "IronTeeth"]) {
    const { GoodCollectionSpec } = await data(`GoodCollections/GoodCollection.${faction}.blueprint.json`).json();
    const names: string[] = GoodCollectionSpec["Goods#append"];
    expect(names).toContain("FertileAsh");
    expect(names).toContain("ContaminatedAsh");
    expect(names.includes("WildfireFoam")).toBe(faction === "IronTeeth");
    for (const good of ["WildfireSoap", "WildfireSunflowerOil"])
      expect(names.includes(good)).toBe(faction === "Folktails");

    for (const name of names) {
      const { GoodSpec } = await data(`Goods/Good.${name}.blueprint.json`).json();
      expect(GoodSpec.Id).toBe(name);
      for (const channel of ["r", "g", "b", "a"]) {
        expect(GoodSpec.ContainerColor[channel]).toBeGreaterThanOrEqual(0);
        expect(GoodSpec.ContainerColor[channel]).toBeLessThanOrEqual(1);
      }
      expect(await data(GoodSpec.Icon + ".png").exists()).toBe(true);
      expect(await data(GoodSpec.Icon + ".png.meta.json").json()).toMatchObject({ isSprite: true });
    }
  }
});

test("the Iron Teeth Grease Factory separates the pollution before using foam", async () => {
  const { artifact } = stagePackage();
  const blueprint = (path: string) => Bun.file(join(artifact, path + ".blueprint.json")).json();
  const machine = await blueprint("Buildings/Science/GreaseFactory/GreaseFactory.IronTeeth");
  expect(machine.ManufactorySpec["ProductionRecipeIds#append"]).toContain("WildfireFoam");
  const { RecipeSpec: foam } = await blueprint("Recipes/Recipe.WildfireFoam");
  expect(foam.Ingredients).toEqual([{ Id: "ContaminatedAsh", Amount: 10 }, { Id: "Water", Amount: 1 }]);
  expect(foam.Products).toEqual([{ Id: "WildfireFoam", Amount: 4 }, { Id: "Badwater", Amount: 1 }]);
});

test("the Herbalist accounts for the wash water and keeps pollution out of soap", async () => {
  const { artifact } = stagePackage();
  const blueprint = (path: string) => Bun.file(join(artifact, path + ".blueprint.json")).json();
  const herbalist = await blueprint("Buildings/Wellbeing/Herbalist/Herbalist.Folktails");
  const mill = await blueprint("Buildings/Food/Gristmill/Gristmill.Folktails");
  expect(herbalist.ManufactorySpec["ProductionRecipeIds#append"]).toContain("WildfireSoap");
  expect(mill.ManufactorySpec["ProductionRecipeIds#append"]).toContain("WildfireSunflowerOil");
  const { RecipeSpec: soap } = await blueprint("Recipes/Recipe.WildfireSoap");
  const { RecipeSpec: oil } = await blueprint("Recipes/Recipe.WildfireSunflowerOil");
  expect(oil.Ingredients).toEqual([{ Id: "SunflowerSeeds", Amount: 1 }]);
  expect(oil.Products).toEqual([{ Id: "WildfireSunflowerOil", Amount: 1 }]);
  // The washout model converts 0.02 column volume per ash, or one pumped unit per ten.
  expect(soap.Ingredients).toEqual([
    { Id: "ContaminatedAsh", Amount: 10 }, { Id: oil.Id, Amount: 1 }, { Id: "Water", Amount: 1 },
  ]);
  // Eight two-hour batches leave room for a full shift of Badwater.
  expect(soap.CyclesCapacity * soap.CycleDurationInHours).toBe(16);
  expect(soap.Products).toEqual([
    { Id: "WildfireSoap", Amount: 4 }, { Id: "Badwater", Amount: 1 },
  ]);
});

// Two MSBuild evaluations took 17.4 seconds on a hosted runner. Keep the
// SDK startup allowance local to this test of the actual build flags.
test("packaging ignores QA markers and switches inherited from a playtest shell", () => {
  const trial = mkdtempSync(join(tmpdir(), "wildfire-build-markers-"));
  temporaryDirectories.push(trial);
  for (const marker of ["soap", "warden-haze", "local-trace", "local-source", "slices",
    "paired-ticks", "watch-members", "baseline", "season-clock", "cold-layout"]) {
    writeFileSync(join(trial, marker), "");
  }

  function evaluate(packaged: boolean) {
    // Evaluation needs the SDK, but never resolves references to the installed game.
    const project = resolve(import.meta.dir, "../src/Wildfire.Timberborn/Wildfire.Timberborn.csproj");
    // The full compile item list is hundreds of KB. Keep it out of the test runner’s output pipe.
    const result = join(trial, `evaluation-${packaged}.json`);
    execFileSync("dotnet", ["msbuild", project, "-nologo", "-p:Configuration=Release",
      "-p:WildfireDevelopmentQa=false", `-p:WildfireReleasePackage=${packaged}`,
      "-getProperty:DefineConstants", "-getItem:Compile", `-getResultOutputFile:${result}`], {
      encoding: "utf8",
      env: {
        ...process.env,
        // MSBuild also imports compiler symbols directly, independently of the QA properties.
        DefineConstants: "WILDFIRE_DEVELOPMENT_QA;WILDFIRE_STEP_MESSAGES",
        ForestDrill: trial,
        WildfireLocalTrace: trial,
        WildfireStartupTrial: trial,
        WildfireWatchTrial: trial,
        WildfireRegistryTrial: trial,
        WildfireVerifyProjection: "true",
        WildfireDamageWorker: "true",
      },
    });
    const { Properties, Items } = JSON.parse(readFileSync(result, "utf8"));
    return {
      flags: String(Properties.DefineConstants).split(/[;,\s]+/u),
      probe: Items.Compile.some(({ Filename }: { Filename: string }) => Filename === "DeliveryPlanProbe"),
    };
  }

  const trialBuild = evaluate(false);
  expect(trialBuild.flags).toContain("WILDFIRE_PAIRED_TICKS");
  expect(trialBuild.flags).toContain("WILDFIRE_VERIFY_PROJECTION");
  expect(trialBuild.flags).toContain("WILDFIRE_DAMAGE_WORKER");
  expect(trialBuild.flags).toContain("WILDFIRE_SOAP_TRACE");
  expect(trialBuild.probe).toBe(true);
  const player = evaluate(true);
  expect(player.flags).toContain("TRACE");
  expect(player.flags).toContain("RELEASE");
  expect(player.flags.filter(flag => flag.startsWith("WILDFIRE_"))).toEqual([]);
  expect(player.probe).toBe(false);
}, 60_000);

// Run the actual preflight in an isolated checkout with no Steam commands on PATH.
function workshopPreflight() {
  const { root: temporary, artifact } = stagePackage();
  const root = realpathSync(temporary);
  const workshop = join(root, "release/workshop");
  const script = join(root, "scripts/publish-steam-workshop.ts");
  mkdirSync(join(workshop, "content"), { recursive: true });
  renameSync(artifact, join(workshop, "content/version-1.0"));
  const repo = resolve(import.meta.dir, "..");
  for (const path of ["scripts/publish-steam-workshop.ts", "scripts/workshop-draft.ts", "scripts/workshop-content.ts",
    "scripts/release-package-validation.ts", "scripts/release-manifest.ts",
    "LICENSE", "NOTICE.md", "docs/release/workshop-listing.md", "src/Wildfire.Timberborn/Data"]) {
    cpSync(join(repo, path), join(root, path), { recursive: true });
  }
  for (const suffix of ["jpg", "png"]) writeFileSync(join(workshop, "wildfire-workshop-thumbnail." + suffix), "fixture");

  // Only our temporary checkout is visible to the command lookup.
  function run(...args: string[]) {
    const result = Bun.spawnSync([process.execPath, script, "--skip-preview", ...args], {
      cwd: workshop,
      env: {
        PATH: root, HOME: root, TMPDIR: root, STEAM_USER: "fixture-user", STEAM_PASSWORD: "fixture-secret",
        // The isolated validator must expect the same manifest as stagePackage().
        WILDFIRE_PLAYTEST_BUILD: process.env.WILDFIRE_PLAYTEST_BUILD,
      },
    });
    if (result.exitCode === null) throw new Error(`Workshop preflight interrupted by ${result.signalCode}`);
    expect(result.stdout.toString() + result.stderr.toString()).not.toMatch(/fixture-(user|secret)/);
    return result.exitCode;
  }
  const generated = join(workshop, "wildfire-workshop-item.generated.vdf");
  const vdf = join(workshop, "wildfire-workshop-item.vdf");
  return { root, workshop, run, vdf, generated };
}

test("Workshop preflight uses private draft copy and keeps login details out of output", () => {
  const { workshop, run, vdf, generated } = workshopPreflight();
  expect(run()).toBe(1);
  expect(run("--dry-run")).toBe(0);
  const draft = readFileSync(generated, "utf8");
  expect(draft).toMatch(/"visibility"\s+"2"/);
  expect(draft).toMatch(/"publishedfileid"\s+"0"/);
  expect(draft).toContain("Experimental Mode");
  expect(draft).not.toContain("Listing notes");
  expect(draft).not.toContain("ModContest");
  expect(readFileSync(join(workshop, "last-publish-command.txt"), "utf8")).not.toContain("fixture-");
  writeFileSync(vdf, draft);
  expect(run("--dry-run", "--published-file-id", "12")).toBe(1);
  expect(run("--dry-run")).toBe(0);
}, 15000);

test("a missing data reference cannot silently disable Workshop payload checks", () => {
  const { root, workshop, run } = workshopPreflight();
  expect(run("--dry-run")).toBe(0);
  const reference = join(root, "src/Wildfire.Timberborn/Data");
  const payload = join(workshop, "content/version-1.0");
  const entries = readdirSync(reference);
  rmSync(reference, { recursive: true });
  rmSync(join(payload, stationModel));
  expect(run("--dry-run")).toBe(1);

  // An empty source and payload would otherwise agree on an empty file list.
  mkdirSync(reference);
  for (const name of entries) rmSync(join(payload, name), { recursive: true });
  expect(run("--dry-run")).toBe(1);
}, 15000);

test("Workshop preflight checks the entire reviewed folder and preserves stray files", () => {
  const { root, workshop, run, vdf, generated } = workshopPreflight();
  expect(run("--dry-run")).toBe(0);
  const draft = readFileSync(generated, "utf8");
  // Steam receives the entire reviewed contentfolder, even if the default staging area is clean.
  const reviewed = join(root, "reviewed content");
  cpSync(join(workshop, "content"), reviewed, { recursive: true });
  writeFileSync(vdf, draft.replace(join(workshop, "content"), () => reviewed));
  expect(run("--dry-run")).toBe(0);
  const stray = join(reviewed, "player.log");
  writeFileSync(stray, "private fixture");
  expect(run("--dry-run")).toBe(1);
  expect(readFileSync(stray, "utf8")).toBe("private fixture");
  rmSync(stray);
  renameSync(join(reviewed, "version-1.0"), join(root, "payload"));
  symlinkSync(join(root, "payload"), join(reviewed, "version-1.0"), "dir");
  expect(run("--dry-run")).toBe(1);
}, 15000);

test("Workshop preflight uses the same absolute path from a different working directory", () => {
  const { workshop, run, vdf, generated } = workshopPreflight();
  expect(run("--dry-run")).toBe(0);
  const draft = readFileSync(generated, "utf8");
  const relative = draft.replace(join(workshop, "content"), "release/workshop/content");
  expect(relative).not.toBe(draft);
  writeFileSync(vdf, relative);
  expect(run("--dry-run")).toBe(0);
  expect(readFileSync(generated, "utf8")).toBe(draft);
  expect(readFileSync(vdf, "utf8")).toBe(relative);
}, 15000);
