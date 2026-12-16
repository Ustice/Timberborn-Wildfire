import { join } from "node:path";
import { readFileSync } from "node:fs";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, mode = "start", ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || !["start", "resume"].includes(mode))
  throw new Error("Expected a completed trial ID and start or resume");
if (!Bun.env.WILDFIRE_QA_PACKAGE) throw new Error("Use an extracted player package");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const run = (source: string) => watchRecovery(previous, source, checksum(source), "tank", mode, 454, "tank.py");
if (mode === "resume") {
  if (readFileSync(join(previous, "tank"), "utf8") !== "start") throw new Error("Expected an original tank run");
  await run(join(previous, "paid.timber"));
} else {
  await withPrivateFixture("tank.py", "prepare", join(previous, "copy", parent + ".timber"), run);
}
