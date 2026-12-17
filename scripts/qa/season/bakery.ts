import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length ||
    !["working", "paused", "full", "dry", "water", "recovery", "production"].includes(mode) || !/^[0-9a-f]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
  throw new Error("Expected a private Bakery trial, supported mode and pinned shader");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const run = (source: string) => watchRecovery(previous, source, checksum(source), "bakery", mode, 453, "bakery.py");
if (mode === "recovery" || mode === "production") {
  const prior = mode === "recovery" ? "water" : "recovery";
  if (readFileSync(join(previous, "bakery"), "utf8") !== prior) throw new Error("Expected the " + prior + " Bakery trial");
  const source = join(previous, mode === "recovery" ? "end.timber" : "ordered.timber");
  await watchRecovery(previous, source, checksum(source), "bakery", mode, 454, "bakery_recovery.py");
} else if (mode === "water" || mode === "dry") {
  if (readFileSync(join(previous, "bakery"), "utf8") !== "working") throw new Error("Expected the working Bakery trial");
  await run(join(previous, "roll.timber"));
} else {
  await withPrivateFixture("bakery.py", "prepare", join(previous, "opening.timber"), run);
}
