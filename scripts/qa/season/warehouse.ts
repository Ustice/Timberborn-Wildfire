import { readFileSync } from "node:fs";
import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [id, action, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(id ?? "") || (action && !["shaft", "reopen", "flow"].includes(action)) || extra.length || !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected an archived warehouse trial and a pinned player package");
const previous = join(layout.runs, id);
requireArchivedProbe(previous);
const source = join(previous, "end.timber");
const log = readFileSync(join(previous, "game.log"), "utf8");
if (action === "flow") {
  if (readFileSync(join(previous, "factory-day"), "utf8") !== "paper-flow" || !log.includes("SEASON finished day=453"))
    throw new Error("Expected a completed warehouse gate trial with a flowing checkpoint");
  const flowing = join(previous, "flowing.timber");
  await watchRecovery(previous, flowing, checksum(flowing), "warehouse", "flow", 453, "gate_restart.py");
} else if (action === "reopen") {
  if (readFileSync(join(previous, "shaft"), "utf8") !== "rebuild" ||
      !log.includes("SEASON finished day=455") || !log.includes("SHAFT replacement connected on both sides"))
    throw new Error("Expected a finished shaft in the recovered district");
  await watchRecovery(previous, source, checksum(source), "shaft", "reopen", 456, "shaft.py");
} else if (action === "shaft") {
  if (readFileSync(join(previous, "warehouse"), "utf8") !== "paper-dry" || !log.includes("SEASON finished day=454"))
    throw new Error("Expected the cooled warehouse district without a pond");
  await watchRecovery(previous, source, checksum(source), "shaft", "rebuild", 455, "shaft.py");
} else {
  const mode = readFileSync(join(previous, "factory-day"), "utf8");
  if (!/^paper(-[a-z]+)?$/.test(mode) || !log.includes("SEASON finished day=453"))
    throw new Error("Use a completed day 452 warehouse observation");
  await watchRecovery(previous, source, checksum(source), "warehouse", mode, 454, "warehouse.py");
}
