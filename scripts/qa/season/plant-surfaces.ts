import { join } from "node:path";
import { layout } from "../forest/launch";
import { checksum, requireArchivedProbe } from "../forest/session";
import { watchRecovery, withPrivateFixture } from "./recovery";

const [parent, mode, ...extra] = Bun.argv.slice(2);
if ((mode && !["scar", "scar-day", "scar-night"].includes(mode)) || extra.length || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? ""))
  throw new Error("Expected a Waterfalls trial with optional scar, scar-day or scar-night");
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
if (mode) {
  const source = join(previous, "end.timber");
  if (checksum(source) !== "12126d5a89348412531e80050a6d8ae55db11665c9b68fc9ec37332d808751c0")
    throw new Error("Expected the factory fire checkpoint");
  const run = (file: string) => watchRecovery(previous, file, checksum(file), "plant-surfaces", "scar", 454, "scar.py");
  if (mode === "scar") await run(source);
  else await withPrivateFixture("scar.py", mode, source, run);
} else await watchRecovery(previous, join(previous, "end.timber"),
  "f342ca512341e90f3c3eb903482a6ea864a6704b5114a6a8e3046dae9ddfc333",
  "plant-surfaces", "pine", 3, "plant_surfaces.py");
