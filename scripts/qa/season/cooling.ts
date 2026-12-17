import { writeFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import inputs from "./cooling-inputs.json";
import { watchRecovery } from "./recovery";

const [parent, mode, option, reference, ...extra] = Bun.argv.slice(2);
const input = inputs.find(row => row.mode === mode);
const trial = /^QA-Wildfire-[a-f0-9]{32}$/;
if (!trial.test(parent ?? "") || !input || extra.length)
  throw new Error("Expected the archived Waterfalls trial and one of " + inputs.map(row => row.mode).join(", "));
const upgrading = option === "--upgrade";
if (upgrading) {
  if (!input.manual || !trial.test(reference ?? ""))
    throw new Error("An upgrade needs a manual continuation and a completed trial with the new package");
} else if (reference !== undefined || (option !== undefined &&
    (mode !== "it-spread" || !/^(active|paused)(-gap|-ring)?$/.test(option)))) {
  throw new Error("Only it-spread accepts active or paused with an optional -gap or -ring");
}

const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const copy = join(previous, "copy");
if (input.manual && checksum(join(copy, "later.timber")) !== input.manual)
  throw new Error("Expected the matching manual continuation");

// Normally the same trial pins both the save and the compute bundle. An
// upgrade retains the old manual checkpoint, and independently pins every
// player file to a second trial. The private observer can be rebuilt.
const build = upgrading ? join(layout.runs, reference) : previous;
if (upgrading) requireArchivedProbe(build);
await watchRecovery(build, join(copy, "package.timber"), input.source, "cooling", mode, 2, "cooling.py", probe => {
  if (upgrading) {
    const receipt = "player-package.json";
    if (checksum(join(build, receipt)) !== checksum(join(probe, "..", receipt)))
      throw new Error("Upgrade differs from the tested Mac package");
  } else if (option) writeFileSync(join(probe, "..", "waterfalls-post"), option, { flag: "wx" });
});
