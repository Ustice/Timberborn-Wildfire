import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
const harvest = mode === "harvest" || mode === "harvest-control";
if (!["mark", "control", "restart", "cancel", "route", "delivery", "light", "drift", "detour", "resume", "harvest", "harvest-control"].includes(mode) ||
    !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") ||
    extra.length || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Expected the archived day 219 trial and mark, control, restart, cancel, route, delivery, light, drift, detour, resume, harvest or harvest-control");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const dawn = "5686a4e6fdd9971a0f13d04d6a4e121149e11283be74925d3096d358f25cbca6";
const restart = mode === "restart" || mode === "cancel";
const satchel = "4dde6f266c10143167f76134c7d75e71f443cab1f0b719d98953c0f065c0060b";
const crossings = [
  "3aa9300cf0f04b77f398880ef961384a72a5ed60bf66ca499cf73dda34a31508", // before OrderCell
  "9de7137a380a2e5dc98c70061608e7b2ea228bc669ec80adbe08e5d78518dd2a",
];
const crossing = mode === "resume" ? checksum(join(previous, "crossing.timber")) : "";
if (mode === "resume" && !crossings.includes(crossing)) throw new Error("Unexpected detour checkpoint");
const [file, seal] = mode === "resume" ? ["crossing.timber", crossing] :
  restart ? ["satchel.timber", satchel] : ["end.timber", dawn];
await watchRecovery(previous, join(previous, file), seal, "crop", mode, harvest ? 222 : 220, "crop.py");
