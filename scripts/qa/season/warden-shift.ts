import { writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";
import { needsWardenBundle } from "./recovery-build";

const [parent, requested = "watch", ...extra] = Bun.argv.slice(2);
const inspectTank = requested === "tank";
const inspectPosts = requested === "posts";
const mode = inspectTank || inspectPosts ? "empty" : requested;
if (needsWardenBundle(mode) && !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Pin the player compute bundle for the Warden check");
const modes = ["watch", "day", "night", "idle", "late", "late-empty", "late-extra", "late-reopen", "standby", "resume", "empty", "closure-before", "closure"];
if (extra.length || !modes.includes(mode)) throw new Error("Expected " + [...modes, "tank", "posts"].join(", "));
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "")) throw new Error("Expected archived Warden trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const [file, seal] = mode === "resume"
  ? ["before-alarm.timber", "d75b9bfb11218b105795d518241a1780d901e99697f14e63d7d6b781c2ca825b"]
  : ["fire-797.timber", "1d9211f9965d4a53dab27f2be6a8e4d052324e11f701c02ecc60d1c8c1d1ecaa"];
await watchRecovery(previous, join(previous, file), seal, "warden-shift", mode, 217, "warden-shift.py", probe => {
  if (inspectPosts) writeFileSync(join(dirname(probe), "warden-posts"), "1");
  if (inspectTank) writeFileSync(join(dirname(probe), "warden-tank"), "1");
});
