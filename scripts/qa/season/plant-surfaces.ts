import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, ...extra] = Bun.argv.slice(2);
if (extra.length || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected the Waterfalls dawn trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
await watchRecovery(previous, join(previous, "end.timber"),
  "f342ca512341e90f3c3eb903482a6ea864a6704b5114a6a8e3046dae9ddfc333",
  "plant-surfaces", "pine", 3, "plant-surfaces.py");
