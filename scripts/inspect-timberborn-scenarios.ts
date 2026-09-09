#!/usr/bin/env bun
/** Read-only archive analysis. Observed serialization is not a native load contract. */
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { inspectArchive } from "./generate-wildfire-scenario-save";

type Json = null | boolean | number | string | Json[] | { [key: string]: Json };
type ObjectValue = { [key: string]: Json };
type Entity = { Id: string; Template: string; Components: ObjectValue };
export type World = { GameVersion: string; Singletons: ObjectValue; Entities: Entity[] };

const object = (value: Json | undefined): ObjectValue | undefined =>
  value !== null && typeof value === "object" && !Array.isArray(value) ? value : undefined;
const at = (value: Json, ...keys: string[]): Json | undefined =>
  keys.reduce<Json | undefined>((current, key) => object(current)?.[key], value);
const sha256 = (value: string | Buffer) => createHash("sha256").update(value).digest("hex");
const fingerprint = (value: Json) => sha256(JSON.stringify(canonical(value)));
const canonical = (value: Json): Json => {
  if (Array.isArray(value)) return value.map(canonical);
  const record = object(value);
  return record
    ? Object.fromEntries(Object.keys(record).sort().map(key => [key, canonical(record[key])]))
    : value;
};
const increment = (counts: Record<string, number>, key: string) => { counts[key] = (counts[key] ?? 0) + 1; };

export function parseWorld(value: Json | undefined): World {
  const root = object(value);
  if (!root || typeof root.GameVersion !== "string" || !object(root.Singletons) || !Array.isArray(root.Entities))
    throw new Error("Expected world.json with GameVersion, Singletons and Entities.");
  const entities = root.Entities.map((value, index) => {
    const entity = object(value);
    const components = object(entity?.Components);
    if (!entity || typeof entity.Id !== "string" || typeof entity.Template !== "string" || !components)
      throw new Error(`Invalid entity at Entities[${index}].`);
    return { Id: entity.Id, Template: entity.Template, Components: components };
  });
  return { GameVersion: root.GameVersion, Singletons: object(root.Singletons)!, Entities: entities };
}

function visit(value: Json, path: string, accept: (value: Json, path: string) => void) {
  accept(value, path);
  if (Array.isArray(value)) value.forEach((item, index) => visit(item, `${path}[${index}]`, accept));
  else {
    const record = object(value);
    if (record) Object.entries(record).forEach(([key, item]) => visit(item, `${path}.${key}`, accept));
  }
}

function fieldShapes(value: Json, path: string, fields: Map<string, Set<string>>) {
  const kind = value === null ? "null" : Array.isArray(value) ? "array" : typeof value;
  const kinds = fields.get(path) ?? new Set<string>();
  kinds.add(kind);
  fields.set(path, kinds);
  if (Array.isArray(value)) value.forEach(item => fieldShapes(item, `${path}[]`, fields));
  else {
    const record = object(value);
    if (record) Object.entries(record).forEach(([key, item]) => fieldShapes(item, `${path}.${key}`, fields));
  }
}

const guidPattern = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}(?::.*)?$/iu;

export function referenceCandidates(world: World) {
  const ids = new Set(world.Entities.map(entity => entity.Id.toLowerCase()));
  const candidates: { path: string; target: string; component: string | null; targetExists: boolean }[] = [];
  const inspect = (value: Json, path: string) => {
    if (typeof value !== "string" || !guidPattern.test(value)) return;
    const target = value.slice(0, 36);
    candidates.push({ path, target, component: value.length > 36 ? value.slice(37) : null, targetExists: ids.has(target.toLowerCase()) });
  };
  visit(world.Singletons, "Singletons", inspect);
  for (const entity of world.Entities) visit(entity.Components, `Entities[${entity.Id}].Components`, inspect);
  return candidates;
}

