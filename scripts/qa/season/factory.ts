import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length)
  throw new Error("Expected a private midgame trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
await watchRecovery(previous, join(previous, "copy", parent + ".timber"),
  "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b", "factory", "start", 454, "factory.py");
