import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode = "watch", ...extra] = Bun.argv.slice(2);
if (extra.length || !["watch", "day", "night"].includes(mode)) throw new Error("Expected watch, day or night");
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected archived Warden trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
await watchRecovery(previous, join(previous, "fire-797.timber"),
  "1d9211f9965d4a53dab27f2be6a8e4d052324e11f701c02ecc60d1c8c1d1ecaa",
  "warden-shift", mode, 217, "warden-shift.py");
