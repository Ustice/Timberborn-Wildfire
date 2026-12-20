import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
const modes = ["build", "run", "stop", "across", "across-run", "across-stop", "across-water", "across-foam"];
if (extra.length || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent) ||
    !modes.includes(mode) || !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Expected an archived Warden trial, a ventilation trial mode and pinned player package");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const setup = mode === "build" || mode === "across";
const expected = mode.startsWith("across-") ? "vent-across" : "vent-build";
if (!setup && readFileSync(join(previous, "fan"), "utf8") !== expected)
  throw new Error("Expected a powered Warden approach");
const source = join(previous, setup ? "fire-797.timber" : "ready.timber");
async function run(file: string) {
  await watchRecovery(previous, file, checksum(file), "fan", "vent-" + mode, 217, "vent.py", probe => {
    const receipt = "player-package.json";
    if (!setup && checksum(join(previous, receipt)) !== checksum(join(probe, "..", receipt)))
      throw new Error("Restart with the same Warden and fan package");
  });
}
if (setup) await withPrivateFixture("vent.py", "calm", source, run);
else await run(source);
