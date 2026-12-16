import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, faction] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || (faction !== "ft" && faction !== "it"))
  throw new Error("Expected the archived Waterfalls trial and ft or it");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const seal = faction === "it"
  ? "443af9c39af980edb36ce22c6448d625562933214e389b051e3d525e5d3c6eea"
  : "9d30a6209a3fa695074041fb85d4eeeb3c88f83e19ed4040e97aac85a0dbf75d";
await watchRecovery(previous, join(previous, "copy", "package.timber"), seal, "cooling", faction, 2, "cooling.py");
