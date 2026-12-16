import { writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [basin, policy, ...extra] = Bun.argv.slice(2);
const policies = basin === "wet" ? ["on", "off", "filters"] : ["on", "off"];
if (extra.length || (basin !== "dry" && basin !== "wet") || !policies.includes(policy))
  throw new Error("Expected wet or dry with on or off, or wet filters");
if (!/^[a-f0-9]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
  throw new Error("Pin the comparison shader for the Fire Bell trial");
const archived = basin === "wet" ? "5830a60a1faa48c6a693d240de2f8d9e" : "9be2445b9c5841009e3367f30232c089";
const previous = join(layout.runs, "QA-Wildfire-" + archived);
requireArchivedProbe(previous);
const source = join(previous, "fire-16320.timber");
const original = checksum(source);
const mode = basin + "-" + policy;
await withPrivateFixture("bell_backup.py", mode, source, async fixture => {
  await watchRecovery(previous, fixture, checksum(fixture), "bell-backup", mode, 81, "bell_backup.py", probe => {
    const flags = { incident: "16320", district: "rejoin", "bell-watch": "1", "hold-wind": "81.25" };
    for (const [name, value] of Object.entries(flags))
      writeFileSync(join(probe, "..", name), value, { flag: "wx" });
  });
});
if (checksum(source) !== original) throw new Error("Archived ignition changed");
