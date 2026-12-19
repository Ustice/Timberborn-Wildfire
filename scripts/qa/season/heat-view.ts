import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const parent = Bun.argv[2];
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected the archived fire trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
if (Bun.argv[3] === "plume") {
  await watchRecovery(previous, join(previous, "fire-607.timber"),
    "642dbb4ee7f5a5657f6f9ce2b85a0fba1eda6ce21826dc66ce3b2f07dbcd0bdf",
    "heat-view", "plume", 217, "heat-view.py");
} else await watchRecovery(previous, join(previous, "fire-16420.timber"),
  "025dcccb7672a89238418802b16bf368f12cb683591f04f728e0dccfdf65c9c8",
  "heat-view", "air", 81, "heat-view.py");
