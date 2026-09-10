#!/usr/bin/env bun
/** A deliberately bounded, current-game authoring profile. No resizing or active-job cloning. */
import { createHash, randomUUID } from "node:crypto";
import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync, constants } from "node:fs";
import { dirname, resolve } from "node:path";
import { inspectArchive, writeZip } from "./generate-wildfire-scenario-save";
import { parseWorld, referenceCandidates, type World } from "./inspect-timberborn-scenarios";

type Entity = World["Entities"][number];
type Value = World["Singletons"][string];
type RecordValue = { [key: string]: Value };
type Position = { X: number; Y: number; Z: number };
const record = (value: Value | undefined): RecordValue => {
  if (value === null || typeof value !== "object" || Array.isArray(value)) throw new Error("Expected a saved object.");
  return value;
};
const position = (entity: Entity): Position | undefined => {
  if (!entity.Components.BlockObject) return undefined;
  const c = record(record(entity.Components.BlockObject).Coordinates);
  if (![c.X, c.Y, c.Z].every(Number.isInteger)) throw new Error(`Invalid position: ${entity.Id}`);
  return c as Position;
};
const hash = (data: Buffer) => createHash("sha256").update(data).digest("hex");
const natural = new Set(["Pine", "Oak", "Birch", "BlueberryBush", "Succulent"]);
const at = (X: number, Y: number, Z = 4): Position => ({ X, Y, Z });

export const createWardenWorld = (source: World) => createResponseWorld(source, "IronTeeth");
export const createFolktailsWorld = (source: World) => createResponseWorld(source, "Folktails");

