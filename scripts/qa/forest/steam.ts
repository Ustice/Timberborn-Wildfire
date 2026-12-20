import { dirname, join } from "node:path";
import { worldSession } from "./world-session";

export type Branch = "public" | "experimental";

export function saveDirectory(experimental: string, branch?: Branch) {
  return branch === "public" ? join(dirname(experimental), "Saves") : experimental;
}

// Only keep the installed build and Mac depot. The full Steam manifest
// contains private account data and must never be copied into test reports.
export function installedBuild(text: string, requested: string) {
  if (requested !== "public" && requested !== "experimental")
    throw new Error("Expected public or experimental for the Steam test");
  function one(key: string, input = text) {
    const matches = [...input.matchAll(new RegExp('^\\s*"' + key + '"\\s+"([^"]+)"\\s*$', "gim"))];
    if (matches.length !== 1) throw new Error("Expected one Steam " + key);
    return matches[0][1];
  }
  if (one("appid") !== "1062090" || one("StateFlags") !== "4" || one("UpdateResult") !== "0")
    throw new Error("Timberborn is not fully installed");
  const branches = ["UserConfig", "MountedConfig"].map(key => {
    const block = text.match(new RegExp('"' + key + '"\\s*\\{([^{}]*)\\}', "i"))?.[1];
    if (block === undefined) throw new Error("Missing Steam " + key);
    return /"BetaKey"/i.test(block) ? one("BetaKey", block) : "public";
  });
  if (branches.some(branch => branch !== requested))
    throw new Error("Steam selection and mounted game must both match " + requested);
  const build = one("buildid");
  const depot = text.match(/"InstalledDepots"\s*\{\s*"1062092"\s*\{([^{}]*)\}/i)?.[1];
  if (!depot) throw new Error("Missing Mac depot");
  const manifest = one("manifest", depot);
  if (![build, manifest].every(x => /^[1-9]\d*$/.test(x))) throw new Error("Invalid Steam build or manifest");
  return { branch: requested, build, manifest } as const;
}

// Pin the Mac release catalog independently of the summary. A duplicate
// success must never substitute for a missing check in a branch comparison.
function checkCompatibility(session: string[]) {
  const required = new Set(["map_size_terrain_size", "map_size_terrain_size_2d", "terrain_heights_in_cell",
    "unity_compute_shader_support", "compute_shader_bundle"]);
  const optional = new Set(["block_service_component_lookup", "pausable_building_paused",
    "pausable_building_pause", "quick_notification_warning", "diagnostic_asset_bundle"]);
  const prefix = "wildfire_timberborn_compatibility_probe_";
  const summaries = session.filter(line => line.startsWith(prefix + "summary "));
  const count = (n: number) => n + "/" + n;
  const expected = prefix + "summary status=compatible degraded=false required_passed=" + count(required.size)
    + " optional_passed=" + count(optional.size) + " degraded_features=none";
  if (summaries.length !== 1 || summaries[0] !== expected)
    throw new Error("Missing or degraded Wildfire compatibility summary");

  const resultPrefix = prefix + "result ";
  const results = session.filter(line => line.startsWith(resultPrefix));
  for (const line of results) {
    const match = /^probe=(\S+) required=(true|false) status=passed degraded=false /.exec(line.slice(resultPrefix.length));
    if (!match) throw new Error("Malformed or degraded Wildfire compatibility check");
    const [, name, role] = match;
    const remaining = role === "true" ? required : optional;
    if (!remaining.delete(name)) throw new Error("Unexpected or repeated Wildfire compatibility check");
  }
  if (required.size || optional.size)
    throw new Error("Missing Wildfire compatibility checks " + [...required, ...optional].join(", "));
  return results.length;
}

// Unity can log the same DLL twice. Never include log lines or paths in the error.
function checkAssemblyLoads(log: string, listed: boolean) {
  const failures = log.match(/^(?:Loading assembly failed:|Failed loading assembly)\s.*$/gm);
  if (!failures) return;
  const files = new Set<string>();
  const invalid = new Set<string>();
  for (const line of failures) {
    const name = /(?:^|[/" ])Managed\/([^"/]+\.dll)(?=["\s]|$)/i.exec(line)?.[1]?.toLowerCase();
    if (!name) continue;
    files.add(name);
    if (line.includes("File does not contain a valid CIL image")) invalid.add(name);
  }
  const counts = files.size ? " (" + files.size + " distinct managed DLL" + (files.size === 1 ? "" : "s")
    + ", " + invalid.size + " invalid CIL image" + (invalid.size === 1 ? "" : "s") + ")" : "";
  throw new Error("Game assembly load failed" + counts + "." + (listed ? "" : " No Wildfire version reported."));
}

export function checkStartup(log: string, target: string) {
  const versions = [...log.matchAll(/^Starting game version (\S+)/gm)];
  const mods = [...log.matchAll(/^- Wildfire \(v([^)\r\n]+)\)\r?$/gm)];
  checkAssemblyLoads(log, mods.length > 0);
  if (versions.length > 1 || mods.length > 1) throw new Error("Multiple game or Wildfire version entries");
  const version = versions[0]?.[1];
  const mod = mods[0]?.[1];
  if (!version) throw new Error("Timberborn did not report its game version");
  if (!mod) throw new Error("Timberborn " + version + " started but did not report a Wildfire version");
  const session = worldSession(log.replaceAll("\r\n", "\n"), target).split("\n");
  const probes = checkCompatibility(session);
  if (!session.some(line => line.startsWith("wildfire_timberborn_runtime_ready ") &&
      line.includes(" compatibility_probe_status=compatible degraded_features=none")) ||
      !session.some(line => line.startsWith("wildfire_timberborn_runtime_initialize_completed status=ready ")))
    throw new Error("Missing compatible runtime initialization");
  return { version, mod, probes };
}

// The control deliberately replaces Wildfire with the recorder. Accept it
// only when the caller explicitly staged that control and it ran alone.
export function checkRecorderStartup(log: string, target: string) {
  checkAssemblyLoads(log, false);
  const text = log.replaceAll("\r\n", "\n");
  const versions = [...text.matchAll(/^Starting game version (\S+)/gm)];
  if (versions.length !== 1) throw new Error("Expected one game version");
  const lists = [...text.matchAll(/^Modded: true[^\n]*\n((?:- [^\n]+(?:\n|$))+)/gm)];
  const recorder = lists.length === 1 && /^- Frame Recorder \(v(\d+(?:\.\d+){3})\)$/.exec(lists[0][1].trim());
  if (!recorder || /^wildfire_|^BASELINE failed|Exception:|Shader error/m.test(text))
    throw new Error("Expected an isolated Frame Recorder run");
  const session = worldSession(text, target);
  const events = session.match(/^BASELINE (?:start|complete) .*$/gm) ?? [];
  if (events.length !== 2 || !events[0].startsWith("BASELINE start ") ||
      !/^BASELINE complete ticks=[1-9]\d* frames=[1-9]\d*$/.test(events[1]))
    throw new Error("Expected one completed recording");
  return { version: versions[0][1], recorder: recorder[1] };
}
