import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [mode, ...extra] = Bun.argv.slice(2);
if (extra.length || !["before", "after", "find", "markers", "reserve"].includes(mode) || !/^[a-f0-9]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
  throw new Error("Use before, after, find, markers or reserve with the pinned player shader");
const previous = join(layout.runs, "QA-Wildfire-5830a60a1faa48c6a693d240de2f8d9e");
requireArchivedProbe(previous);
await watchRecovery(previous, join(previous, "fire-16330.timber"),
  "f1a2acd1ead0c480b22778731fbdb73cfd80326cc5c7078089f46bd6c3a8480e", "brigade-panel", mode, 81, "brigade_panel.py");
