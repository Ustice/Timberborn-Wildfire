import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, action, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || (action && action !== "resume") || extra.length ||
    !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected a packaged build, a midgame trial and optional resume");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
if (action === "resume") {
  if (readFileSync(join(previous, "thorns"), "utf8") !== "clear")
    throw new Error("Resume needs the working checkpoint from the first thorn trial");
  const work = join(previous, "working.timber");
  await watchRecovery(previous, work, checksum(work), "thorns", "resume", 453, "thorns.py");
} else await withPrivateFixture("thorns.py", "prepare", join(previous, "copy", parent + ".timber"),
  source => watchRecovery(previous, source, checksum(source), "thorns", "clear", 453, "thorns.py"));
