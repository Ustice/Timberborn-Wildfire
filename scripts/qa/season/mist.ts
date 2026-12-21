import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode] = Bun.argv.slice(2);
const setup = mode === "street" || mode === "reserve" || mode === "raised";
const returning = ["carry", "return-clear", "return-smoke"].includes(mode);
const refill = returning || mode === "refill" || mode === "hold";
const circuit = ["automatic", "manual", "recall"].includes(mode);
const paid = ["reload", "shift", "shift-light"].includes(mode);
const recovery = mode === "sweep" || mode === "clogged";
const repeat = circuit || mode === "reserved" || mode === "limited" || mode === "open";
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent) || !(setup || refill || repeat || recovery || paid || mode === "builders") ||
    !Bun.env.WILDFIRE_QA_PACKAGE || !Bun.env.WILDFIRE_GROVE_SHADER_SHA256)
  throw new Error("Supply archived trial, mist mode (see season README) and a pinned local package");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);

function checkpoint() {
  if (setup) return "opening.timber";
  const origin = readFileSync(join(previous, "mist"), "utf8");
  if (returning) {
    if (origin !== "refill") throw new Error("Use the operator’s loaded return trip");
    return "carrying.timber";
  }
  if (recovery) {
    if (origin !== "manual") throw new Error("Expected the saturated street after two plumes");
    return "final.timber";
  }
  if (paid) {
    if (origin !== "street" && origin !== "reserve") throw new Error("Expected paid spray");
    return "paid.timber";
  }
  if (repeat && origin === "builders") {
    if (Bun.env.WILDFIRE_TRAFFIC !== "1") throw new Error("Record the builders crossing");
    return "haul.timber";
  }
  if (circuit) throw new Error("The sensor trial needs a builders checkpoint");
  if (origin !== "reload") throw new Error("Expected expired spray");
  return "after.timber";
}

const file = join(previous, checkpoint());
const seal = setup ? "8ca7fb47544175f1838c11c927b41e27dc777aa78eb5224828ae623589fa78ea" : checksum(file);

await watchRecovery(previous, file, seal, "mist", mode, 81, "mist.py");
