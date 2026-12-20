import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || !["queue", "resume", "last", "last-resume"].includes(mode) || extra.length ||
    !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Expected archived trial, queue, resume, last or last-resume, and a pinned player package");

const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const last = mode.startsWith("last");
const run = (source: string) =>
  watchRecovery(previous, source, checksum(source), "ash-dawn", mode, last ? 223 : 222, last ? "ash_expiry.py" : "ash_dawn.py");
if (mode === "queue")
  await withPrivateFixture("ash_dawn.py", "prepare", join(previous, "day-220.timber"), run);
else if (mode === "last")
  await withPrivateFixture("ash_expiry.py", "prepare", join(previous, "settled.timber"), run);
else {
  if (readFileSync(join(previous, "ash-dawn"), "utf8") !== (last ? "last" : "queue")) throw new Error("Expected a queued decay");
  await run(join(previous, "queued.timber"));
}
