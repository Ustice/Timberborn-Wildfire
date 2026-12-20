import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode = "consent", ...extra] = Bun.argv.slice(2);
if (extra.length || !["consent", "storage", "staff", "water"].includes(mode) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected the archived standby trial");
if (!/^[a-f0-9]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
  throw new Error("Pin the player shader for the Fire Bell trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
await watchRecovery(previous, join(previous, "fire-16320.timber"),
  "4d40f622c342b43b65f0ce1ea886de94bd74f0f104ac230e012cfa513260fc17",
  "bell-review", mode, 81, "bell-review.py");
