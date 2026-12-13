import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
const harvest = mode === "harvest" || mode === "harvest-control";
if (!["mark", "control", "restart", "cancel", "route", "harvest", "harvest-control"].includes(mode) ||
    !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") ||
    extra.length || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Expected the archived day 219 trial and mark, control, restart, cancel, route, harvest or harvest-control");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const dawn = "5686a4e6fdd9971a0f13d04d6a4e121149e11283be74925d3096d358f25cbca6";
const restart = mode === "restart" || mode === "cancel";
const satchel = "4dde6f266c10143167f76134c7d75e71f443cab1f0b719d98953c0f065c0060b";
await watchRecovery(previous, join(previous, restart ? "satchel.timber" : "end.timber"),
  restart ? satchel : dawn, "crop", mode, harvest ? 222 : 220, "crop.py");
