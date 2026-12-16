import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const parent = Bun.argv[2];
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected archived midgame trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
await watchRecovery(previous, join(previous, "opening.timber"),
  "65f1d2da5ec6b56f665df3e2316a24ba1a4caaee5199e56a6ba14e1bb0d7138b",
  "heat-view", "sparks", 454, "spark-finder.py");
