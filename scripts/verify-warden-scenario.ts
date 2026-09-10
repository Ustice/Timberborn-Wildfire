#!/usr/bin/env bun
/** Verify authored identities and terrain against an archive written by the native game. */
import { readFileSync } from "node:fs";
import { inspectArchive } from "./generate-wildfire-scenario-save";
import { parseWorld, referenceCandidates, type World } from "./inspect-timberborn-scenarios";
import type { createWardenWorld } from "./create-warden-scenario";

type Manifest = ReturnType<typeof createWardenWorld>["manifest"];
type Value = World["Singletons"][string];
const object = (value: Value | undefined): { [key: string]: Value } =>
  value !== null && typeof value === "object" && !Array.isArray(value) ? value : {};

export function verifyWardenWorld(world: World, manifest: Manifest) {
  const entities = new Map(world.Entities.map(e => [e.Id, e]));
  const failures: string[] = [];
  if (entities.size !== world.Entities.length) failures.push("duplicate native entity identities");
  for (const expected of manifest.expected) {
    const entity = entities.get(expected.id);
    if (!entity) { failures.push(`missing ${expected.label} (${expected.id})`); continue; }
    // Native Path.blueprint explicitly migrates the first draft's faction alias to Path.
    const template = expected.template === "Path.IronTeeth" ? "Path" : expected.template;
    if (entity.Template !== template) failures.push(`template changed: ${expected.label}`);
    const p = object(object(entity.Components.BlockObject).Coordinates);
    if (["X", "Y", "Z"].some(axis => p[axis] !== object(expected.coordinates)[axis])) failures.push(`position changed: ${expected.label}`);
    if (object(entity.Components.BlockObjectState).Finished === false) failures.push(`unfinished: ${expected.label}`);
  }
  for (const id of manifest.populationIds) if (!entities.has(id)) failures.push(`missing original beaver ${id}`);
  const size = object(object(world.Singletons.MapSize).Size);
  if (size.X !== 100 || size.Y !== 50) failures.push("map dimensions changed");
  const voxels = String(object(object(world.Singletons.TerrainMap).Voxels).Array).trim().split(/\s+/u);
  for (const p of manifest.terrainAdded) if (voxels[p.X + 100 * p.Y + 5000 * p.Z] !== "1") failures.push(`missing authored terrain ${JSON.stringify(p)}`);
  const unresolved = referenceCandidates(world).filter(r => !r.targetExists);
  if (unresolved.length) failures.push(`${unresolved.length} unresolved GUID candidates`);
  const stationId = manifest.expected.find(e => e.label === "warden" || e.label === "donor")!.id;
  const workers = world.Entities.filter(e => object(e.Components.Worker).Workplace === stationId);
  const stores = world.Entities.filter(e => manifest.expected.some(expected => expected.id === e.Id))
    .flatMap(e => Object.entries(e.Components).filter(([k]) => k.startsWith("Inventory:")).map(([component, data]) => ({
      id: e.Id, template: e.Template, component, goods: object(object(data).Storage).Goods ?? [],
    })));
  const snapshot = object(world.Singletons.WildfireRuntime).Snapshot;
  return {
    passed: failures.length === 0, failures, expectedEntities: manifest.expected.length,
    survivingExpectedEntities: manifest.expected.filter(e => entities.has(e.id)).length,
    survivingOriginalBeavers: manifest.populationIds.filter(id => entities.has(id)).length,
    nativeFireSnapshotPresent: typeof snapshot === "string" && snapshot.startsWith("WF\t1"),
    assignedWorkers: workers.map(e => ({ id: e.Id, executor: e.Components["Wildfire.WardenExecutor"] ?? e.Components["Wildfire.BorrowedDutyExecutor"] ?? null,
      behavior: e.Components.BehaviorManager ?? null, equipment: e.Components["Inventory:Wildfire.WardenEquipment"] ?? null })),
    stores,
  };
}

if (import.meta.main) {
  const [manifestPath, savePath] = process.argv.slice(2);
  if (!manifestPath || !savePath) throw new Error("Usage: bun scripts/verify-warden-scenario.ts MANIFEST.json NATIVE-SAVE.timber");
  const manifest: Manifest = JSON.parse(readFileSync(manifestPath, "utf8"));
  if (!["warden-clearing-v1", "folktails-clearing-v1"].includes(manifest.profile) || !Array.isArray(manifest.expected) || !Array.isArray(manifest.populationIds))
    throw new Error("Expected a supported response-clearing manifest.");
  const report = verifyWardenWorld(parseWorld(inspectArchive(savePath).jsonFiles["world.json"]), manifest);
  console.log(JSON.stringify(report, null, 2));
  if (!report.passed) process.exitCode = 1;
}