function createResponseWorld(source: World, faction: "IronTeeth" | "Folktails") {
  const world = structuredClone(source);
  const size = record(record(world.Singletons.MapSize).Size);
  if (!world.GameVersion.startsWith("1.1.2.4-") || size.X !== 100 || size.Y !== 50)
    throw new Error("This profile requires a current 1.1.2.4 100x50 healthy faction QA base.");
  const centerId = faction === "IronTeeth" ? "fd6deb9f-d87d-423e-b9f0-be747fdd6da2" : "7f569de1-dcbe-4761-a086-93260b3e46b4";
  const center = world.Entities.find(e => e.Id === centerId);
  if (center?.Template !== `DistrictCenter.${faction}` || JSON.stringify(position(center)) !== JSON.stringify(at(34, 28)))
    throw new Error("Expected healthy-base district at 34,28,4.");
  if (world.Entities.some(e => e.Template.includes("WardenStation") || Object.keys(e.Components).some(k => k.includes("WardenExecutor") || k.includes("BorrowedDutyExecutor"))))
    throw new Error("Active/previous responder worlds are not fresh-scenario inputs.");

  const terrain = record(record(world.Singletons.TerrainMap).Voxels);
  const voxels = String(terrain.Array).trim().split(/\s+/u);
  if (voxels.length !== 115000 || voxels.some(v => v !== "0" && v !== "1")) throw new Error("Expected 23 Boolean voxel layers.");
  const height = (x: number, y: number) => {
    let h = 0;
    for (let z = 0; z < 23; z++) if (voxels[x + y * 100 + z * 5000] === "1") h = z + 1;
    return h;
  };
  const created: { label: string; entity: Entity; size: Position }[] = [];
  const add = (label: string, template: string, p: Position, footprint = at(1, 1, 1), components: Entity["Components"] = {}) => {
    const entity = { Id: randomUUID(), Template: template, Components: { BlockObject: { Coordinates: p }, ...components } };
    created.push({ label, entity, size: footprint });
  };
  const workplace = { Workplace: { DesiredWorkers: 1 }, WorkplaceWorkerType: { WorkerType: "Beaver", WasSet: false } };
  if (faction === "IronTeeth") {
    add("warden", "Wildfire.WardenStation.IronTeeth", at(24, 14), at(3, 3, 3), workplace);
    add("barrack-west", "Barrack.IronTeeth", at(20, 18), at(3, 2, 2));
    add("barrack-south", "Barrack.IronTeeth", at(20, 21), at(3, 2, 2));
  } else {
    add("donor", "LumberjackFlag.Folktails", at(25, 16), at(1, 1, 2), workplace);
    add("lodge-west", "Lodge.Folktails", at(20, 18), at(2, 2, 1));
    add("lodge-south", "Lodge.Folktails", at(20, 21), at(2, 2, 1));
  }
  const store = (label: string, template: string, x: number, y: number, good: string, footprint: Position) =>
    add(label, `${template}.${faction}`, at(x, y), footprint, {
      SingleGoodAllower: { AllowedGood: good }, StockpileVisualizers: { CurrentGood: good },
      "Inventory:Stockpile": { Storage: { Goods: [{ Good: good, Amount: 30 }] } },
    });
  store("water-west", "SmallTank", 23, 18, "Water", at(1, 1, 2));
  if (faction === "Folktails") {
    // Native capacity 300 leaves room for return cargo even after the starting district stock is hauled.
    store("water-east", "MediumTank", 25, 18, "Water", at(2, 2, 3));
    store("food-east", "SmallWarehouse", 27, 18, "Berries", at(1, 1, 1));
  } else {
    store("water-east", "SmallTank", 26, 18, "Water", at(1, 1, 2));
    store("food-east", "SmallWarehouse", 27, 18, "Berries", at(1, 1, 1));
  }
  const paths = new Set<string>();
  const path = (x: number, y: number) => paths.add(`${x},${y}`);
  for (let y = 17; y <= 23; y++) path(24, y);
  for (let x = 21; x <= 27; x++) path(x, 17);
  for (let x = 21; x <= 24; x++) path(x, 20);
  for (let x = 23; x <= 31; x++) path(x, 23);
  for (let y = 24; y <= 27; y++) path(31, y);
  for (let x = 32; x <= 35; x++) path(x, 27);
  if (faction === "Folktails") { path(25, 15); path(26, 15); path(26, 16); }
  for (const key of paths) {
    const [x, y] = key.split(",").map(Number);
    add(`path-${key}`, "Path", at(x, y));
  }
  for (const [label, x, y] of [["isolated-pine", 27, 10], ["grove-1", 22, 10], ["grove-2", 23, 10], ["grove-3", 23, 11]] as const)
    add(label, "Pine", at(x, y), at(1, 1, 3), {
      Growable: { GrowthProgress: 1 },
      "Yielder:Cuttable": { Yield: { Good: "Log", Amount: 2 } },
      "Yielder:Gatherable": { Yield: { Good: "PineResin", Amount: 0 } },
    });
  const occupied = new Set<string>();
  for (const item of created) {
    const p = position(item.entity)!;
    for (let y = p.Y; y < p.Y + item.size.Y; y++) for (let x = p.X; x < p.X + item.size.X; x++) {
      const key = `${x},${y}`;
      if (occupied.has(key)) throw new Error(`Overlapping authored footprint at ${key}`);
      if (height(x, y) !== p.Z) throw new Error(`Unsupported ${item.label} at ${key}; terrain=${height(x, y)}`);
      occupied.add(key);
    }
  }
  const removed = world.Entities.filter(e => {
    const p = position(e);
    return p && (occupied.has(`${p.X},${p.Y}`) || (p.X >= 18 && p.X <= 30 && p.Y >= 5 && p.Y <= 24)) && natural.has(e.Template);
  });
  const removedIds = new Set(removed.map(e => e.Id));
  const inbound = referenceCandidates(world).filter(r => removedIds.has(r.target));
  if (inbound.length) throw new Error(`Refusing to remove referenced vegetation: ${JSON.stringify(inbound)}`);
  world.Entities = world.Entities.filter(e => !removedIds.has(e.Id));
  for (const e of world.Entities) {
    const p = position(e);
    if (p && occupied.has(`${p.X},${p.Y}`)) throw new Error(`Existing object blocks authored footprint: ${e.Template} ${e.Id}`);
  }
  // Small dry berm demonstrates real voxel authoring without changing water columns or dimensions.
  const water = record(world.Singletons.WaterMapNew);
  const columns = String(record(water.WaterColumns).Array).trim().split(/\s+/u);
  const terrainChanges: Position[] = [];
  for (let y = 7; y <= 8; y++) for (let x = 20; x <= 21; x++) {
    if (height(x, y) !== 4 || columns.some((v, i) => i % 5000 === x + y * 100 && v !== "0"))
      throw new Error("The test berm requires dry, flat, four-high terrain.");
    if (world.Entities.some(e => { const p = position(e); return p?.X === x && p.Y === y; }))
      throw new Error("The test berm is occupied.");
    voxels[x + y * 100 + 4 * 5000] = "1";
    terrainChanges.push(at(x, y, 4));
  }
  terrain.Array = voxels.join(" ");
  world.Entities.push(...created.map(item => item.entity));
  // Explicit fresh incident policy: actors/district/native water survive, old fire history does not.
  delete world.Singletons.WildfireRuntime;
  world.Singletons.WildfireFertilizeDesignations = { CropDesignations: "", ForestryDesignations: "" };
  world.Singletons.TreeCuttingArea = { CuttingArea: [] };
  world.Singletons.PlantingService = { PlantingMap: {} };
  world.Singletons.CameraService = { CameraState: { Target: { X: 26, Y: 4, Z: 19 }, ZoomLevel: 0.35, HorizontalAngle: 35, VerticalAngle: 60 } };
  if (new Set(world.Entities.map(e => e.Id)).size !== world.Entities.length) throw new Error("Duplicate entity identity.");
  const unresolved = referenceCandidates(world).filter(r => !r.targetExists);
  if (unresolved.length) throw new Error(`Unresolved candidate references: ${JSON.stringify(unresolved)}`);
  return { world, manifest: {
    profile: faction === "IronTeeth" ? "warden-clearing-v1" : "folktails-clearing-v1", initialization: "fresh-fire-preserve-native-population-and-water",
    expected: created.map(({ label, entity }) => ({ label, id: entity.Id, template: entity.Template, coordinates: position(entity) })),
    removedVegetation: removed.map(e => e.Id), terrainAdded: terrainChanges,
    populationIds: world.Entities.filter(e => e.Template.startsWith("Beaver")).map(e => e.Id),
    initialWardenWater: 0, supplyWater: 60, supplyBerries: 30,
  } };
}

