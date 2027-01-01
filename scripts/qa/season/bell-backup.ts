import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [basin, policy, parent, checkpoint, ...extra] = Bun.argv.slice(2);
const policies = basin === "wet" ? ["on", "off", "filters"] : ["on", "off"];
if (extra.length || (basin !== "dry" && basin !== "wet") || !policies.includes(policy))
  throw new Error("Expected wet or dry with on or off, or wet filters");
if (!/^[a-f0-9]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
  throw new Error("Pin the comparison shader for the Fire Bell trial");
if (checkpoint !== undefined && (checkpoint !== "after-throw" || basin !== "dry" || policy !== "off"))
  throw new Error("Only dry off accepts the after-throw checkpoint");
if (parent !== undefined) {
  const loaded = basin === "dry" && policy === "off";
  if ((!loaded && policy !== "filters") || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent))
    throw new Error("Only dry off and wet filters accept a previous crossing trial");
  const previous = join(layout.runs, parent);
  requireArchivedProbe(previous);
  if (readFileSync(join(previous, "bell-backup"), "utf8") !== basin + "-" + policy)
    throw new Error("Expected the same crossing and water policy");
  const tick = checkpoint ? "16360" : "16330";
  const save = join(previous, `fire-${tick}.timber`);
  if (loaded) await watch(previous, save, "resume-dry", tick, checkpoint ? "bell_after_throw.py" : "bell_dry_reload.py");
  else await watch(previous, save, "resume-filters", tick, "bell_filter_reload.py");
} else {
  await start();
}

async function start() {
  const archived = basin === "wet" ? "5830a60a1faa48c6a693d240de2f8d9e" : "9be2445b9c5841009e3367f30232c089";
  const previous = join(layout.runs, "QA-Wildfire-" + archived);
  requireArchivedProbe(previous);
  const source = join(previous, "fire-16320.timber");
  const original = checksum(source);
  const mode = basin + "-" + policy;
  await withPrivateFixture("bell_backup.py", mode, source, async fixture => {
    await watch(previous, fixture, mode, "16320", "bell_backup.py");
  });
  if (checksum(source) !== original) throw new Error("Archived ignition changed");
}

async function watch(previous: string, fixture: string, mode: string, incident: string, audit: string) {
  await watchRecovery(previous, fixture, checksum(fixture), "bell-backup", mode, 81, audit, probe => {
    const flags = { incident, district: "rejoin", "bell-watch": "checkpoints", "hold-wind": "81.25" };
    for (const [name, value] of Object.entries(flags))
      writeFileSync(join(probe, "..", name), value, { flag: "wx" });
  });
}
