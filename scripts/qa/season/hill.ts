import { readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
const modes = ["setup", "spray", "hold", "tank", "recall", "settle", "route", "route-tank"];
if (extra.length || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent) || !modes.includes(mode)
    || !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error(`Expected parent trial, ${modes.join("/")} and pinned package`);
if (mode.startsWith("route") && Bun.env.WILDFIRE_TRAFFIC !== "1")
  throw new Error("Record the tower operator with WILDFIRE_TRAFFIC=1");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const setup = mode === "setup";
const recall = mode === "recall" || mode === "settle";
const expected = mode === "settle" ? ["hill-recall"] : recall ? ["hill-spray", "hill-hold"] : ["hill-setup"];
if (!setup && !expected.includes(readFileSync(join(previous, "mist"), "utf8")))
  throw new Error("Use a completed " + expected.join(" or ") + " trial");
const source = join(previous, setup ? "built.timber" : recall ? "end.timber" : "ready.timber");
if (recall) {
  const check = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "hill.py"), "opening", source, mode],
    { stderr: "inherit" });
  if (!check.success) throw new Error("Check the stored water and unused buckets before launching");
}
const opening = "2b3513ed2c6e579b7c1fa1208e7563df62442a181c23001d5d5f9ee5d29ee2a2";
async function run(file: string) {
  await watchRecovery(previous, file, setup ? opening : checksum(file), "mist", "hill-" + mode, 81, "hill.py", probe => {
    if (recall) writeFileSync(join(probe, "..", "return-steps.txt"), "", { flag: "wx" });
    if (!setup) writeFileSync(join(probe, "..", "bell-backup"), recall ? "resume-dry" : "hill-stores", { flag: "wx" });
  });
}

if (mode === "tank" || mode === "route-tank") await withPrivateFixture("hill.py", "pollute", source, run);
else await run(source);
