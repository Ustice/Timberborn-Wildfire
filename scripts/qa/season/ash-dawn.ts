import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || !["queue", "resume"].includes(mode) || extra.length ||
    !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Expected archived trial, queue or resume, and a pinned player package");

const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const run = (source: string) =>
  watchRecovery(previous, source, checksum(source), "ash-dawn", mode, 222, "ash_dawn.py");
if (mode === "queue")
  await withPrivateFixture("ash_dawn.py", "prepare", join(previous, "day-220.timber"), run);
else {
  if (readFileSync(join(previous, "ash-dawn"), "utf8") !== "queue") throw new Error("Expected a queued decay");
  await run(join(previous, "queued.timber"));
}
