// Compare a manual save from a clean New Game with its paused, independently loaded copy.
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { isDeepStrictEqual } from "node:util";
import { validateTimberbornModArtifact } from "../../release-package-validation";
import { layout } from "../forest/launch";
import { checksum, inventory, inspectArchivedProbe } from "../forest/session";
import { checkStartup, saveDirectory } from "../forest/steam";
import { checkPackageSave, checkPackageSession } from "./audit";

// This clean-install fixture uses the stock clock. FirePhaseTicks uses .NET TimeSpan ticks.
const gameTicksPerDay = 768;
const gameTickDuration = 6_000_000;
const fireStepDuration = 10_000_000;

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
  const entities = new Map<string, { template: string, wildfire: object }>();
  let population = 0, centers = 0;
  for (const entity of Entities) {
    const { Template, Id, Components } = record(entity);
    if (Template === "DistrictCenter." + faction) centers++;
    if (Template === "BeaverAdult" || Template === "BeaverChild") population++;
    if (typeof Id !== "string" || !Id || entities.has(Id)) throw new Error("Missing or repeated entity ID");
    if (typeof Template !== "string" || !Template) throw new Error("Missing entity template");
    entities.set(Id, { template: Template, wildfire: wildfire(Components) });
  }
  if (!population || centers !== 1) throw new Error("Expected settlers and one district center");
  return { faction, population, entities, systems: wildfire(singletons) };
}

export function comparePausedFire(before: unknown, after: unknown) {
  const world = readWorld(before);
  if (!isDeepStrictEqual(world, readWorld(after)))
    throw new Error("Settlement or Wildfire state changed during paused reload");
  // The stock game may truncate fractional day progress by one tick on load.
  const elapsed = nativeTick(after) - nativeTick(before);
  if (elapsed !== 0 && elapsed !== -1) throw new Error("Unexpected native clock drift during paused reload");
  const { tick, flames } = fireState(world);
  return { faction: world.faction, population: world.population, tick, flames };
}

function fireState(world: ReturnType<typeof readWorld>) {
  const { Snapshot, FirePhaseTicks: phase } = record(world.systems.WildfireRuntime);
  if (typeof Snapshot !== "string" || !Snapshot.startsWith("WF\t2\nOWNED\t") ||
      typeof phase !== "number" || !Number.isInteger(phase) || phase < 0 || phase >= fireStepDuration)
    throw new Error("Missing owned field or fire phase");
  const bytes = Buffer.from(Snapshot.split("\n", 2)[1].slice(6), "base64");
  const { count, cells, transport, targets, slots } = fieldPlanes(bytes);
  const burning: number[] = [];
  let fuel = 0, smoke = 0;
  for (let i = 0; i < count; i++) {
    const cell = cells.readUInt16LE(2 * i);
    fuel += cell & 15;
    // As in FlameExposure, the final flash on exhausted fuel is not a sustained fire.
    if ((cell >>> 13) && (cell & 15)) burning.push(i);
    if (transport[4 * i] & 0x38) smoke++;
  }
  if (!burning.length) throw new Error("The checkpoint has no active fire");
  return { tick: bytes.readUInt32LE(20), phase, flames: burning.length, fuel, smoke, burning,
    fuelAt: (i: number) => cells.readUInt16LE(2 * i) & 15,
    targetAt: (i: number) => targets.readUInt32LE(4 * i),
    slotAt: (i: number) => slots.readUInt32LE(4 * i),
    grid: bytes.subarray(8, 20), seed: bytes.readUInt32LE(24) };
}

// Read only the field prefix of TimberbornOwnedMaterialCodec. Bit 8 adds
// ignition flags to later commands, without changing the material planes.
function fieldPlanes(bytes: Buffer) {
  if (bytes.length < 100 || ![4, 4 | 256].includes(bytes.readUInt32LE(0)) || bytes.readUInt32LE(4) !== 1)
    throw new Error("Unexpected field format");
  const count = bytes.readUInt32LE(8) * bytes.readUInt32LE(12) * bytes.readUInt32LE(16);
  let offset = 100;
  function plane(width: number) {
    const start = offset + 4;
    const end = start + count * width;
    if (!count || end > bytes.length || bytes.readUInt32LE(offset) !== count)
      throw new Error("Unexpected field dimensions or truncated plane");
    offset = end;
    return bytes.subarray(start, end);
  }
  const cells = plane(2);
  const transport = plane(4);
  plane(4); // Companion material.
  const targets = plane(4);
  const slots = plane(4);
  return { count, cells, transport, targets, slots };
}

