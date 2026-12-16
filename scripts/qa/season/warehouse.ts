import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [id, action, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(id ?? "") || (action && action !== "shaft") || extra.length || !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected an archived warehouse trial and a pinned player package");
const previous = join(layout.runs, id);
requireArchivedProbe(previous);
const source = join(previous, "end.timber");
const log = readFileSync(join(previous, "game.log"), "utf8");
if (action === "shaft") {
  if (readFileSync(join(previous, "warehouse"), "utf8") !== "paper-dry" || !log.includes("SEASON finished day=454"))
    throw new Error("Expected the cooled warehouse district without a pond");
  await watchRecovery(previous, source, checksum(source), "shaft", "rebuild", 455, "shaft.py");
} else {
  const mode = readFileSync(join(previous, "factory-day"), "utf8");
  if (!/^paper(-[a-z]+)?$/.test(mode) || !log.includes("SEASON finished day=453"))
    throw new Error("Use a completed day 452 warehouse observation");
  await watchRecovery(previous, source, checksum(source), "warehouse", mode, 454, "warehouse.py");
}
