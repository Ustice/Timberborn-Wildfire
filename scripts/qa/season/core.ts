import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, action, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || (action && action !== "resume") || extra.length)
  throw new Error("Expected an archived Diorama trial and optional resume");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
if (action === "resume") {
  if (readFileSync(join(previous, "demolition"), "utf8") !== "core")
    throw new Error("Expected an archived core trial");
  const point = join(previous, "sample-2.timber");
  await watchRecovery(previous, point, checksum(point), "demolition", "resume", 82, "core.py");
} else await withPrivateFixture("core.py", "prepare", join(previous, "copy", parent + ".timber"),
  source => watchRecovery(previous, source, checksum(source), "demolition", "core", 82, "core.py"));
