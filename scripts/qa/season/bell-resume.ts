import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, option, ...extra] = Bun.argv.slice(2);
if (extra.length || (option !== undefined && option !== "--spread"))
  throw new Error("Expected a crossing trial and optional --spread");
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected a completed crossing trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
if (readFileSync(join(previous, "district"), "utf8") !== "prepared" ||
    readFileSync(join(previous, "pond"), "utf8") !== "crossing")
  throw new Error("Use a prepared crossing with water");
if (option === "--spread") {
  const ignition = join(previous, "fire-16320.timber");
  const original = checksum(ignition);
  if (!/^[a-f0-9]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
    throw new Error("Pin the comparison shader for the crossing trial");
  await withPrivateFixture("bell_spread.py", "prepare", ignition, async source => {
    await watchRecovery(previous, source, checksum(source), "bell-spread", "seeded", 81, "bell_spread.py", probe => {
      writeFileSync(join(probe, "..", "district"), "rejoin", { flag: "wx" });
      markers(probe, "16320");
    });
  });
  if (checksum(ignition) !== original) throw new Error("Archived ignition changed");
} else {
  const source = join(previous, "fire-16330.timber");
  await watchRecovery(previous, source, checksum(source), "district", "rejoin", 81, "bell_resume.py",
    probe => markers(probe, "16330"));
}

function markers(probe: string, incident: string) {
  for (const [name, value] of Object.entries({ incident, "bell-watch": "1", "hold-wind": "81.25" }))
    writeFileSync(join(probe, "..", name), value, { flag: "wx" });
}
