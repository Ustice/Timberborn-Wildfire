import { copyFileSync, mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stagePlayerObserver } from "../field/player";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

// The old save deliberately has stale clean fuel. Do not seed either soil or ash.
const [parent, ...extra] = Bun.argv.slice(2);
if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected the archived .109 midgame trial and a player package");
const source = join(layout.runs, parent, "end.timber");
const seal = "20b52c5bdff0e9d9a2cced59e89ed706707126f70e1bebb53744f65341994820";
if (checksum(source) !== seal) throw new Error("Expected the original badtide checkpoint");
const name = newTrial();
const path = join(layout.runs, name);
console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
copyFileSync(source, copy);
if (checksum(copy) !== seal) throw new Error("Copy changed");
writeFileSync(join(path, "season"), "455");
writeFileSync(join(path, "badtide-burn"), "1");
stagePlayerObserver(path, "season");
await launch(name, "Reviewing a dry oak on newly contaminated soil.");
if (checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Input changed");
const audit = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "badtide_roots.py"), path],
  { stdout: "inherit", stderr: "inherit" });
if (!audit.success) throw new Error("Badtide burn review failed");
