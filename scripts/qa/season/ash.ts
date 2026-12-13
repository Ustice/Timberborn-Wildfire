import { join } from "node:path";
import { layout } from "../forest/launch";
import { requireArchivedProbe } from "../forest/session";
import { watchRecovery } from "./recovery";

const [parent, mode = "flag", ...extra] = Bun.argv.slice(2);
if (!["flag", "return"].includes(mode) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || Bun.env.WildfireTripTiming?.toLowerCase() === "true")
  throw new Error("Expected the archived day 218 dawn");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const dawn = "6e41746b6a629a37c769a5d6ca4cee2bfba15703c41d9591aa640861fb062e45";
const carried = "645a2c71755979156318fb138009f8932b0e75eaed8ae50a2481c4e5c1343f1a";
const returning = mode === "return";
await watchRecovery(previous, join(previous, returning ? "carrying.timber" : "end.timber"),
  returning ? carried : dawn, "collect-ash", mode, 219, "ash.py");
