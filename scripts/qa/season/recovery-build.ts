import { readFileSync } from "node:fs";
import { join } from "node:path";

export function needsWardenBundle(mode: string) {
  return ["day", "night", "empty", "late", "late-empty", "late-extra", "late-reopen"].includes(mode) || mode.startsWith("closure");
}

export function packagedSoap(previous: string, mode: string) {
  return mode === "chain" || mode === "supply" ||
    (mode === "paid" && ["chain", "supply"].includes(readFileSync(join(previous, "soap"), "utf8")));
}

// A comparison may pin a new shader against an archived input. A restart
// must match the parent shader even when the caller has supplied a pin.
const playerComparison = { build: "player", allowPin: true } as const;
const playerRestart = { build: "player", allowPin: false } as const;
const localComparison = { build: "local", allowPin: true } as const;
const localRestart = { build: "local", allowPin: false } as const;

const farms = new Set([
  "plots", "plots-control", "satchel-return", "satchel-blocked", "sowing", "sowing-resume", "sowing-repaint", "sowing-cancelled",
]);
const surveys = new Set([
  "ordinary", "ash-only", "mismatch", "capacity", "clearance", "stacked", "stumps", "ordinary-before", "survey", "berries", "pair",
]);

// Scenario entry points still enforce their own save, package and traffic requirements.
export function recoveryBuild(previous: string, marker: string, mode: string, env: NodeJS.ProcessEnv) {
  const kit = env.WILDFIRE_QA_PACKAGE;
  switch (marker) {
    case "fan":
    case "mist":
    case "runoff":
    case "brigade-panel":
    case "bakery":
    case "ash-loss":
    case "factory-day":
    case "bell-review":
    case "bell-backup":
      return playerComparison;
    case "thorns":
      return mode === "clear" ? playerComparison : playerRestart;
    case "cooling":
    case "warehouse":
    case "shaft":
    case "mill":
      return playerRestart;
    case "plant-surfaces":
      return mode === "scar" || mode === "pine" ? playerComparison : playerRestart;
    case "ash-dawn":
      return mode === "queue" || mode === "last" ? playerComparison : playerRestart;
    case "heat-sensor":
      if (!kit) return localRestart;
      return mode === "fresh" ? playerComparison : playerRestart;
    case "heat-view":
      return mode === "air" || mode === "plume" ? playerComparison : playerRestart;
    case "bell-spread":
      return mode === "seeded" ? playerComparison : playerRestart;
    case "tank":
      return mode === "start" ? playerComparison : playerRestart;
    case "warden-shift":
      return mode === "watch" || mode === "idle" || needsWardenBundle(mode) ? playerComparison : playerRestart;
    case "platform":
      return mode === "scorch" || mode === "scorch-finished" ? playerComparison : localRestart;
    case "collect-ash":
      if (surveys.has(mode)) return playerComparison;
      return ["ordinary-return", "survey-return", "pair-outbound", "pair-pending"].includes(mode)
        ? playerRestart : localRestart;
    case "crop":
      if (!farms.has(mode)) return localRestart;
      return kit ? playerComparison : localComparison;
    case "timber":
      return mode === "burn" ? localComparison : localRestart;
    case "factory":
      if (mode === "hold" && kit && env.WILDFIRE_SPARK_WATCH === "1") {
        if (!env.WILDFIRE_GROVE_SHADER_SHA256) throw new Error("Pin the player compute bundle for the spark panel check");
        return playerComparison;
      }
      return mode === "hold" || mode === "hold-live" ? localComparison : localRestart;
    case "soap":
      if (kit && ["check", "suds", "visitors", "herbalist"].includes(mode)) return playerComparison;
      if (packagedSoap(previous, mode)) return mode === "chain" ? playerComparison : playerRestart;
      return ["field", "batch", "mill"].includes(mode) ? localComparison : localRestart;
    default:
      return localRestart;
  }
}