export const generateWardenScenario = (sourcePath: string, outputPath: string) => generateResponseScenario(sourcePath, outputPath, createWardenWorld);

export function generateResponseScenario(sourcePath: string, outputPath: string, createWorld: typeof createWardenWorld) {
  if (existsSync(outputPath) || existsSync(`${outputPath}.manifest.json`)) throw new Error("Refusing to overwrite an existing scenario or manifest.");
  const sourceBytes = readFileSync(sourcePath);
  const archive = inspectArchive(sourcePath);
  if (!archive.jsonFiles["save_metadata.json"]) throw new Error("A native save archive is required.");
  const root = record(archive.jsonFiles["world.json"]);
  const { world, manifest } = createWorld(parseWorld(root));
  const data = Buffer.from(JSON.stringify({ ...root, ...world }));
  mkdirSync(dirname(outputPath), { recursive: true });
  // The ZIP writer replaces output, so reserve a unique path before the write.
  writeFileSync(outputPath, "", { flag: "wx" });
  writeZip(outputPath, archive.entries.map(entry => entry.name === "world.json" ? { ...entry, data } : entry));
  const report = { ...manifest, sourcePath: resolve(sourcePath), sourceSha256: hash(sourceBytes), outputPath: resolve(outputPath), outputSha256: hash(readFileSync(outputPath)) };
  writeFileSync(`${outputPath}.manifest.json`, JSON.stringify(report, null, 2) + "\n", { flag: "wx" });
  if (hash(readFileSync(sourcePath)) !== report.sourceSha256) throw new Error("Source archive changed during generation.");
  return report;
}

if (import.meta.main) {
  const [source, output, install] = process.argv.slice(2);
  if (!source || !output) throw new Error("Usage: bun scripts/create-warden-scenario.ts SOURCE.timber OUTPUT.timber [NEW-INSTALL-PATH.timber]");
  const result = generateWardenScenario(source, output);
  if (install) { mkdirSync(dirname(install), { recursive: true }); copyFileSync(output, install, constants.COPYFILE_EXCL); }
  console.log(JSON.stringify(result, null, 2));
}
