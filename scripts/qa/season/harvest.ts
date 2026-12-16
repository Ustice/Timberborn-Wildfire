import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || !/^(?:(harvest|farm)-(burn|control|resume)|grain-(spark|dry))$/.test(mode ?? "") ||
    extra.length || !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Expected a private trial, harvest or farm with -burn, -control or -resume, or grain-spark or grain-dry, and a pinned player kit");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const farm = mode.startsWith("farm-");
const resume = mode.endsWith("-resume");
const seal = farm ? "079fa0beb546e40b3ddbdcddc1c68b6d695b963033d714d7d67f0298b1796879"
  : "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b";
if (resume && (readFileSync(join(previous, "factory-day"), "utf8") !== mode.replace("resume", "burn") ||
    !readFileSync(join(previous, "game.log"), "utf8").includes("HARVEST finished")))
  throw new Error("Use a completed burn with the same harvest fixture");
const original = !resume && farm ? join(previous, "ripe.timber") : join(previous, "copy", parent + ".timber");
if (checksum(original) !== seal) throw new Error("Wrong harvest fixture");
const source = resume ? join(previous, "spent.timber") : original;
await watchRecovery(previous, source, checksum(source), "factory-day", mode, farm ? 222 : 453, "harvest.py");