function arraySummaries(singletons: ObjectValue, area: number | null) {
  const arrays: { path: string; tokens: number; planes: number | null; declaredPlanes: number | null; tokenArities: Record<string, number>; examples: string[]; sha256: string }[] = [];
  visit(singletons, "Singletons", (value, path) => {
    if (typeof value !== "string" || !path.endsWith(".Array")) return;
    const tokens = value.trim() ? value.trim().split(/\s+/u) : [];
    const arities: Record<string, number> = {};
    const examples = new Set<string>();
    for (const token of tokens) {
      increment(arities, String(token.split(":").length));
      // Numeric samples only: opaque strings and arbitrary mod data stay private.
      if (examples.size < 4 && token !== "0" && /^[0-9eE+:.|\-]+$/u.test(token)) examples.add(token);
    }
    const owner = path.split(".")[1];
    const declaredPlanes = at(singletons, owner, "Levels") ?? at(singletons, owner, "Size");
    arrays.push({ path, tokens: tokens.length, planes: area && tokens.length % area === 0 ? tokens.length / area : null,
      declaredPlanes: typeof declaredPlanes === "number" ? declaredPlanes : null,
      tokenArities: arities, examples: [...examples], sha256: sha256(value) });
  });
  return arrays;
}

export function summarizeWorld(world: World) {
  const size = object(at(world.Singletons, "MapSize", "Size"));
  const width = typeof size?.X === "number" ? size.X : null;
  const height = typeof size?.Y === "number" ? size.Y : null;
  const area = width !== null && height !== null && width > 0 && height > 0 ? width * height : null;
  const arrays = arraySummaries(world.Singletons, area);
  const byTemplate = new Map<string, { count: number; components: Record<string, number>; fields: Map<string, Set<string>> }>();
  const idCounts: Record<string, number> = {};
  const inventories: { entityId: string; template: string; component: string; goods: Json }[] = [];
  for (const entity of world.Entities) {
    increment(idCounts, entity.Id.toLowerCase());
    const summary = byTemplate.get(entity.Template) ?? { count: 0, components: {}, fields: new Map<string, Set<string>>() };
    summary.count++;
    for (const [component, state] of Object.entries(entity.Components)) {
      increment(summary.components, component);
      fieldShapes(state, component, summary.fields);
      if (component.startsWith("Inventory:")) inventories.push({ entityId: entity.Id, template: entity.Template,
        component, goods: at(state, "Storage", "Goods") ?? null });
    }
    byTemplate.set(entity.Template, summary);
  }
  const references = referenceCandidates(world);
  const referenceShapes: Record<string, number> = {};
  for (const reference of references)
    increment(referenceShapes, reference.path.replace(/Entities\[[^\]]+\]/u, "Entities[]").replace(/\[\d+\]/gu, "[]"));
  const templates = Object.fromEntries([...byTemplate].sort(([a], [b]) => a.localeCompare(b)).map(([name, summary]) => [name, {
    count: summary.count, components: summary.components,
    fields: Object.fromEntries([...summary.fields].sort(([a], [b]) => a.localeCompare(b)).map(([path, kinds]) => [path, [...kinds].sort()]))
  }]));
  const snapshot = at(world.Singletons, "WildfireRuntime", "Snapshot");
  return {
    gameVersion: world.GameVersion, faction: at(world.Singletons, "FactionService", "Id") ?? null,
    dimensions: { width, height, terrainDepth: arrays.find(array => array.path === "Singletons.TerrainMap.Voxels.Array")?.planes ?? null },
    entityCount: world.Entities.length, duplicateIds: Object.keys(idCounts).filter(id => idCounts[id] > 1),
    singletonNames: Object.keys(world.Singletons).sort(), arrays, templates, inventories,
    references: { detection: "GUID and GUID:component string values; not a complete native reference validator", count: references.length,
      fieldCounts: referenceShapes, unresolvedCandidates: references.filter(reference => !reference.targetExists) },
    wildfireSnapshot: snapshot === undefined ? null : { type: typeof snapshot,
      stringLength: typeof snapshot === "string" ? snapshot.length : null, sha256: fingerprint(snapshot) },
  };
}

