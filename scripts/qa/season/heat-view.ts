import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const parent = Bun.argv[2];
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected the archived drought trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
await watchRecovery(previous, join(previous, "fire-16420.timber"),
  "025dcccb7672a89238418802b16bf368f12cb683591f04f728e0dccfdf65c9c8",
  "heat-view", "paused", 81, "heat-view.py");
