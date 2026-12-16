// Compare a manual save from a clean New Game with its paused, independently loaded copy.
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { isDeepStrictEqual } from "node:util";
import { validateTimberbornModArtifact } from "../../release-package-validation";
import { layout } from "../forest/launch";
import { checksum, inventory, requireArchivedProbe } from "../forest/session";
import { checkStartup, saveDirectory } from "../forest/steam";
import { checkPackageSave, checkPackageSession } from "./audit";

function record(value: unknown): Record<string, unknown> {
  if (!value || typeof value !== "object" || Array.isArray(value)) throw new Error("Missing save record");
  return value as Record<string, unknown>;
}

function wildfire(value: unknown) {
  return Object.fromEntries(Object.entries(record(value)).filter(([key]) => key.startsWith("Wildfire")));
}

function readWorld(value: unknown) {
  const { Singletons, Entities } = record(value);
  const singletons = record(Singletons);
  const faction = record(singletons.FactionService).Id;
  if ((faction !== "Folktails" && faction !== "IronTeeth") || !Array.isArray(Entities))
    throw new Error("Expected a base faction settlement");
  const components = new Map<string, object>();
  let population = 0, centers = 0;
  for (const entity of Entities) {
    const { Template, Id, Components } = record(entity);
    if (Template === "DistrictCenter." + faction) centers++;
    if (Template === "BeaverAdult" || Template === "BeaverChild") population++;
    const state = wildfire(Components);
    if (!Object.keys(state).length) continue;
    if (typeof Id !== "string" || components.has(Id)) throw new Error("Missing or repeated entity ID");
    components.set(Id, state);
  }
  if (!population || centers !== 1) throw new Error("Expected settlers and one district center");
  return { faction, population, components, systems: wildfire(singletons) };
}

export function comparePausedFire(before: unknown, after: unknown) {
  const world = readWorld(before);
  if (!isDeepStrictEqual(world, readWorld(after)))
    throw new Error("Settlement or Wildfire state changed during paused reload");
  const { Snapshot, FirePhaseTicks } = record(world.systems.WildfireRuntime);
  if (typeof Snapshot !== "string" || !Snapshot.startsWith("WF\t2\nOWNED\t") || !Number.isInteger(FirePhaseTicks))
    throw new Error("Missing owned field or fire phase");
  const bytes = Buffer.from(Snapshot.split("\n", 2)[1].slice(6), "base64");
  const count = bytes.readUInt32LE(100);
  if (bytes.readUInt32LE(0) !== 4 || bytes.readUInt32LE(4) !== 1 ||
      bytes.readUInt32LE(8) * bytes.readUInt32LE(12) * bytes.readUInt32LE(16) !== count ||
      bytes.length < 108 + 6 * count || bytes.readUInt32LE(104 + 2 * count) !== count)
    throw new Error("Unexpected field dimensions or format");
  let flames = 0;
  for (let i = 0; i < count; i++) if (bytes.readUInt16LE(104 + 2 * i) >>> 13) flames++;
  if (!flames) throw new Error("The checkpoint has no active fire");
  return { faction: world.faction, population: world.population, tick: bytes.readUInt32LE(20), flames };
}

function trial(name: string, reload: boolean) {
  if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(name)) throw new Error("Expected a packaged trial ID");
  const folder = join(layout.runs, name);
  requireArchivedProbe(folder);
  const probe = join(folder, "probe");
  const artifact = validateTimberbornModArtifact(probe, "Wildfire");
  const build = record(JSON.parse(readFileSync(join(folder, "steam-build.json"), "utf8")));
  const { branch, manifest } = build;
  for (const id of [build.build, manifest])
    if (typeof id !== "string" || !/^[1-9]\d*$/.test(id)) throw new Error("Missing Steam build or depot");
  if (branch !== "public" && branch !== "experimental") throw new Error("Missing Steam branch");
  const log = readFileSync(join(folder, "game.log"), "utf8");
  const target = reload ? join(saveDirectory(layout.saves, branch), name, name + ".timber") : name;
  checkPackageSession(log, artifact, target);
  const startup = checkStartup(log, target);
  if (startup.version !== build.version || startup.mod !== build.mod || startup.probes !== build.probes)
    throw new Error("Steam receipt differs from startup");
  const save = join(folder, "copy", "package.timber");
  checkPackageSave(save, artifact.manifest);
  return { save, source: join(folder, "copy", name + ".timber"), build, files: inventory(probe) };
}

function world(file: string): unknown {
  const result = Bun.spawnSync(["/usr/bin/unzip", "-p", file, "world.json"]);
  if (!result.success) throw new Error("Could not read the private save");
  return JSON.parse(result.stdout.toString());
}

if (import.meta.main) {
  const [start, restart, ...extra] = Bun.argv.slice(2);
  if (extra.length || !restart || start === restart) throw new Error("Use two distinct trial IDs, new then reload");
  const a = trial(start, false);
  const b = trial(restart, true);
  if (a.files !== b.files || !isDeepStrictEqual(a.build, b.build) || checksum(a.save) !== checksum(b.source))
    throw new Error("Expected the same Steam build, player package and untouched source save");
  console.log("Paused Wildfire state matched", a.build.branch, comparePausedFire(world(a.save), world(b.save)));
}
