import { copyFileSync, mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stagePlayerObserver } from "../field/player";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

// The old save deliberately has stale clean fuel. Do not seed either soil or ash.
const [parent, mode, ...extra] = Bun.argv.slice(2);
const resume = mode === "resume";
const soap = mode === "soap" || resume;
if ((mode && !soap) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected the archived midgame trial and a player package");
const source = join(layout.runs, parent, resume ? "delivery.timber" : "end.timber");
const seal = resume ? "2d1195c45efa25a696b98754657dd681429bb4b20b76bb33c875944889770a29"
  : soap ? "93e86e8832b7af165b9aaaea9f88c317dee71f5ae9d194360fb22786deb48728"
  : "20b52c5bdff0e9d9a2cced59e89ed706707126f70e1bebb53744f65341994820";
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
writeFileSync(join(path, soap ? "badtide-soap" : "badtide-burn"), mode ?? "burn");
stagePlayerObserver(path, "season");
await launch(name, resume ? "Following an ash carrier after reloading." : soap ? "Watching a controlled burn supply the Herbalist." : "Reviewing a dry oak on newly contaminated soil.");
if (checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Input changed");
const audit = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "badtide_roots.py"), path],
  { stdout: "inherit", stderr: "inherit" });
if (!audit.success) throw new Error("Badtide burn review failed");
