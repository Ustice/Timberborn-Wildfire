import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || !["start", "resume"].includes(mode) || extra.length ||
    !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Supply the builders or runoff trial, start or resume, and a pinned player package");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const resume = mode === "resume";
if (readFileSync(join(previous, resume ? "runoff" : "fan"), "utf8") !== (resume ? "start" : "builders"))
  throw new Error("Expected the first runoff or builders checkpoint");
const source = join(previous, resume ? "removed-2.timber" : "ready.timber");
const seal = checksum(source);
const check = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "runoff.py"), "check", mode, source],
  { stdout: "inherit", stderr: "inherit" });
if (!check.success) throw new Error("Unexpected native pools or ash state");
await watchRecovery(previous, source, seal, "runoff", mode, 217, "runoff.py", probe => {
  // The Dec 20 builders save predates the runoff experiment. Only this
  // sealed input can start a new pair with a different player package.
  const builders = "cf0652ee1ac63c4847d707d9f183086cd203d11f6e407b8cca6a07d89824d239";
  if (!resume && seal === builders) return;
  if (checksum(join(previous, "player-package.json")) !== checksum(join(probe, "..", "player-package.json")))
    throw new Error("Use the same packaged build for the entire comparison");
});
