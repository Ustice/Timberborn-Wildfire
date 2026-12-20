import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if ((mode && mode !== "scar") || extra.length || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected the Waterfalls dawn trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
if (mode === "scar") {
  await watchRecovery(previous, join(previous, "end.timber"),
    "12126d5a89348412531e80050a6d8ae55db11665c9b68fc9ec37332d808751c0",
    "plant-surfaces", "scar", 454, "scar.py");
} else await watchRecovery(previous, join(previous, "end.timber"),
  "f342ca512341e90f3c3eb903482a6ea864a6704b5114a6a8e3046dae9ddfc333",
  "plant-surfaces", "pine", 3, "plant_surfaces.py");