const differences = (before: ObjectValue, after: ObjectValue) =>
  [...new Set([...Object.keys(before), ...Object.keys(after)])].sort()
    .filter(key => !(key in before) || !(key in after) || fingerprint(before[key]) !== fingerprint(after[key]));

export function compareWorlds(before: World, after: World) {
  const left = new Map(before.Entities.map(entity => [entity.Id.toLowerCase(), entity]));
  const right = new Map(after.Entities.map(entity => [entity.Id.toLowerCase(), entity]));
  if (left.size !== before.Entities.length || right.size !== after.Entities.length)
    throw new Error("Cannot compare entity identity with duplicate IDs.");
  const added = after.Entities.filter(entity => !left.has(entity.Id.toLowerCase()));
  const removed = before.Entities.filter(entity => !right.has(entity.Id.toLowerCase()));
  const changed = after.Entities.flatMap(entity => {
    const previous = left.get(entity.Id.toLowerCase());
    if (!previous) return [];
    const components = differences(previous.Components, entity.Components);
    return components.length || previous.Template !== entity.Template
      ? [{ id: entity.Id, template: entity.Template, previousTemplate: previous.Template, components }] : [];
  });
  const counts = (entities: Entity[]) => {
    const result: Record<string, number> = {};
    entities.forEach(entity => increment(result, entity.Template));
    return result;
  };
  const componentCounts: Record<string, number> = {};
  changed.forEach(entity => entity.components.forEach(component => increment(componentCounts, component)));
  return {
    sameVersion: before.GameVersion === after.GameVersion,
    sameDimensions: fingerprint(at(before.Singletons, "MapSize") ?? null) === fingerprint(at(after.Singletons, "MapSize") ?? null),
    added: { count: added.length, templates: counts(added), ids: added.map(entity => entity.Id) },
    removed: { count: removed.length, templates: counts(removed), ids: removed.map(entity => entity.Id) },
    changed: { count: changed.length, componentCounts, entities: changed },
    changedSingletons: differences(before.Singletons, after.Singletons),
    interpretation: "Archive differences are observations; elapsed simulation and manual actions may both contribute.",
  };
}

function load(path: string) {
  const absolutePath = resolve(path);
  const archive = inspectArchive(absolutePath);
  const world = parseWorld(archive.jsonFiles["world.json"]);
  const versionEntry = archive.entries.find(entry => entry.name === "version.txt");
  return { world, report: {
    path: absolutePath, sha256: sha256(readFileSync(absolutePath)),
    entries: archive.entries.map(entry => ({ name: entry.name, uncompressedBytes: entry.uncompressedSize, sha256: sha256(entry.data) })),
    archiveKind: "save_metadata.json" in archive.jsonFiles ? "save" : "map_metadata.json" in archive.jsonFiles ? "map" : "unknown",
    versionFile: versionEntry?.data.toString("utf8").trim() ?? null,
    ...summarizeWorld(world),
  } };
}

if (import.meta.main) {
  try {
    const args = Bun.argv.slice(2);
    if (!args.length || args.includes("--help")) {
      console.log("Usage: bun scripts/inspect-timberborn-scenarios.ts <archive.timber>...\n       bun scripts/inspect-timberborn-scenarios.ts --compare <before.timber> <after.timber>\nPrints JSON to stdout. Reads archives without extraction or mutation. No native-load claim.");
    } else {
      const compare = args[0] === "--compare";
      const paths = compare ? args.slice(1) : args;
      if ((compare && paths.length !== 2) || paths.some(path => path.startsWith("--"))) throw new Error("Invalid arguments; use --help.");
      const sources = paths.map(load);
      console.log(JSON.stringify({ schemaVersion: 1, sources: sources.map(source => source.report),
        comparison: compare ? compareWorlds(sources[0].world, sources[1].world) : null }, null, 2));
    }
  } catch (error) {
    console.error(error instanceof Error ? error.message : String(error));
    process.exitCode = 1;
  }
}
