import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode] = Bun.argv.slice(2);
const reload = mode === "reload-fire";
const direction = mode === "reload-updraft" || mode === "reload-level";
const circuit = reload || ["auto-wide", "taint-wide", "fixed-wide",
  "auto-fire", "high-fire", "fixed-fire", "pulse-fire"].includes(mode);
const wide = mode === "run-wide" || mode === "stop-wide";
const fire = ["run-fire", "stop-fire", "run-near", "stop-near"].includes(mode);
const crossing = wide || fire || ["run", "stop", "run-clean", "stop-clean"].includes(mode);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent) || !(crossing || circuit || direction || ["updraft", "wheel", "blocked", "builders", "share", "resume", "wire"].includes(mode)) ||
    !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Supply archived trial, fan mode (see season README) and a pinned local player package");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const fresh = mode === "wheel" || mode === "blocked" || mode === "share" || mode === "wire";

function checkpoint() {
  if (fresh) return { file: "opening.timber" };
  if (direction) return { file: "vertical.timber", origin: "updraft" };
  if (reload) return { file: "pulse.timber", origin: "pulse-fire" };
  if (mode === "resume") return { file: "partial.timber", origin: "share" };
  return { file: "ready.timber", origin: circuit ? "wire" : "wheel" };
}

const input = checkpoint();
if (circuit && Bun.env.WILDFIRE_TRAFFIC !== "1") throw new Error("Record the circuit crossing");
if (input.origin) {
  const origin = readFileSync(join(previous, "fan"), "utf8");
  if ((wide || fire) && origin !== "builders") throw new Error("Use the builders checkpoint for this plume");
  if (crossing && origin === "builders") {
    if (Bun.env.WILDFIRE_TRAFFIC !== "1") throw new Error("Record the builders crossing");
  } else if (origin !== input.origin) throw new Error(`Expected a ${input.origin} checkpoint for ${mode}`);
}
const file = join(previous, input.file);
const seal = fresh ? "8061bdafd89144e3ecff864e5ec3b09fcc4e72bf0c3660e386be96a493017947" : checksum(file);
await watchRecovery(previous, file, seal, "fan", mode, 217, reload ? "fan_reload.py" : "fan.py", probe => {
  const receipt = "player-package.json";
  if (!fresh && checksum(join(previous, receipt)) !== checksum(join(probe, "..", receipt)))
    throw new Error("Restart with the same fan package");
});
