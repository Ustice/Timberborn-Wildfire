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

export function checkStartup(log: string, target: string) {
  const failed = log.match(/^(?:Loading assembly failed:|Failed loading assembly) .*$/m);
  if (failed) throw new Error("Game assembly failed to load before the gameplay check");
  const version = log.match(/^Starting game version (\S+)/m)?.[1];
  const mod = log.match(/^- Wildfire \(v([^)]*)\)\r?$/m)?.[1];
  if (!version || !mod) throw new Error("Missing game or Wildfire version");
  const session = worldSession(log.replaceAll("\r\n", "\n"), target).split("\n");
  const probes = session.filter(line => line.startsWith("wildfire_timberborn_compatibility_probe_result "));
  if (!probes.length || !probes.every(line => line.includes(" status=passed degraded=false ")))
    throw new Error("Missing or degraded Wildfire compatibility checks");
  if (!session.some(line => line.startsWith("wildfire_timberborn_runtime_ready ") &&
      line.includes(" compatibility_probe_status=compatible degraded_features=none")) ||
      !session.some(line => line.startsWith("wildfire_timberborn_runtime_initialize_completed status=ready ")))
    throw new Error("Missing compatible runtime initialization");
  return { version, mod, probes: probes.length };
}
