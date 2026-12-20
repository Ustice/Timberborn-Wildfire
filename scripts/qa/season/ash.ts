import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode = "flag", ...extra] = Bun.argv.slice(2);
const team = ["pair", "pair-outbound", "pair-pending"].includes(mode);
const survey = ["survey", "survey-return", "berries", "ash-only", "mismatch", "capacity", "clearance", "stacked", "stumps", "ordinary-before", "ordinary", "ordinary-return"].includes(mode);
if ((team || survey) && !Bun.env.WILDFIRE_QA_PACKAGE) throw new Error("Use a pinned Mac player package");
const cleanup = ["cleanup", "cleanup-control", "cleanup-return", "cleanup-range"].includes(mode);
if ((!team && !cleanup && !survey && !["flag", "return"].includes(mode)) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Expected an archived grove or ash trial");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const dawn = "6e41746b6a629a37c769a5d6ca4cee2bfba15703c41d9591aa640861fb062e45";
const carried = "645a2c71755979156318fb138009f8932b0e75eaed8ae50a2481c4e5c1343f1a";
const returning = mode === "return" || mode === "cleanup-return" || mode === "survey-return" || mode === "ordinary-return";
const file = join(previous, returning ? "carrying.timber" : "end.timber");
if (team) {
  const first = mode === "pair";
  if (!first && readFileSync(join(previous, "collect-ash"), "utf8") !== "pair")
    throw new Error("Expected a paired flag archive");
  const save = first ? file : join(previous, mode.slice(5) + ".timber");
  await watchRecovery(previous, save, first ? dawn : checksum(save), "collect-ash", mode, 219, "ash_team.py");
} else if (survey) {
  if (returning && readFileSync(join(previous, "collect-ash"), "utf8") !== mode.slice(0, -7))
    throw new Error("Expected an archived survey with a paid pickup");
  const audits = new Map([["clearance", "ash_clearance.py"], ["stacked", "ash_clearance.py"], ["capacity", "ash_capacity.py"], ["mismatch", "ash_mismatch.py"]]);
  const audit = audits.get(mode) ?? "ash.py";
  await watchRecovery(previous, file, returning ? checksum(file) : dawn, "collect-ash", mode, 219, audit);
} else if (cleanup) {
  if (Bun.env.WildfireStageTrace !== "true" || Bun.env.WildfireVerifyProjection === "true")
    throw new Error("The ash balance needs WildfireStageTrace=true without projection verification");
  const range = mode === "cleanup-range";
  const continuation = returning || range;
  const marker = continuation ? "collect-ash" : "tainted-oaks";
  if (readFileSync(join(previous, marker), "utf8") !== (continuation ? "cleanup" : "5"))
    throw new Error("Use a tainted oak burn or a completed cleanup trip");
  await watchRecovery(previous, file, checksum(file), "collect-ash", mode, range ? 219 : 218, "cleanup.py");
} else {
  await watchRecovery(previous, file, returning ? carried : dawn, "collect-ash", mode, 219, "ash.py");
}