function nativeTick(world: unknown) {
  const { DayNightCycle } = record(record(world).Singletons);
  const { DayNumber, DayProgress } = record(DayNightCycle);
  if (typeof DayNumber !== "number" || typeof DayProgress !== "number" ||
      !Number.isSafeInteger(DayNumber) || DayNumber < 0 || !(DayProgress >= 0 && DayProgress < 1))
    throw new Error("Invalid day clock");
  return Math.round((DayNumber + DayProgress) * gameTicksPerDay);
}

// Both samples come from the reload session. This excludes native day rounding on load.
export function checkContinuedFire(paused: unknown, later: unknown) {
  const a = readWorld(paused), b = readWorld(later);
  const start = fireState(a), end = fireState(b);
  if (a.faction !== b.faction || !start.grid.equals(end.grid) || start.seed !== end.seed)
    throw new Error("Unexpected settlement or field");
  const elapsed = nativeTick(later) - nativeTick(paused);
  const steps = end.tick - start.tick;
  if (steps <= 0 || steps * fireStepDuration + end.phase - start.phase !== elapsed * gameTickDuration)
    throw new Error("Fire did not advance with the native clock");
  // A cleared tree or a different footprint slot can leave less fuel
  // at the same coordinates without the fire consuming the original fuel.
  const spent = start.burning.some(i =>
    start.targetAt(i) !== 0 && start.targetAt(i) === end.targetAt(i) &&
    start.slotAt(i) !== 0 && start.slotAt(i) === end.slotAt(i) &&
    end.fuelAt(i) < start.fuelAt(i));
  if (!spent) throw new Error("Expected local fuel loss on the original burning material");
  if (end.fuel >= start.fuel) throw new Error("Local loss confirmed, but total fuel did not fall");
  if (!end.smoke) throw new Error("Expected smoke after resuming");
  return { nativeTicks: elapsed, steps, fuelDecrease: start.fuel - end.fuel, smokeCells: end.smoke };
}

function trial(name: string, reload: boolean, continued = false) {
  if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(name)) throw new Error("Expected a packaged trial ID");
  const folder = join(layout.runs, name);
  const { artifact, files } = inspectArchivedProbe(folder, probe => ({
    artifact: validateTimberbornModArtifact(probe, "Wildfire"), files: inventory(probe),
  }));
  const build = record(JSON.parse(readFileSync(join(folder, "steam-build.json"), "utf8")));
  const { branch, manifest } = build;
  for (const id of [build.build, manifest])
    if (typeof id !== "string" || !/^[1-9]\d*$/.test(id)) throw new Error("Missing Steam build or depot");
  if (branch !== "public" && branch !== "experimental") throw new Error("Missing Steam branch");
  const log = readFileSync(join(folder, "game.log"), "utf8");
  const target = reload ? join(saveDirectory(layout.saves, branch), name, name + ".timber") : name;
  checkPackageSession(log, artifact, target, continued);
  const startup = checkStartup(log, target);
  if (startup.version !== build.version || startup.mod !== build.mod || startup.probes !== build.probes)
    throw new Error("Steam receipt differs from startup");
  const save = join(folder, "copy", "package.timber");
  checkPackageSave(save, artifact.manifest);
  const later = join(folder, "copy", "later.timber");
  if (continued) checkPackageSave(later, artifact.manifest);
  return { save, later, source: join(folder, "copy", name + ".timber"), build, files };
}

function world(file: string): unknown {
  const result = Bun.spawnSync(["/usr/bin/unzip", "-p", file, "world.json"]);
  if (!result.success) throw new Error("Could not read the private save");
  return JSON.parse(result.stdout.toString());
}

if (import.meta.main) {
  const [start, restart, ...extra] = Bun.argv.slice(2);
  const continued = extra.length === 1 && extra[0] === "--continued";
  if (!restart || start === restart || (extra.length && !continued))
    throw new Error("Use two distinct trial IDs, new then reload, optionally followed by --continued");
  const a = trial(start, false);
  const b = trial(restart, true, continued);
  if (a.files !== b.files || !isDeepStrictEqual(a.build, b.build) || checksum(a.save) !== checksum(b.source))
    throw new Error("Expected the same Steam build, player package and untouched source save");
  const paused = world(b.save);
  console.log("Paused Wildfire state matched", a.build.branch, comparePausedFire(world(a.save), paused));
  if (continued) console.log("Fire after resuming", checkContinuedFire(paused, world(b.later)));
}
