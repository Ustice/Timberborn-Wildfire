import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent) || !["wheel", "share", "resume", "run", "stop", "run-clean", "stop-clean"].includes(mode) ||
    !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Supply archived trial, wheel, share, resume, run or stop (optionally -clean) and a pinned local player package");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const fresh = mode === "wheel" || mode === "share";
const expected = mode === "resume" ? "share" : "wheel";
if (!fresh && readFileSync(join(previous, "fan"), "utf8") !== expected)
  throw new Error(`Expected a ${expected} checkpoint for ${mode}`);
const file = join(previous, fresh ? "opening.timber" : mode === "resume" ? "partial.timber" : "ready.timber");
const seal = fresh ? "8061bdafd89144e3ecff864e5ec3b09fcc4e72bf0c3660e386be96a493017947" : checksum(file);
await watchRecovery(previous, file, seal, "fan", mode, 217, "fan.py", probe => {
  const receipt = "player-package.json";
  if (!fresh && checksum(join(previous, receipt)) !== checksum(join(probe, "..", receipt)))
    throw new Error("Restart with the same fan package");
});
