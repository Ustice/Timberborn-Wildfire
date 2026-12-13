import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || (mode !== "fresh" && mode !== "legacy" && mode !== "resume"))
  throw new Error("Expected a private archived trial and fresh, legacy or resume");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const inputs = {
  legacy: ["sensors.timber", "b78503b220f92546b938510cfff57be533adc3d4a3597cf5caa5d19450850666"],
  fresh: ["fire-16420.timber", "025dcccb7672a89238418802b16bf368f12cb683591f04f728e0dccfdf65c9c8"],
  resume: ["mixed.timber", "3ba16035f937484f1a0b45b7a0f64eeb1649ec2d94accbda48c6095496e7932c"],
} as const;
const [file, seal] = inputs[mode];
await watchRecovery(previous, join(previous, file), seal, "heat-sensor", mode, 81, "heat-sensor.py");
