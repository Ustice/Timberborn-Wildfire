import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if (extra.length || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent) || !["setup", "spray", "hold", "tank", "recall"].includes(mode)
    || !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Expected parent trial, setup/spray/hold/tank/recall and pinned package");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const setup = mode === "setup";
const recall = mode === "recall";
if (!setup && readFileSync(join(previous, "mist"), "utf8") !== (recall ? "hill-spray" : "hill-setup"))
  throw new Error(recall ? "Use the completed shore response" : "Use the stocked hillside tower");
const source = join(previous, setup ? "built.timber" : recall ? "end.timber" : "ready.timber");
const opening = "2b3513ed2c6e579b7c1fa1208e7563df62442a181c23001d5d5f9ee5d29ee2a2";
async function run(file: string) {
  await watchRecovery(previous, file, setup ? opening : checksum(file), "mist", "hill-" + mode, 81, "hill.py", probe => {
    if (!setup) writeFileSync(join(probe, "..", "bell-backup"), recall ? "resume-dry" : "dry-on", { flag: "wx" });
  });
}

if (mode === "tank") await withPrivateFixture("hill.py", "pollute", source, run);
else await run(source);
