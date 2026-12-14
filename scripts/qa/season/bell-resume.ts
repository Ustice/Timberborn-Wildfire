import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const parent = Bun.argv[2];
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected a completed crossing trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
if (readFileSync(join(previous, "district"), "utf8") !== "prepared" ||
    readFileSync(join(previous, "pond"), "utf8") !== "crossing")
  throw new Error("Use a prepared crossing with water");
const source = join(previous, "fire-16330.timber");
await watchRecovery(previous, source, checksum(source), "district", "rejoin", 81, "bell_resume.py", probe => {
  for (const [name, value] of Object.entries({ incident: "16330", "bell-watch": "1", "hold-wind": "81.25" }))
    writeFileSync(join(probe, "..", name), value, { flag: "wx" });
});
