import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
const harvest = mode === "harvest" || mode === "harvest-control";
const food = mode === "food" || mode === "food-control";
const plots = mode === "plots" || mode === "plots-control";
type Delivery = [file: string, seal: string, audit: string, finishDay: number];
const returning: Delivery = ["returning.timber", "c8013f1d4d630da083af3598e169c845883bb7d6605276e5382157d6b0ab2178", "satchel_return.py", 221];
const sowing: Delivery = ["sowing.timber", "3bf53cf413f323f25676cab800e02245ac70c0177018b932eaeea8cae636c5cf", "sowing.py", 222];
const deliveries = new Map<string, Delivery>([
  ["satchel-return", returning],
  ["satchel-blocked", returning],
  ["sowing", ["end.timber", "895a441db280d617f485824b663781ace8617391473a88567c356418fb6cb122", "sowing.py", 222]],
  ["sowing-resume", sowing],
  ["sowing-repaint", sowing],
  ["sowing-cancelled", ["marked.timber", "f1d109faa2912ac2c2843e309a069e9fcd6a25416df52a61804127e1cc1d5c81", "sowing.py", 222]],
]);
const modes = [...deliveries.keys(), "plots", "plots-control", "mark", "control", "restart", "cancel", "route", "delivery", "light", "drift",
  "drift-resume", "sweep", "barrier", "detour", "resume", "harvest", "harvest-control", "food", "food-control", "brush"];
if (!modes.includes(mode) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") ||
    extra.length || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error(`Expected an archived farm trial and one of ${modes.join(", ")}`);
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const dawn = "5686a4e6fdd9971a0f13d04d6a4e121149e11283be74925d3096d358f25cbca6";
const restart = mode === "restart" || mode === "cancel";
const satchel = "4dde6f266c10143167f76134c7d75e71f443cab1f0b719d98953c0f065c0060b";
const crossings = mode === "drift-resume" ? [
  "7ca569877a01c8cc4a1f30c5aaa19ffbfb160e9ab3e77ad439c8fd72692b970a",
] : [
  "3aa9300cf0f04b77f398880ef961384a72a5ed60bf66ca499cf73dda34a31508", // before OrderCell
  "9de7137a380a2e5dc98c70061608e7b2ea228bc669ec80adbe08e5d78518dd2a",
];
const resume = mode === "resume" || mode === "drift-resume";
const crossing = resume ? checksum(join(previous, "crossing.timber")) : "";
if (resume && !crossings.includes(crossing)) throw new Error("Unexpected detour checkpoint");
const delivery = deliveries.get(mode);
if (delivery) {
  if (!Bun.env.WILDFIRE_QA_PACKAGE || !/^[0-9a-f]{64}$/.test(Bun.env.WILDFIRE_GROVE_SHADER_SHA256 ?? ""))
    throw new Error("Pin the player package and its compute bundle");
  const [file, seal, audit, day] = delivery;
  await watchRecovery(previous, join(previous, file), seal, "crop", mode, day, audit);
} else {
  const [file, seal] = resume ? ["crossing.timber", crossing] :
    restart ? ["satchel.timber", satchel] : ["end.timber", dawn];
  await watchRecovery(previous, join(previous, file), seal, "crop", mode,
    plots ? 221 : food ? 223 : harvest ? 222 : 220, plots ? "plots.py" : "crop.py");
}
