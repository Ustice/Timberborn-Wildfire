import { copyFileSync, mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stagePlayerObserver } from "../field/player";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

const fixtures = {
  burn: {
    checkpoint: "end",
    seal: "20b52c5bdff0e9d9a2cced59e89ed706707126f70e1bebb53744f65341994820",
    message: "Reviewing a dry oak on newly contaminated soil.",
  },
  soap: {
    checkpoint: "end",
    seal: "93e86e8832b7af165b9aaaea9f88c317dee71f5ae9d194360fb22786deb48728",
    message: "Watching a controlled burn supply the Herbalist.",
  },
  resume: {
    checkpoint: "delivery",
    seal: "2d1195c45efa25a696b98754657dd681429bb4b20b76bb33c875944889770a29",
    message: "Following an ash carrier after reloading.",
  },
};

const [parent, mode = "burn", ...extra] = Bun.argv.slice(2);
if ((mode !== "burn" && mode !== "soap" && mode !== "resume") ||
    !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected an archived trial, optional burn, soap or resume mode and a player package");
const { checkpoint, seal, message } = fixtures[mode];
const source = join(layout.runs, parent, checkpoint + ".timber");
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
writeFileSync(join(path, mode === "burn" ? "badtide-burn" : "badtide-soap"), mode);
stagePlayerObserver(path, "season");
await launch(name, message);
if (checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Input changed");
const audit = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "badtide_roots.py"), path],
  { stdout: "inherit", stderr: "inherit" });
if (!audit.success) throw new Error("Badtide burn review failed");
